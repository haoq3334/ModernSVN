using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace ModernSvn.Core
{
    public sealed partial class SvnClient
    {
        private async Task<string> CreateRecoveryAsync(string root, IEnumerable<string> targets, string operation, CancellationToken token)
        {
            if (Under(recoveryDirectory, root)) throw new ArgumentException("恢复副本目录不能放在当前工作副本内。");
            string snapshot = Path.Combine(recoveryDirectory, DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(snapshot);
            var records = new XElement("recovery", new XAttribute("root", root), new XAttribute("operation", operation), new XAttribute("utc", DateTime.UtcNow.ToString("O")));
            try
            {
                foreach (var target in targets)
                {
                    token.ThrowIfCancellationRequested();
                    if (Directory.Exists(target)) CheckTree(target, token);
                    var files = Directory.Exists(target) ? Directory.EnumerateFiles(target, "*", SearchOption.AllDirectories) : File.Exists(target) ? new[] { target } : Enumerable.Empty<string>();
                    foreach (var file in files)
                    {
                        token.ThrowIfCancellationRequested();
                        string relative = FullPath(file).Substring(FullPath(root).Length + 1);
                        string destination = Path.Combine(snapshot, "files", relative);
                        Directory.CreateDirectory(Path.GetDirectoryName(destination));
                        File.Copy(file, destination, true);
                    }
                    records.Add(new XElement("target", new XAttribute("path", target), new XAttribute("exists", File.Exists(target) || Directory.Exists(target))));
                }
                // Preserve property changes and conflict/status metadata as well as binary file bytes.
                File.WriteAllText(Path.Combine(snapshot, "status.xml"), await RunAsync("status", root, token).ConfigureAwait(false), new UTF8Encoding(false));
                File.WriteAllText(Path.Combine(snapshot, "changes.patch"), await ExecuteAsync("diff --non-interactive --internal-diff -- "
                    + string.Join(" ", targets.Select(QuoteArgument)), token, 60).ConfigureAwait(false), new UTF8Encoding(false));
                new XDocument(records).Save(Path.Combine(snapshot, "manifest.xml"));
                return snapshot;
            }
            catch (Exception ex) { throw new IOException("未完成恢复副本，未启动撤销。部分副本位于：" + snapshot, ex); }
        }

        public async Task<string> RevertAsync(string root, IReadOnlyList<string> paths, CancellationToken token)
        {
            var targets = await ValidateTargetsAsync(root, paths, token).ConfigureAwait(false);
            var current = await ReadRootAsync(root, token).ConfigureAwait(false);
            foreach (var target in targets)
            {
                await RunAsync("info", target, token).ConfigureAwait(false);
                if (!current.Entries.Any(x => Under(x.Path, target) && x.Item != "unversioned" && x.Item != "ignored"))
                    throw new InvalidOperationException("没有可撤销的受控修改：" + target);
                if (current.Entries.Any(x => Under(x.Path, target) && x.Item == "external"))
                    throw new InvalidOperationException("external 范围需单独处理。");
                foreach (var state in current.Entries.Where(x => Under(x.Path, target) && x.Moved))
                    foreach (var pair in new[] { state.MovedFrom, state.MovedTo }.Where(x => !string.IsNullOrEmpty(x)))
                    {
                        var other = FullPath(Path.IsPathRooted(pair) ? pair : Path.Combine(current.Root, pair));
                        if (!targets.Any(p => Under(other, p))) throw new InvalidOperationException("撤销移动必须同时勾选移动双方：" + other);
                    }
            }
            string snapshot = await CreateRecoveryAsync(root, targets, "revert", token).ConfigureAwait(false);
            try
            {
                string result = await MutateAsync("revert --non-interactive --depth infinity -- " + TargetArguments(targets), token).ConfigureAwait(false);
                return result + "\n恢复副本：" + snapshot + "\n文件原文位于 files；属性变化见 changes.patch，原始范围见 manifest.xml。";
            }
            catch (Exception ex) { throw new InvalidOperationException(ex.Message + "\n恢复副本：" + snapshot, ex); }
        }

        public async Task<string> ResolveAsync(string root, IReadOnlyList<string> paths, CancellationToken token)
        {
            var targets = await ValidateTargetsAsync(root, paths, token).ConfigureAwait(false);
            var current = await ReadRootAsync(root, token).ConfigureAwait(false);
            foreach (var target in targets)
            {
                var state = current.Entries.FirstOrDefault(x => string.Equals(FullPath(x.Path), target, StringComparison.OrdinalIgnoreCase));
                if (state == null || !(state.TreeConflicted || state.Item == "conflicted" || state.Properties == "conflicted"))
                    throw new InvalidOperationException("所选项没有未解决冲突：" + target);
                if (state.Item == "conflicted" && File.Exists(target))
                {
                    // Do not silently accept an untouched conflict-marker file.
                    if (new FileInfo(target).Length > 16 * 1024 * 1024) throw new InvalidOperationException("冲突文件过大，请用外部 SVN 工具解决。");
                    string text = File.ReadAllText(target);
                    if (text.Contains("<<<<<<<") && text.Contains(">>>>>>>")) throw new InvalidOperationException("文件仍含冲突标记，请先编辑、保存并确认合并结果：" + target);
                }
            }
            string snapshot = await CreateRecoveryAsync(root, targets, "resolve-working", token).ConfigureAwait(false);
            try { return await MutateAsync("resolve --non-interactive --accept working --depth empty -- " + TargetArguments(targets), token).ConfigureAwait(false) + "\n恢复副本：" + snapshot; }
            catch (Exception ex) { throw new InvalidOperationException(ex.Message + "\n恢复副本：" + snapshot, ex); }
        }
    }
}
