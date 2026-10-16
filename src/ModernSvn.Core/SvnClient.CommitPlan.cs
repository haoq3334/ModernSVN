using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace ModernSvn.Core
{
    public sealed class CommitPlan
    {
        public string Root { get; set; }
        public IReadOnlyList<string> Targets { get; set; }
        public string Fingerprint { get; set; }
    }

    public sealed partial class SvnClient
    {
        private static bool Committable(StatusEntry state) => !state.TreeConflicted && state.Item != "conflicted" && state.Properties != "conflicted"
            && (state.Item == "added" || state.Item == "deleted" || state.Item == "modified" || state.Item == "replaced" || (state.Item == "normal" && state.Properties == "modified"));

        public async Task<CommitPlan> PrepareCommitAsync(string root, IReadOnlyList<string> paths, CancellationToken token)
        {
            var requested = await ValidateTargetsAsync(root, paths, token).ConfigureAwait(false);
            var copy = await ReadRootAsync(root, token).ConfigureAwait(false);
            var states = copy.Entries.ToDictionary(x => FullPath(x.Path), StringComparer.OrdinalIgnoreCase);
            var included = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            // One local SVN query for all explicit targets instead of one process per file.
            var info = ParseXml(await ExecuteAsync("info --xml --non-interactive --depth empty -- "
                + TargetArguments(requested), token, 60).ConfigureAwait(false));
            var targetInfo = info.Root.Elements("entry").ToDictionary(x => FullPath((string)x.Attribute("path")), StringComparer.OrdinalIgnoreCase);
            foreach (var target in requested)
            {
                token.ThrowIfCancellationRequested();
                if (!targetInfo.TryGetValue(target, out var entryInfo)
                    || !string.Equals(FullPath((string)entryInfo.Descendants("wcroot-abspath").First()), FullPath(root), StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("提交目标属于其他工作副本。");
                bool directory = (string)entryInfo.Attribute("kind") == "dir";
                if (directory && Directory.Exists(target)) CheckTree(target, token);
                var entries = directory ? copy.Entries.Where(x => Under(x.Path, target)).ToArray()
                    : states.TryGetValue(target, out var fileState) ? new[] { fileState } : new StatusEntry[0];
                foreach (var entry in entries)
                {
                    if (directory && (entry.Item == "unversioned" || entry.Item == "ignored")) continue;
                    if (!Committable(entry)) throw new InvalidOperationException("提交范围内存在不可提交项（冲突、丢失或 external）：" + entry.Path);
                    included.Add(FullPath(entry.Path));
                }
                if (!entries.Any(Committable)) throw new InvalidOperationException("所选项没有可提交的变化：" + target);
            }
            bool changed;
            do
            {
                changed = false;
                foreach (var target in included.ToArray())
                {
                    var state = states[target];
                    foreach (var pair in new[] { state.MovedFrom, state.MovedTo }.Where(x => !string.IsNullOrEmpty(x)))
                    {
                        var other = FullPath(Path.IsPathRooted(pair) ? pair : Path.Combine(copy.Root, pair));
                        if (!states.TryGetValue(other, out var partner) || !Committable(partner)) throw new InvalidOperationException("移动另一端不可提交，请刷新检查：" + other);
                        changed |= included.Add(other);
                        if (Directory.Exists(other)) foreach (var child in copy.Entries.Where(x => Under(x.Path, other) && x.Item != "unversioned" && x.Item != "ignored"))
                        {
                            if (!Committable(child)) throw new InvalidOperationException("移动目录中存在不可提交项：" + child.Path);
                            changed |= included.Add(FullPath(child.Path));
                        }
                    }
                    string parent = Path.GetDirectoryName(target);
                    while (Under(parent, root) && !string.Equals(FullPath(parent), FullPath(root), StringComparison.OrdinalIgnoreCase))
                    {
                        if (states.TryGetValue(FullPath(parent), out var parentState) && parentState.Item == "added") changed |= included.Add(FullPath(parent));
                        parent = Path.GetDirectoryName(parent);
                    }
                }
            } while (changed);
            var targets = included.OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToArray();
            if (targets.Any(p => !Committable(states[p]))) throw new InvalidOperationException("必要父目录或移动依赖有冲突，请先解决。");
            await ValidateTargetsAsync(root, targets, token).ConfigureAwait(false);
            TargetArguments(targets);
            string fingerprint = await ContentFingerprintAsync(targets, states, token).ConfigureAwait(false);
            return new CommitPlan { Root = copy.Root, Targets = targets, Fingerprint = fingerprint };
        }

        private async Task<string> ContentFingerprintAsync(string[] targets, IDictionary<string, StatusEntry> states, CancellationToken token)
        {
            // Length-prefixed fields avoid delimiter collisions in paths and property values.
            using (var data = new MemoryStream())
            using (var writer = new BinaryWriter(data, Encoding.UTF8, true))
            {
                writer.Write(targets.Length);
                foreach (var path in targets)
                {
                    token.ThrowIfCancellationRequested();
                    var state = states[path];
                    foreach (var value in new[] { path, state.Item, state.Properties, state.Revision, state.Copied.ToString(), state.MovedFrom, state.MovedTo })
                        writer.Write(value ?? "");
                    // Deleted targets may still exist with --keep-local; those bytes are not committed.
                    if (state.Item != "deleted" && File.Exists(path))
                    {
                        using (var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, true))
                        using (var hash = SHA256.Create())
                        {
                            var buffer = new byte[65536];
                            int count;
                            while ((count = await input.ReadAsync(buffer, 0, buffer.Length, token).ConfigureAwait(false)) > 0)
                                hash.TransformBlock(buffer, 0, count, buffer, 0);
                            hash.TransformFinalBlock(new byte[0], 0, 0);
                            writer.Write(Convert.ToBase64String(hash.Hash));
                        }
                    }
                    else writer.Write("no-file-content");
                }
                var live = targets.Where(p => states[p].Item != "deleted").ToArray();
                if (live.Length > 0)
                {
                    var properties = ParseXml(await ExecuteAsync("proplist --xml --verbose --non-interactive --depth empty -- "
                        + TargetArguments(live), token, 60).ConfigureAwait(false));
                    var propertyTargets = properties.Descendants("target").OrderBy(x => (string)x.Attribute("path"), StringComparer.OrdinalIgnoreCase).ToArray();
                    writer.Write(propertyTargets.Length);
                    foreach (var target in propertyTargets)
                    {
                        writer.Write((string)target.Attribute("path") ?? "");
                        var values = target.Elements("property").OrderBy(x => (string)x.Attribute("name"), StringComparer.Ordinal).ToArray();
                        writer.Write(values.Length);
                        foreach (var property in values)
                        {
                            writer.Write((string)property.Attribute("name") ?? "");
                            writer.Write((string)property.Attribute("encoding") ?? "");
                            writer.Write(property.Value);
                        }
                    }
                }
                writer.Flush(); data.Position = 0;
                using (var hash = SHA256.Create()) return Convert.ToBase64String(hash.ComputeHash(data));
            }
        }
    }
}
