using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace ModernSvn.Core
{
    public sealed partial class SvnClient
    {
        private static string FullPath(string path) => Path.GetFullPath(path.Replace('/', Path.DirectorySeparatorChar)).TrimEnd('\\', '/');

        private async Task<WorkingCopy> ReadRootAsync(string root, CancellationToken token)
        {
            var copy = await ReadAsync(root, token).ConfigureAwait(false);
            if (!string.Equals(FullPath(copy.Root), FullPath(root), StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("操作必须以当前工作副本根目录为范围，请刷新后重试。");
            return copy;
        }

        private static string TargetArguments(IEnumerable<string> paths)
        {
            var arguments = string.Join(" ", paths.Select(p => QuoteArgument(p + "@")));
            if (arguments.Length > 28000) throw new ArgumentException("所选路径总长度过大，请拆成较小批次。");
            return arguments;
        }

        public async Task<string> UpdateAsync(string root, CancellationToken token)
        {
            var copy = await ReadRootAsync(root, token).ConfigureAwait(false);
            if (copy.Entries.Any(x => x.TreeConflicted || x.Item == "conflicted" || x.Properties == "conflicted"))
                throw new InvalidOperationException("工作副本存在未解决冲突，请处理后再更新。");
            return await MutateAsync("update --non-interactive --ignore-externals --accept postpone -- "
                + TargetArguments(new[] { copy.Root }), token).ConfigureAwait(false);
        }

        private async Task<string> MutateAsync(string arguments, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            try { return await ExecuteAsync(arguments, token, 300).ConfigureAwait(false); }
            catch (Exception ex)
            {
                throw new InvalidOperationException("SVN 操作未能确认完成，工作副本可能已部分改变。请刷新状态和检查日志，不要直接重复执行。\n" + ex.Message, ex);
            }
        }

        private async Task<string[]> ValidateTargetsAsync(string root, IReadOnlyList<string> paths, CancellationToken token)
        {
            if (paths == null || paths.Count == 0) throw new ArgumentException("请勾选目标。");
            root = FullPath(root);
            await ReadRootAsync(root, token).ConfigureAwait(false);
            var targets = paths.Select(FullPath).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            foreach (var target in targets)
            {
                if (!target.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("目标必须位于当前工作副本内，不能选择工作副本根。");
                string cursor = target;
                while (!string.Equals(cursor, root, StringComparison.OrdinalIgnoreCase))
                {
                    token.ThrowIfCancellationRequested();
                    if (string.Equals(Path.GetFileName(cursor), ".svn", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("不能操作 SVN 管理目录。");
                    if (Directory.Exists(cursor) || File.Exists(cursor))
                    {
                        if ((File.GetAttributes(cursor) & FileAttributes.ReparsePoint) != 0) throw new ArgumentException("暂不操作符号链接或目录联接：" + cursor);
                        if (Directory.Exists(cursor) && Directory.Exists(Path.Combine(cursor, ".svn"))) throw new ArgumentException("目标包含另一个工作副本：" + cursor);
                    }
                    cursor = Path.GetDirectoryName(cursor);
                }
            }
            TargetArguments(targets);
            return targets.Where(t => !targets.Any(other => !string.Equals(t, other, StringComparison.OrdinalIgnoreCase) && Under(t, other))).ToArray();
        }

        private static bool Under(string path, string parent) => string.Equals(FullPath(path), FullPath(parent), StringComparison.OrdinalIgnoreCase)
            || FullPath(path).StartsWith(FullPath(parent) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

        private static void CheckTree(string directory, CancellationToken token)
        {
            foreach (var path in Directory.EnumerateFileSystemEntries(directory))
            {
                token.ThrowIfCancellationRequested();
                if (string.Equals(Path.GetFileName(path), ".svn", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("所选目录包含其他 SVN 工作副本：" + path);
                var attributes = File.GetAttributes(path);
                if ((attributes & FileAttributes.ReparsePoint) != 0) throw new ArgumentException("所选目录包含链接，请单独处理：" + path);
                if ((attributes & FileAttributes.Directory) != 0) CheckTree(path, token);
            }
        }

        public async Task<string> AddAsync(string root, IReadOnlyList<string> paths, CancellationToken token)
        {
            var targets = await ValidateTargetsAsync(root, paths, token).ConfigureAwait(false);
            var current = await ReadRootAsync(root, token).ConfigureAwait(false);
            foreach (var target in targets)
            {
                if (!current.Entries.Any(x => Under(target, x.Path) && x.Item == "unversioned"))
                    throw new InvalidOperationException("只能添加未版本化目标；忽略项请先调整 SVN ignore：" + target);
                if (Directory.Exists(target)) CheckTree(target, token);
                else if (!File.Exists(target)) throw new FileNotFoundException("待添加目标不存在", target);
            }
            return await MutateAsync("add --non-interactive --depth infinity -- " + TargetArguments(targets), token).ConfigureAwait(false);
        }

        public async Task<string> DeleteAsync(string root, IReadOnlyList<string> paths, CancellationToken token)
        {
            var targets = await ValidateTargetsAsync(root, paths, token).ConfigureAwait(false);
            var current = await ReadRootAsync(root, token).ConfigureAwait(false);
            foreach (var target in targets)
            {
                if (Directory.Exists(target)) CheckTree(target, token);
                var info = ParseXml(await RunAsync("info", target, token).ConfigureAwait(false));
                if (!string.Equals(FullPath((string)info.Descendants("wcroot-abspath").First()), FullPath(root), StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("目标属于其他工作副本。");
                if (current.Entries.Any(x => Under(x.Path, target) && (x.TreeConflicted || x.Item == "conflicted" || x.Properties == "conflicted" || x.Moved || x.Copied || x.Item == "external")))
                    throw new InvalidOperationException("目标范围内存在冲突、移动、复制或 external，请先处理。");
            }
            // Keep local data even when scheduling a modified file/directory for deletion.
            return await MutateAsync("delete --non-interactive --keep-local -- " + TargetArguments(targets), token).ConfigureAwait(false);
        }
    }
}
