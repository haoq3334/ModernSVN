using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
            foreach (var target in requested)
            {
                var info = ParseXml(await RunAsync("info", target, token).ConfigureAwait(false));
                if (!string.Equals(FullPath((string)info.Descendants("wcroot-abspath").First()), FullPath(root), StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("提交目标属于其他工作副本。");
                bool directory = (string)info.Root.Element("entry")?.Attribute("kind") == "dir";
                if (directory && Directory.Exists(target)) CheckTree(target, token);
                var entries = copy.Entries.Where(x => directory ? Under(x.Path, target) : string.Equals(FullPath(x.Path), target, StringComparison.OrdinalIgnoreCase)).ToArray();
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
            string fingerprint = string.Join("\n", targets.Select(p => p + "|" + states[p].Item + "|" + states[p].Properties + "|" + states[p].Copied + "|" + states[p].MovedFrom + "|" + states[p].MovedTo));
            return new CommitPlan { Root = copy.Root, Targets = targets, Fingerprint = fingerprint };
        }
    }
}
