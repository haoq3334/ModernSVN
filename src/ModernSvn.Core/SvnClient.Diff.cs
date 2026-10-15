using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace ModernSvn.Core
{
    public sealed partial class SvnClient
    {
        public async Task<string> DiffAsync(string root, IReadOnlyList<string> paths, CancellationToken token)
        {
            var targets = await ValidateTargetsAsync(root, paths, token).ConfigureAwait(false);
            var current = await ReadRootAsync(root, token).ConfigureAwait(false);
            var output = new StringBuilder();
            foreach (var target in targets)
            {
                token.ThrowIfCancellationRequested();
                output.AppendLine("=== " + target + " ===");
                if (current.Entries.Any(x => Under(target, x.Path) && x.Item == "unversioned"))
                {
                    output.AppendLine("未版本化：没有 BASE 版本。以下为内容预览，不是 SVN 差异。");
                    if (Directory.Exists(target)) { output.AppendLine("未版本化目录：请先添加后查看各文件差异。"); continue; }
                    var info = new FileInfo(target);
                    if (info.Length > 1024 * 1024) { output.AppendLine("超过 1 MiB，未加载预览。"); continue; }
                    var bytes = File.ReadAllBytes(target);
                    // BOM-aware text, conservative binary detection for unversioned content.
                    bool utf16 = bytes.Length >= 2 && ((bytes[0] == 255 && bytes[1] == 254) || (bytes[0] == 254 && bytes[1] == 255));
                    if (!utf16 && bytes.Any(b => b == 0)) { output.AppendLine("二进制文件，未生成文本预览。"); continue; }
                    using (var reader = new StreamReader(new MemoryStream(bytes), new UTF8Encoding(false, true), true))
                    {
                        try { output.AppendLine(reader.ReadToEnd()); }
                        catch (DecoderFallbackException) { output.AppendLine("非 UTF-8/BOM 文本，请用原编码编辑器查看。"); }
                    }
                }
                else
                {
                    if (Directory.Exists(target)) CheckTree(target, token);
                    var diff = await ExecuteAsync("diff --non-interactive --internal-diff --depth infinity -- " + QuoteArgument(target), token, 60).ConfigureAwait(false);
                    output.AppendLine(string.IsNullOrWhiteSpace(diff) ? "无本地文本或属性差异。" : diff);
                }
                if (output.Length > 8 * 1024 * 1024) throw new InvalidOperationException("差异内容超过 8 MiB，请缩小选择范围。");
            }
            return output.ToString();
        }
    }
}
