using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using ModernSvn.Core;

namespace ModernSvn.Vsix
{
    [Guid("adf92d47-a10a-49de-88fc-5ce805e182d0")]
    [ComVisible(true)]
    public sealed class ModernSvnSccProvider : IVsSccProvider, IVsSccManager2, IVsSccManagerTooltip
    {
        public const string ProviderId = "{da2bb058-8f47-4c91-b061-450ee49b1141}";
        private readonly HashSet<IVsSccProject2> projects = new HashSet<IVsSccProject2>();
        private volatile StatusSnapshot snapshot;
        public bool Active { get; private set; }
        public event Action Activated;
        public void Publish(StatusSnapshot value)
        {
            ThreadHelper.ThrowIfNotOnUIThread(); snapshot = value;
            if (!Active) return;
            foreach (var project in new List<IVsSccProject2>(projects))
            { try { project.SccGlyphChanged(0, null, null, null); } catch (COMException) { } }
        }
        public int SetActive() { ThreadHelper.ThrowIfNotOnUIThread(); Active = true; Publish(snapshot); Activated?.Invoke(); return VSConstants.S_OK; }
        public int SetInactive() { Active = false; snapshot = null; return VSConstants.S_OK; }
        public int AnyItemsUnderSourceControl(out int controlled) { controlled = snapshot == null ? 0 : 1; return VSConstants.S_OK; }
        public int RegisterSccProject(IVsSccProject2 project, string projectName, string auxPath, string localPath, string provider)
        { ThreadHelper.ThrowIfNotOnUIThread(); if (project != null) projects.Add(project); return VSConstants.S_OK; }
        public int UnregisterSccProject(IVsSccProject2 project) { ThreadHelper.ThrowIfNotOnUIThread(); projects.Remove(project); return VSConstants.S_OK; }
        public void ClearProjects() { ThreadHelper.ThrowIfNotOnUIThread(); projects.Clear(); Publish(null); }
        private static VsStateIcon Icon(SvnGlyphKind kind)
        {
            switch (kind)
            {
                case SvnGlyphKind.Clean: return VsStateIcon.STATEICON_CHECKEDIN;
                case SvnGlyphKind.Changed: return VsStateIcon.STATEICON_CHECKEDOUT;
                case SvnGlyphKind.Conflict: case SvnGlyphKind.Deleted: return VsStateIcon.STATEICON_ORPHANED;
                case SvnGlyphKind.Unversioned: return VsStateIcon.STATEICON_EXCLUDEDFROMSCC;
                default: return VsStateIcon.STATEICON_NOSTATEICON;
            }
        }
        public int GetSccGlyph(int count, string[] names, VsStateIcon[] glyphs, uint[] statuses)
        {
            var cache = snapshot;
            for (int i = 0; i < count; i++)
            {
                var kind = Active && names != null && i < names.Length && cache != null ? cache.Glyph(names[i]) : SvnGlyphKind.None;
                if (glyphs != null && i < glyphs.Length) glyphs[i] = Icon(kind);
                // MSSCCI controlled/check-out/deleted/modified bits; conflict detail lives in the snapshot.
                if (statuses != null && i < statuses.Length) statuses[i] = kind == SvnGlyphKind.Clean ? 1u : kind == SvnGlyphKind.Changed ? 2051u : kind == SvnGlyphKind.Deleted ? 65u : kind == SvnGlyphKind.Conflict ? 2049u : 0u;
            }
            return VSConstants.S_OK;
        }
        public int GetSccGlyphFromStatus(uint status, VsStateIcon[] glyph)
        { if (glyph != null && glyph.Length > 0) glyph[0] = Icon((status & 64) != 0 ? SvnGlyphKind.Deleted : (status & (2 | 2048)) != 0 ? SvnGlyphKind.Changed : (status & 1) != 0 ? SvnGlyphKind.Clean : SvnGlyphKind.None); return VSConstants.S_OK; }
        public int IsInstalled(out int installed) { installed = 1; return VSConstants.S_OK; }
        public int BrowseForProject(out string directory, out int ok) { directory = null; ok = 0; return VSConstants.E_NOTIMPL; }
        public int CancelAfterBrowseForProject() => VSConstants.S_OK;
        public int GetGlyphTipText(IVsHierarchy hierarchy, uint item, out string tip)
        {
            ThreadHelper.ThrowIfNotOnUIThread(); tip = "ModernSVN";
            if (hierarchy != null && ErrorHandler.Succeeded(hierarchy.GetCanonicalName(item, out var path))) tip += ": " + (snapshot?.Glyph(path).ToString() ?? "状态待刷新");
            return VSConstants.S_OK;
        }
    }
}
