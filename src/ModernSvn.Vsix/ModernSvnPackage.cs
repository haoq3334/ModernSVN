using System;
using System.ComponentModel.Design;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;

namespace ModernSvn.Vsix
{
    [PackageRegistration(UseManagedResourcesOnly = true, AllowsBackgroundLoading = true)]
    [InstalledProductRegistration("ModernSVN", "SVN Pending Changes", "0.3.0")]
    [ProvideMenuResource("Menus.ctmenu", 1)]
    [ProvideToolWindow(typeof(PendingChangesWindow))]
    [Guid("9609b50e-137e-4367-a7e1-9232f6ae3520")]
    public sealed class ModernSvnPackage : AsyncPackage
    {
        protected override async Task InitializeAsync(CancellationToken cancellationToken, IProgress<ServiceProgressData> progress)
        {
            await JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
            var commands = await GetServiceAsync(typeof(IMenuCommandService)) as OleMenuCommandService;
            if (commands == null) throw new InvalidOperationException("Visual Studio command service unavailable.");
            commands.AddCommand(new MenuCommand((s, e) => JoinableTaskFactory.RunAsync(OpenAsync).FileAndForget("ModernSVN/Open"),
                new CommandID(new Guid("eb7bf83c-cbd9-4b55-8c08-d39e7d175413"), 0x0100)));
        }

        private async Task OpenAsync()
        {
            await JoinableTaskFactory.SwitchToMainThreadAsync(DisposalToken);
            var window = await ShowToolWindowAsync(typeof(PendingChangesWindow), 0, true, DisposalToken) as PendingChangesWindow;
            if (window == null) return;
            var solution = await GetServiceAsync(typeof(SVsSolution)) as IVsSolution;
            string directory = null, file = null, options = null;
            if (solution != null) ErrorHandler.ThrowOnFailure(solution.GetSolutionInfo(out directory, out file, out options));
            var control = (PendingChangesControl)window.Content;
            if (!string.IsNullOrWhiteSpace(directory)) await control.LoadPathAsync(directory);
        }
    }

    [Guid("08a0df24-6bc9-49e4-a7c2-544b890dcc5e")]
    public sealed class PendingChangesWindow : ToolWindowPane
    {
        public PendingChangesWindow() : base(null)
        { Caption = "ModernSVN Pending Changes"; Content = new PendingChangesControl(); }
        protected override void Dispose(bool disposing)
        {
            if (disposing) ((PendingChangesControl)Content).Cancel();
            base.Dispose(disposing);
        }
    }
}
