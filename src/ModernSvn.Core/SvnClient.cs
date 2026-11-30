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
        public string MovedFrom { get; set; }
        public string MovedTo { get; set; }
    }

    public sealed class WorkingCopy
    {
        public string Url { get; set; }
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
        Task<CommitPlan> PrepareCommitAsync(string root, IReadOnlyList<string> paths, CancellationToken cancellationToken);
        Task<string> ResolveAsync(string root, IReadOnlyList<string> paths, CancellationToken cancellationToken);
    }

    public sealed partial class SvnClient : ISvnClient
    {
        private readonly string executable;
        private readonly string recoveryDirectory;
        private readonly SvnAuthentication authentication;
        public SvnClient(string executable = "svn.exe", string recoveryDirectory = null, SvnAuthentication authentication = null)
        {
            this.executable = executable;
            this.recoveryDirectory = recoveryDirectory ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ModernSVN", "Recovery");
            this.authentication = authentication;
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
            if (!string.Equals(FullPath(candidate), FullPath(root), StringComparison.OrdinalIgnoreCase))
                info = ParseXml(await RunAsync("info", root, cancellationToken).ConfigureAwait(false));
            var url = (string)info.Root.Element("entry")?.Element("url");
            var status = await RunAsync("status", root, cancellationToken).ConfigureAwait(false);
            return new WorkingCopy { Root = root, Url = url ?? "", Entries = ParseStatus(status) };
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
                    Moved = s.Attribute("moved-from") != null || s.Attribute("moved-to") != null,
                    MovedFrom = (string)s.Attribute("moved-from"), MovedTo = (string)s.Attribute("moved-to")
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

        public Task<string> CommitAsync(string root, IReadOnlyList<string> paths, string message, CancellationToken token)
            => CommitAsync(root, paths, message, token, null);

        public async Task<string> CommitAsync(string root, IReadOnlyList<string> paths, string message, CancellationToken token, IReadOnlyList<string> confirmedTargets, string confirmedFingerprint = null)
        {
            if (string.IsNullOrWhiteSpace(message)) throw new ArgumentException("请填写提交说明。");
            if (paths == null || paths.Count == 0) throw new ArgumentException("请勾选需要提交的文件。");
            var plan = await PrepareCommitAsync(root, paths, token).ConfigureAwait(false);
            var targets = plan.Targets.ToArray();
            if (confirmedTargets != null && !targets.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).SequenceEqual(confirmedTargets.OrderBy(x => x, StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase))
                throw new InvalidOperationException("实际提交范围与确认时不同，请重新查看并确认。");
            if (confirmedFingerprint != null && !string.Equals(confirmedFingerprint, plan.Fingerprint, StringComparison.Ordinal))
                throw new InvalidOperationException("提交内容、属性或状态与确认时不同，请重新查看并确认。");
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
            using (var managedProcess = new Process())
            {
                PasswordInput passwordProcess = null;
                var process = managedProcess;
                try
                {
                timeout.CancelAfter(TimeSpan.FromSeconds(seconds));
                string authenticationArguments = authentication == null ? "" : "--username " + QuoteArgument(authentication.UserName) + " --password-from-stdin --no-auth-cache ";
                process.StartInfo = new ProcessStartInfo(executable, authenticationArguments + arguments)
                {
                    UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = authentication != null,
                    StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
                };
                try
                {
                    if (authentication == null) process.Start();
                    else { passwordProcess = PasswordInput.Start(executable, authenticationArguments + arguments); process = passwordProcess.Process; }
                }
                catch (System.ComponentModel.Win32Exception ex)
                { throw new InvalidOperationException("无法启动 SVN。请安装命令行客户端并将 svn.exe 加入 PATH，或设置 MODERNSVN_SVN_EXE。", ex); }
                if (authentication != null)
                {
                    // EOF terminates the single password; avoid CRT/CLI newline translation differences.
                    byte[] passwordInput = Encoding.UTF8.GetBytes(authentication.Password);
                    try { await passwordProcess.Input.WriteAsync(passwordInput, 0, passwordInput.Length).ConfigureAwait(false); }
                    catch (IOException) { /* The process may reject options before reading stdin; report its exit below. */ }
                    finally { Array.Clear(passwordInput, 0, passwordInput.Length); passwordProcess.Input.Close(); }
                }
                var stdout = ReadBoundedAsync(passwordProcess == null ? process.StandardOutput : passwordProcess.Output, process);
                var stderr = ReadBoundedAsync(passwordProcess == null ? process.StandardError : passwordProcess.Error, process);
                using (timeout.Token.Register(() => { try { if (!process.HasExited) process.Kill(); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { } }))
                {
                    await Task.Run(() => process.WaitForExit()).ConfigureAwait(false);
                    var output = await stdout.ConfigureAwait(false);
                    var error = await stderr.ConfigureAwait(false);
                    if (authentication != null)
                    {
                        if (!arguments.Contains(" --xml ")) output = authentication.Redact(output);
                        error = authentication.Redact(error);
                    }
                    token.ThrowIfCancellationRequested();
                    if (timeout.IsCancellationRequested) throw new TimeoutException("SVN 操作超过 " + seconds + " 秒。");
                    if (process.ExitCode != 0) throw new InvalidOperationException("SVN 操作失败（" + process.ExitCode + "）：" + error.Trim());
                    return output + (arguments.StartsWith("commit ", StringComparison.Ordinal) && !string.IsNullOrWhiteSpace(error) ? "\n" + error : "");
                }
                }
                finally { passwordProcess?.Dispose(); }
            }
        }

        private static async Task<string> ReadBoundedAsync(StreamReader reader, Process process)
        {
            var text = new StringBuilder(); var buffer = new char[8192];
            int read;
            while ((read = await reader.ReadAsync(buffer, 0, buffer.Length).ConfigureAwait(false)) > 0)
            {
                if (text.Length + read > 32 * 1024 * 1024)
                {
                    try { if (!process.HasExited) process.Kill(); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { }
                    throw new InvalidOperationException("SVN 输出超过 32 MiB，请缩小工作副本/选择范围。");
                }
                text.Append(buffer, 0, read);
            }
            return text.ToString();
        }
    }
}
