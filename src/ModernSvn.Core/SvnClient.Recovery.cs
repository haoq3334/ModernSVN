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
                if (current.Entries.Any(x => Under(x.Path, target) && (x.Moved || x.Item == "external")))
                    throw new InvalidOperationException("移动或 external 范围暂需单独处理。");
            }
            string snapshot = await CreateRecoveryAsync(root, targets, "revert", token).ConfigureAwait(false);
            try
            {
                string result = await MutateAsync("revert --non-interactive --depth infinity -- " + TargetArguments(targets), token).ConfigureAwait(false);
                return result + "\n恢复副本：" + snapshot + "\n文件原文位于 files；属性变化见 changes.patch，原始范围见 manifest.xml。";
            }
            catch (Exception ex) { throw new InvalidOperationException(ex.Message + "\n恢复副本：" + snapshot, ex); }
        }
    }
}
