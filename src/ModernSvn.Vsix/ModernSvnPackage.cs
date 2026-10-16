using System;
using System.ComponentModel.Design;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;

namespace ModernSvn.Vsix
{
    [PackageRegistration(UseManagedResourcesOnly = true, AllowsBackgroundLoading = true)]
    [InstalledProductRegistration("ModernSVN", "SVN Pending Changes", "0.15.1")]
    [ProvideMenuResource("Menus.ctmenu", 1)]
    [ProvideToolWindow(typeof(PendingChangesWindow), Style = VsDockStyle.Tabbed, Window = ToolWindowGuids80.Outputwindow, Width = 960, Height = 320)]
    [ProvideAutoLoad(UIContextGuids80.SolutionExists, PackageAutoLoadFlags.BackgroundLoad)]
    [ProvideService(typeof(ModernSvnSccProvider), IsAsyncQueryable = true)]
    [SourceControlRegistration]
    [ProvideBindingPath]
    [Guid("9609b50e-137e-4367-a7e1-9232f6ae3520")]
    public sealed partial class ModernSvnPackage : AsyncPackage, IVsSolutionEvents
    {
        private IVsSolution solutionService;
        private uint solutionCookie;
        internal static ModernSvnSccProvider SourceControl { get; private set; }
        protected override async Task InitializeAsync(CancellationToken cancellationToken, IProgress<ServiceProgressData> progress)
        {
            await JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
            SourceControl = new ModernSvnSccProvider();
            AddService(typeof(ModernSvnSccProvider), (container, token, type) => Task.FromResult<object>(SourceControl), true);
            var commands = await GetServiceAsync(typeof(IMenuCommandService)) as OleMenuCommandService;
            if (commands == null) throw new InvalidOperationException("Visual Studio command service unavailable.");
            commands.AddCommand(new MenuCommand((s, e) => JoinableTaskFactory.RunAsync(() => RunWindowCommandAsync(OpenAsync)).FileAndForget("ModernSVN/Open"),
                new CommandID(new Guid("eb7bf83c-cbd9-4b55-8c08-d39e7d175413"), 0x0100)));
            commands.AddCommand(new MenuCommand((s, e) => JoinableTaskFactory.RunAsync(() => RunWindowCommandAsync(OpenSelectionAsync)).FileAndForget("ModernSVN/Selection"),
                new CommandID(new Guid("eb7bf83c-cbd9-4b55-8c08-d39e7d175413"), 0x0101)));
            solutionService = await GetServiceAsync(typeof(SVsSolution)) as IVsSolution;
            if (solutionService != null) ErrorHandler.ThrowOnFailure(solutionService.AdviseSolutionEvents(this, out solutionCookie));
            StartGlyphRefresh();
        }

        private async Task OpenSelectionAsync()
        {
            await JoinableTaskFactory.SwitchToMainThreadAsync(DisposalToken);
            var selection = await GetServiceAsync(typeof(SVsShellMonitorSelection)) as IVsMonitorSelection;
            string selected = null;
            IntPtr hierarchyPointer = IntPtr.Zero, containerPointer = IntPtr.Zero;
            try
            {
                if (selection != null && ErrorHandler.Succeeded(selection.GetCurrentSelection(out hierarchyPointer, out var item, out var multiple, out containerPointer)) && hierarchyPointer != IntPtr.Zero)
                {
                    var hierarchy = Marshal.GetObjectForIUnknown(hierarchyPointer) as IVsHierarchy;
                    if (hierarchy != null && multiple == null) hierarchy.GetCanonicalName(item, out selected);
                }
            }
            finally { if (hierarchyPointer != IntPtr.Zero) Marshal.Release(hierarchyPointer); if (containerPointer != IntPtr.Zero) Marshal.Release(containerPointer); }
            await OpenAsync();
            var pane = FindToolWindow(typeof(PendingChangesWindow), 0, false) as PendingChangesWindow;
            if (pane != null && !string.IsNullOrWhiteSpace(selected)) await ((PendingChangesControl)pane.Content).SelectContextPathAsync(selected);
        }

        private void NotifySolution(bool closed)
        {
            JoinableTaskFactory.RunAsync(async () =>
            {
                await JoinableTaskFactory.SwitchToMainThreadAsync(DisposalToken);
                var pane = FindToolWindow(typeof(PendingChangesWindow), 0, false) as PendingChangesWindow;
                if (pane == null) return;
                string directory = null, file = null, options = null;
                if (!closed && solutionService != null) solutionService.GetSolutionInfo(out directory, out file, out options);
                await ((PendingChangesControl)pane.Content).SetContextAsync(directory);
            }).FileAndForget("ModernSVN/Solution");
        }
        public int OnAfterOpenSolution(object reserved, int isNew) { NotifySolution(false); return VSConstants.S_OK; }
        public int OnAfterCloseSolution(object reserved) { ThreadHelper.ThrowIfNotOnUIThread(); glyphRefresh?.Cancel(); SourceControl?.ClearProjects(); NotifySolution(true); return VSConstants.S_OK; }
        public int OnAfterOpenProject(IVsHierarchy hierarchy, int added)
        { ThreadHelper.ThrowIfNotOnUIThread(); if (hierarchy is IVsSccProject2 project) SourceControl?.RegisterSccProject(project, null, null, null, null); return VSConstants.S_OK; }
        public int OnQueryCloseProject(IVsHierarchy hierarchy, int removing, ref int cancel) => VSConstants.S_OK;
        public int OnBeforeCloseProject(IVsHierarchy hierarchy, int removed)
        { ThreadHelper.ThrowIfNotOnUIThread(); if (hierarchy is IVsSccProject2 project) SourceControl?.UnregisterSccProject(project); return VSConstants.S_OK; }
        public int OnAfterLoadProject(IVsHierarchy stub, IVsHierarchy real) => VSConstants.S_OK;
        public int OnQueryUnloadProject(IVsHierarchy hierarchy, ref int cancel) => VSConstants.S_OK;
        public int OnBeforeUnloadProject(IVsHierarchy real, IVsHierarchy stub) => VSConstants.S_OK;
        public int OnQueryCloseSolution(object reserved, ref int cancel) => VSConstants.S_OK;
        public int OnBeforeCloseSolution(object reserved) => VSConstants.S_OK;
        protected override void Dispose(bool disposing)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (disposing && solutionCookie != 0 && solutionService != null) solutionService.UnadviseSolutionEvents(solutionCookie);
            if (disposing) { glyphTimer?.Stop(); glyphRefresh?.Cancel(); if (SourceControl != null) SourceControl.Activated -= RefreshRegisteredProjects; SourceControl = null; }
            base.Dispose(disposing);
        }

        private async Task RunWindowCommandAsync(Func<Task> command)
        {
            try { await command(); }
            catch (OperationCanceledException) when (DisposalToken.IsCancellationRequested) { }
            catch (Exception ex)
            {
                await JoinableTaskFactory.SwitchToMainThreadAsync();
                var detail = ex.GetBaseException().Message;
                string diagnostic = "";
                try
                {
                    var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ModernSVN", "Logs");
                    Directory.CreateDirectory(folder);
                    var path = Path.Combine(folder, "window-load-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff") + ".txt");
                    File.WriteAllText(path, ex.ToString());
                    diagnostic = "\n诊断日志：" + path;
                }
                catch (Exception) { diagnostic = "\n诊断日志无法写入。"; }
                VsShellUtilities.ShowMessageBox(this, "Pending Changes 未能打开：\n" + detail + diagnostic,
                    "ModernSVN 窗口加载失败", OLEMSGICON.OLEMSGICON_CRITICAL, OLEMSGBUTTON.OLEMSGBUTTON_OK, OLEMSGDEFBUTTON.OLEMSGDEFBUTTON_FIRST);
            }
        }

        private async Task OpenAsync()
        {
            await JoinableTaskFactory.SwitchToMainThreadAsync(DisposalToken);
            var window = await ShowToolWindowAsync(typeof(PendingChangesWindow), 0, true, DisposalToken) as PendingChangesWindow;
            if (window == null) throw new InvalidOperationException("Visual Studio 未能创建 Pending Changes 工具窗口。");
            var solution = await GetServiceAsync(typeof(SVsSolution)) as IVsSolution;
            string directory = null, file = null, options = null;
            if (solution != null) ErrorHandler.ThrowOnFailure(solution.GetSolutionInfo(out directory, out file, out options));
            var control = (PendingChangesControl)window.Content;
            if (!string.IsNullOrWhiteSpace(directory)) await control.SetContextAsync(directory);
        }
    }

    [Guid("08a0df24-6bc9-49e4-a7c2-544b890dcc5e")]
    public sealed class PendingChangesWindow : ToolWindowPane
    {
        public PendingChangesWindow() : base(null)
        { Caption = "ModernSVN Pending Changes"; Content = new PendingChangesControl(); }
        protected override void Dispose(bool disposing)
        {
            if (disposing && Content is PendingChangesControl control) control.Shutdown();
            base.Dispose(disposing);
        }
    }
}
