using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace ModernSvn.Core
{
    public enum SvnGlyphKind { None, Clean, Changed, Conflict, Unversioned, Deleted }

    public sealed class StatusSnapshot
    {
        private readonly Dictionary<string, StatusEntry> states;
        public string Root { get; }
        public StatusSnapshot(string root, IEnumerable<StatusEntry> entries)
        {
            Root = root;
            states = entries.ToDictionary(e => Path.GetFullPath(e.Path.Replace('/', Path.DirectorySeparatorChar)), StringComparer.OrdinalIgnoreCase);
        }
        public SvnGlyphKind Glyph(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return SvnGlyphKind.None;
            StatusEntry state;
            try { if (!Path.IsPathRooted(path) || !states.TryGetValue(Path.GetFullPath(path), out state)) return SvnGlyphKind.None; }
            catch (ArgumentException) { return SvnGlyphKind.None; }
            catch (NotSupportedException) { return SvnGlyphKind.None; }
            catch (PathTooLongException) { return SvnGlyphKind.None; }
            if (state.TreeConflicted || state.Item == "conflicted" || state.Properties == "conflicted") return SvnGlyphKind.Conflict;
            if (state.Item == "unversioned" || state.Item == "ignored") return SvnGlyphKind.Unversioned;
            if (state.Item == "deleted" || state.Item == "missing") return SvnGlyphKind.Deleted;
            if (state.Item == "normal" && state.Properties != "modified") return SvnGlyphKind.Clean;
            return state.Item == "external" ? SvnGlyphKind.None : SvnGlyphKind.Changed;
        }
    }

    public sealed partial class SvnClient
    {
        public async Task<StatusSnapshot> ReadSnapshotAsync(string root, CancellationToken token)
        {
            var copy = await ReadRootAsync(root, token).ConfigureAwait(false);
            var xml = await ExecuteAsync("status --xml --verbose --ignore-externals --non-interactive -- " + TargetArguments(new[] { copy.Root }), token, 60).ConfigureAwait(false);
            return new StatusSnapshot(copy.Root, ParseStatus(xml));
        }
    }
}
