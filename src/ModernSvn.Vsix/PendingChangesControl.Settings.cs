using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell.Interop;
using ModernSvn.Core;

namespace ModernSvn.Vsix
{
    public partial class PendingChangesControl
    {
        private ClientSettings settings;
        private DispatcherTimer autoRefreshTimer;
        private Task quietRefreshTask;
        private int contextEpoch;
        private string pendingContext;
        private bool disposed;

        private void InitializeConfiguration()
        {
            try { settings = ClientSettings.Load(); }
            catch (Exception ex) { settings = new ClientSettings(); Message.Text = "设置无法读取，使用默认值：" + ex.Message; }
            client = new SvnClient(settings.Executable, settings.RecoveryDirectory);
            autoRefreshTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(settings.RefreshSeconds) };
            autoRefreshTimer.Tick += AutoRefresh_Tick;
            Loaded += Control_Loaded;
            // Auto-hide can unload the view; only explicit cancellation or shutdown stops an operation.
            Unloaded += (s, e) => { autoRefreshTimer.Stop(); if (!committing) Cancel(); };
        }
        private async Task LoadInitialSolutionAsync()
        {
            try
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
                if (disposed || currentCopy != null || refresh != null || committing || !string.IsNullOrWhiteSpace(PathInput.Text)) return;
                var solution = Package.GetGlobalService(typeof(SVsSolution)) as IVsSolution;
                if (solution == null) return;
                ErrorHandler.ThrowOnFailure(solution.GetSolutionInfo(out var directory, out var file, out var options));
                if (!string.IsNullOrWhiteSpace(directory)) await SetContextAsync(directory);
            }
            catch (Exception ex) { if (!disposed) Message.Text = "读取当前解决方案失败，可手动输入目录刷新：" + ex.Message; }
        }
#pragma warning disable VSTHRD100
        private async void Control_Loaded(object sender, RoutedEventArgs e)
        {
            if (!disposed && settings.AutoRefresh) autoRefreshTimer.Start();
            // Restored tool windows may be created after OnAfterOpenSolution.
            await LoadInitialSolutionAsync();
        }
        private async void AutoRefresh_Tick(object sender, EventArgs e)
        {
            if (disposed || !IsVisible || !IsKeyboardFocusWithin || committing || refresh != null || currentCopy == null || SelectedPaths().Length > 0 || CommitMessage.IsKeyboardFocusWithin || RepositoryUrl.IsKeyboardFocusWithin || rowMenuOpen) return;
            var task = LoadPathAsync(currentCopy.Root, true);
            quietRefreshTask = task;
            try { await task; }
            finally { if (quietRefreshTask == task) quietRefreshTask = null; }
        }
        private async Task StopQuietRefreshAsync()
        {
            if (!quietRead) return;
            var task = quietRefreshTask;
            Cancel();
            if (task != null) await task;
        }
        private async void Settings_Click(object sender, RoutedEventArgs e)
        {
            await StopQuietRefreshAsync();
            if (committing || refresh != null) return;
            autoRefreshTimer.Stop();
            var dialog = new Window { Title = "ModernSVN 设置与会话认证", Width = 620, Height = 530, MinWidth = 420, MinHeight = 300, WindowStartupLocation = WindowStartupLocation.CenterScreen };
            var panel = new StackPanel { Margin = new Thickness(16) };
            Func<string, string, TextBox> field = (label, value) => { panel.Children.Add(new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 3) }); var input = new TextBox { Text = value }; System.Windows.Automation.AutomationProperties.SetName(input, label); panel.Children.Add(input); return input; };
            var executable = field("SVN 可执行文件（认证需要 SVN 1.10+）", settings.Executable);
            var recovery = field("恢复副本目录（不能位于被操作的工作副本内）", settings.RecoveryDirectory);
            var interval = field("自动刷新间隔（2～300 秒；面板获焦且无勾选时）", settings.RefreshSeconds.ToString());
            var auto = new CheckBox { Content = "启用自动刷新", IsChecked = settings.AutoRefresh, Margin = new Thickness(0, 8, 0, 0) }; panel.Children.Add(auto);
            var username = field("会话用户名（留空恢复 SVN 已有认证缓存）", "");
            panel.Children.Add(new TextBlock { Text = "密码（仅内存，通过标准输入传递，不保存）", Margin = new Thickness(0, 8, 0, 3) });
            var password = new PasswordBox(); System.Windows.Automation.AutomationProperties.SetName(password, "会话密码（仅内存保存）"); panel.Children.Add(password);
            var notice = new TextBlock { Text = "不绕过证书验证；本窗口不读取或导出 SVN 缓存密码。非秘密设置保存在本地 settings.xml。", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 8) }; panel.Children.Add(notice);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var cancel = new Button { Content = "取消", IsCancel = true, Padding = new Thickness(14, 5, 14, 5) };
            var save = new Button { Content = "应用", Padding = new Thickness(14, 5, 14, 5), Margin = new Thickness(8, 0, 0, 0) };
            save.Click += (s, args) =>
            {
                try
                {
                    if (!int.TryParse(interval.Text, out var seconds)) throw new ArgumentException("刷新间隔必须为整数。");
                    var next = new ClientSettings { Executable = executable.Text.Trim(), RecoveryDirectory = recovery.Text.Trim(), RefreshSeconds = seconds, AutoRefresh = auto.IsChecked == true };
                    next.Validate();
                    var auth = string.IsNullOrWhiteSpace(username.Text) ? null : new SvnAuthentication(username.Text, password.Password);
                    next.Save(); settings = next; client = new SvnClient(settings.Executable, settings.RecoveryDirectory, auth);
                    autoRefreshTimer.Interval = TimeSpan.FromSeconds(settings.RefreshSeconds);
                    password.Clear(); dialog.DialogResult = true;
                }
                catch (Exception ex) { notice.Text = ex.Message; }
            };
            buttons.Children.Add(cancel); buttons.Children.Add(save); panel.Children.Add(buttons); dialog.Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            ThemeDialog(dialog);
            var owner = Window.GetWindow(this); if (owner != null) dialog.Owner = owner;
            if (dialog.ShowDialog() == true && !string.IsNullOrWhiteSpace(PathInput.Text)) await LoadPathAsync(PathInput.Text);
            password.Clear();
            if (settings.AutoRefresh && IsVisible && !disposed) autoRefreshTimer.Start();
        }
#pragma warning restore VSTHRD100
        private static void ThemeDialog(Window dialog)
        {
            dialog.SetResourceReference(Control.BackgroundProperty, VsBrushes.ToolWindowBackgroundKey);
            dialog.SetResourceReference(Control.ForegroundProperty, VsBrushes.ToolWindowTextKey);
            var style = new Style(typeof(TextBox));
            style.Setters.Add(new Setter(Control.BackgroundProperty, new DynamicResourceExtension(VsBrushes.ToolWindowBackgroundKey)));
            style.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension(VsBrushes.ToolWindowTextKey)));
            dialog.Resources.Add(typeof(TextBox), style);
            var passwordStyle = new Style(typeof(PasswordBox));
            passwordStyle.Setters.Add(new Setter(Control.BackgroundProperty, new DynamicResourceExtension(VsBrushes.ToolWindowBackgroundKey)));
            passwordStyle.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension(VsBrushes.ToolWindowTextKey)));
            dialog.Resources.Add(typeof(PasswordBox), passwordStyle);
        }
        public async Task SetContextAsync(string path)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            contextEpoch++;
            ModernSvnPackage.SourceControl?.Publish(null);
            if (committing) { pendingContext = path ?? ""; return; }
            Cancel();
            currentCopy = null;
            if (string.IsNullOrWhiteSpace(path)) { PathInput.Clear(); RepositoryUrl.Clear(); StatusGrid.ItemsSource = null; RootLabel.Text = "未打开解决方案；可手动输入目录。"; ActionsPanel.IsEnabled = false; CommitButton.IsEnabled = false; return; }
            await LoadPathAsync(path);
        }
        public void Shutdown()
        { disposed = true; autoRefreshTimer?.Stop(); Cancel(); }

        private void EnableProvider_Click(object sender, RoutedEventArgs e)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (!Confirm("启用 ModernSVN provider", "将当前 Visual Studio 的源代码管理 provider 切换为 ModernSVN。\nVisual Studio 可能关闭当前解决方案，需要重新打开；请先保存文件。\n仅主动选择时切换；不改写 .sln 绑定。状态图标来自后台缓存，不在 UI 线程启动 SVN。")) return;
            var registration = Package.GetGlobalService(typeof(IVsRegisterScciProvider)) as IVsRegisterScciProvider;
            if (registration == null) { Message.Text = "Visual Studio 未提供源代码管理注册服务。"; return; }
            int hr = registration.RegisterSourceControlProvider(new Guid(ModernSvnSccProvider.ProviderId));
            Message.Text = ErrorHandler.Succeeded(hr) ? "ModernSVN provider 已选择；刷新状态以更新图标。" : "切换 provider 失败：0x" + hr.ToString("X8");
        }
    }
}
