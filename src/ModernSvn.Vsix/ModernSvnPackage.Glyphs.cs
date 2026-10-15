using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using ModernSvn.Core;

namespace ModernSvn.Vsix
{
    public sealed partial class ModernSvnPackage
    {
        private DispatcherTimer glyphTimer;
        private CancellationTokenSource glyphRefresh;
        private bool glyphBusy;
        private void StartGlyphRefresh()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            glyphTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            glyphTimer.Tick += (s, e) => JoinableTaskFactory.RunAsync(RefreshGlyphsAsync).FileAndForget("ModernSVN/Glyphs");
            SourceControl.Activated += RefreshRegisteredProjects;
            glyphTimer.Start();
        }
        private void RefreshRegisteredProjects()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (solutionService != null)
            {
                var type = Guid.Empty;
                if (ErrorHandler.Succeeded(solutionService.GetProjectEnum((uint)__VSENUMPROJFLAGS.EPF_LOADEDINSOLUTION, ref type, out var projects)))
                {
                    var buffer = new IVsHierarchy[1];
                    while (ErrorHandler.Succeeded(projects.Next(1, buffer, out var fetched)) && fetched == 1)
                        if (buffer[0] is IVsSccProject2 project) SourceControl.RegisterSccProject(project, null, null, null, null);
                }
            }
            JoinableTaskFactory.RunAsync(RefreshGlyphsAsync).FileAndForget("ModernSVN/Activate");
        }
        private async Task RefreshGlyphsAsync()
        {
            await JoinableTaskFactory.SwitchToMainThreadAsync(DisposalToken);
            if (glyphBusy || SourceControl == null || !SourceControl.Active || solutionService == null) return;
            var pane = FindToolWindow(typeof(PendingChangesWindow), 0, false) as PendingChangesWindow;
            if (pane?.Content is PendingChangesControl control && (control.IsVisible || control.IsBusy)) return;
            ClientSettings preferences;
            try { preferences = ClientSettings.Load(); } catch (Exception) { return; }
            if (!preferences.AutoRefresh) return;
            solutionService.GetSolutionInfo(out var directory, out var file, out var options);
            if (string.IsNullOrWhiteSpace(directory)) return;
            glyphBusy = true;
            var request = CancellationTokenSource.CreateLinkedTokenSource(DisposalToken); glyphRefresh = request;
            try
            {
                var svn = new SvnClient(preferences.Executable, preferences.RecoveryDirectory);
                var copy = await svn.ReadAsync(directory, request.Token);
                var snapshot = await svn.ReadSnapshotAsync(copy.Root, request.Token);
                await JoinableTaskFactory.SwitchToMainThreadAsync(request.Token);
                SourceControl?.Publish(snapshot);
            }
            catch (OperationCanceledException) { }
            catch (Exception)
            {
                await JoinableTaskFactory.SwitchToMainThreadAsync(); SourceControl?.Publish(null);
            }
            finally { glyphBusy = false; glyphRefresh = null; request.Dispose(); }
        }
    }
}
