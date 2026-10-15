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
    }
}
