using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Linq;

namespace ModernSvn.Core
{
    public sealed class StatusEntry
    {
        public bool IsSelected { get; set; }
        public string Path { get; set; }
        public string Item { get; set; }
        public string Properties { get; set; }
        public string Revision { get; set; }
        public bool TreeConflicted { get; set; }
        public bool Copied { get; set; }
        public bool Switched { get; set; }
        public bool Moved { get; set; }
    }

    public sealed class WorkingCopy
    {
        public string Root { get; set; }
        public IReadOnlyList<StatusEntry> Entries { get; set; }
    }

    public interface ISvnClient
    {
        Task<WorkingCopy> ReadAsync(string path, CancellationToken cancellationToken);
        Task<string> CommitAsync(string root, IReadOnlyList<string> paths, string message, CancellationToken cancellationToken);
        Task<string> UpdateAsync(string root, CancellationToken cancellationToken);
        Task<string> AddAsync(string root, IReadOnlyList<string> paths, CancellationToken cancellationToken);
        Task<string> DeleteAsync(string root, IReadOnlyList<string> paths, CancellationToken cancellationToken);
        Task<string> RevertAsync(string root, IReadOnlyList<string> paths, CancellationToken cancellationToken);
        Task<string> DiffAsync(string root, IReadOnlyList<string> paths, CancellationToken cancellationToken);
    }

    public sealed partial class SvnClient : ISvnClient
    {
        private readonly string executable;
        private readonly string recoveryDirectory;
        public SvnClient(string executable = "svn.exe", string recoveryDirectory = null)
        {
            this.executable = executable;
            this.recoveryDirectory = recoveryDirectory ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ModernSVN", "Recovery");
        }

        public async Task<WorkingCopy> ReadAsync(string path, CancellationToken cancellationToken)
        {
            var fullPath = System.IO.Path.GetFullPath(path);
            if (!Directory.Exists(fullPath) && !File.Exists(fullPath))
                throw new DirectoryNotFoundException("路径不存在：" + fullPath);
            // A new solution directory may be unversioned inside an existing working copy.
            // Probe parents only for SVN's not-versioned/not-found diagnostics.
            XDocument info;
            string candidate = fullPath;
            while (true)
            {
                try { info = ParseXml(await RunAsync("info", candidate, cancellationToken).ConfigureAwait(false)); break; }
                catch (InvalidOperationException ex) when (ex.Message.Contains("E155007") || ex.Message.Contains("W155010") || ex.Message.Contains("E200009"))
                {
                    var parent = Directory.GetParent(candidate);
                    if (parent == null) throw new InvalidOperationException("该路径不属于 SVN 工作副本。", ex);
                    candidate = parent.FullName;
                }
            }
            var root = (string)info.Descendants("wcroot-abspath").FirstOrDefault();
            if (string.IsNullOrWhiteSpace(root)) throw new InvalidOperationException("该路径不属于 SVN 工作副本。");
            root = System.IO.Path.GetFullPath(root.Replace('/', System.IO.Path.DirectorySeparatorChar));
            var status = await RunAsync("status", root, cancellationToken).ConfigureAwait(false);
            return new WorkingCopy { Root = root, Entries = ParseStatus(status) };
        }

        private static XDocument ParseXml(string xml)
        {
            using (var reader = XmlReader.Create(new StringReader(xml), new XmlReaderSettings
            { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null })) return XDocument.Load(reader);
        }

        public static IReadOnlyList<StatusEntry> ParseStatus(string xml)
        {
            return ParseXml(xml).Descendants("entry").Select(e =>
            {
                var s = e.Element("wc-status");
                if (s == null) throw new InvalidDataException("SVN 状态缺少 wc-status。");
                return new StatusEntry
                {
                    Path = (string)e.Attribute("path"), Item = (string)s.Attribute("item"),
                    Properties = (string)s.Attribute("props"), Revision = (string)s.Attribute("revision"),
                    TreeConflicted = (string)s.Attribute("tree-conflicted") == "true",
                    Copied = (string)s.Attribute("copied") == "true", Switched = (string)s.Attribute("switched") == "true",
                    Moved = s.Attribute("moved-from") != null || s.Attribute("moved-to") != null
                };
            }).ToArray();
        }

        // Windows CommandLineToArgvW quoting; never invoke a command shell.
        public static string QuoteArgument(string value)
        {
            var result = new StringBuilder("\"");
            int slashes = 0;
            foreach (char c in value)
            {
                if (c == '\\') { slashes++; continue; }
                if (c == '"') result.Append('\\', slashes * 2 + 1);
                else result.Append('\\', slashes);
                result.Append(c); slashes = 0;
            }
            return result.Append('\\', slashes * 2).Append('"').ToString();
        }

        public async Task<string> CommitAsync(string root, IReadOnlyList<string> paths, string message, CancellationToken token)
        {
            if (string.IsNullOrWhiteSpace(message)) throw new ArgumentException("请填写提交说明。");
            if (paths == null || paths.Count == 0) throw new ArgumentException("请勾选需要提交的文件。");
            root = System.IO.Path.GetFullPath(root).TrimEnd('\\', '/');
            var targets = paths.Select(System.IO.Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if (targets.Any(p => !p.StartsWith(root + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException("提交目标必须位于当前工作副本内，不能提交工作副本根目录。");
            var current = await ReadAsync(root, token).ConfigureAwait(false);
            if (!string.Equals(current.Root.TrimEnd('\\', '/'), root, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("工作副本已变化，请刷新后重试。");
            foreach (var target in targets)
            {
                var state = current.Entries.FirstOrDefault(e => string.Equals(
                    System.IO.Path.GetFullPath(e.Path.Replace('/', System.IO.Path.DirectorySeparatorChar)), target, StringComparison.OrdinalIgnoreCase));
                if (state == null || state.TreeConflicted || state.Copied || state.Moved || state.Switched || state.Properties == "conflicted" ||
                    !(state.Item == "modified" || state.Item == "added" || state.Item == "deleted" || (state.Item == "normal" && state.Properties == "modified")))
                    throw new InvalidOperationException("该项已变化或暂不支持提交（冲突、移动、复制、切换、未版本化或丢失）：" + target);
                var info = ParseXml(await RunAsync("info", target, token).ConfigureAwait(false));
                if ((string)info.Root.Element("entry")?.Attribute("kind") != "file")
                    throw new InvalidOperationException("本阶段仅支持独立文件提交，目录及其递归内容需后续实现：" + target);
                if (!string.Equals((string)info.Descendants("wcroot-abspath").FirstOrDefault(), current.Root.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase)
                    && !string.Equals((string)info.Descendants("wcroot-abspath").FirstOrDefault(), current.Root, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("目标属于其他工作副本：" + target);
            }
            string targetArguments = string.Join(" ", targets.Select(p => QuoteArgument(p + "@")));
            if (targetArguments.Length > 28000) throw new ArgumentException("所选路径总长度过大，请拆成较小批次提交。");
            string messageFile = System.IO.Path.GetTempFileName();
            try
            {
                File.WriteAllText(messageFile, message, new UTF8Encoding(false));
                token.ThrowIfCancellationRequested();
                try
                {
                    return await ExecuteAsync("commit --non-interactive --depth empty --encoding UTF-8 --file " + QuoteArgument(messageFile)
                        + " -- " + targetArguments, token, 300).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    throw new InvalidOperationException("提交未能确认完成，服务端可能已经接受提交。请刷新并检查 SVN 日志，勿直接重复提交。\n" + ex.Message, ex);
                }
            }
            finally
            {
                try { File.Delete(messageFile); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }

        private Task<string> RunAsync(string command, string path, CancellationToken token)
        { return ExecuteAsync(command + " --xml --non-interactive -- " + QuoteArgument(path + "@"), token, 60); }

        private async Task<string> ExecuteAsync(string arguments, CancellationToken token, int seconds)
        {
            token.ThrowIfCancellationRequested();
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(token))
            using (var process = new Process())
            {
                timeout.CancelAfter(TimeSpan.FromSeconds(seconds));
                process.StartInfo = new ProcessStartInfo(executable, arguments)
                {
                    UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardOutput = true, RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
                };
                try { process.Start(); }
                catch (System.ComponentModel.Win32Exception ex)
                { throw new InvalidOperationException("无法启动 SVN。请安装命令行客户端并将 svn.exe 加入 PATH，或设置 MODERNSVN_SVN_EXE。", ex); }
                var stdout = process.StandardOutput.ReadToEndAsync();
                var stderr = process.StandardError.ReadToEndAsync();
                using (timeout.Token.Register(() => { try { if (!process.HasExited) process.Kill(); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { } }))
                {
                    await Task.Run(() => process.WaitForExit()).ConfigureAwait(false);
                    var output = await stdout.ConfigureAwait(false);
                    var error = await stderr.ConfigureAwait(false);
                    token.ThrowIfCancellationRequested();
                    if (timeout.IsCancellationRequested) throw new TimeoutException("SVN 操作超过 " + seconds + " 秒。");
                    if (process.ExitCode != 0) throw new InvalidOperationException("SVN 操作失败（" + process.ExitCode + "）：" + error.Trim());
                    return output + (arguments.StartsWith("commit ", StringComparison.Ordinal) && !string.IsNullOrWhiteSpace(error) ? "\n" + error : "");
                }
            }
        }
    }
}
