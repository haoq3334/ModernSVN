using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using ModernSvn.Core;

namespace ModernSvn.Vsix
{
    public partial class PendingChangesControl : UserControl
    {
        private CancellationTokenSource refresh;
        private WorkingCopy currentCopy;
        private bool committing;
        private bool quietRead;
        public bool IsBusy => committing || refresh != null;
        private SvnClient client;
        public PendingChangesControl()
        {
            InitializeComponent(); InitializeConfiguration();
            IsKeyboardFocusWithinChanged += (s, e) => { if (!(bool)e.NewValue && quietRead) Cancel(); };
        }
        private void Details_Click(object sender, RoutedEventArgs e)
        {
            for (int index = 4; index < StatusGrid.Columns.Count; index++)
                StatusGrid.Columns[index].Visibility = DetailsMenu.IsChecked ? Visibility.Visible : Visibility.Collapsed;
        }
        public void Cancel() { refresh?.Cancel(); }
        private void Cancel_Click(object sender, RoutedEventArgs e) { Cancel(); }
        // WPF routed event requires void; LoadPathAsync handles failures for display.
#pragma warning disable VSTHRD100
        private async void Refresh_Click(object sender, RoutedEventArgs e) { await LoadPathAsync(PathInput.Text); }
        private async void Commit_Click(object sender, RoutedEventArgs e)
        {
            await StopQuietRefreshAsync();
            if (committing || refresh != null || currentCopy == null) return;
            var paths = currentCopy.Entries.Where(x => x.IsSelected).Select(x => x.Path).ToArray();
            if (paths.Length == 0 || string.IsNullOrWhiteSpace(CommitMessage.Text))
            { CommitExpander.IsExpanded = true; Message.Text = "请勾选文件并填写提交说明。"; CommitMessage.Focus(); return; }
            var message = CommitMessage.Text;
            var rootBeforePlan = currentCopy.Root;
            CommitPlan plan;
            committing = true; var preparation = new CancellationTokenSource(); refresh = preparation;
            ActionsPanel.IsEnabled = false; CommitButton.IsEnabled = false; StatusGrid.IsEnabled = false; RefreshButton.IsEnabled = false; CancelButton.IsEnabled = true;
            PathInput.IsEnabled = false; CommitMessage.IsEnabled = false;
            Message.Text = "正在校验提交范围、文件内容和属性；大批量目标可能需要一些时间，可取消。";
            try { plan = await client.PrepareCommitAsync(rootBeforePlan, paths, preparation.Token); }
            catch (Exception ex) { Message.Text = ex.Message; return; }
            finally
            {
                refresh = null; preparation.Dispose(); committing = false;
                ActionsPanel.IsEnabled = true; CommitButton.IsEnabled = true; StatusGrid.IsEnabled = true; RefreshButton.IsEnabled = true; CancelButton.IsEnabled = false;
                PathInput.IsEnabled = true; CommitMessage.IsEnabled = true;
                if (pendingContext != null) { var nextContext = pendingContext; pendingContext = null; await SetContextAsync(nextContext); }
            }
            if (disposed || currentCopy == null || !string.Equals(currentCopy.Root, rootBeforePlan, StringComparison.OrdinalIgnoreCase)) return;
            await RunWriteAsync("提交", "目录递归变化以及所需新增父目录/移动另一端均已展开。以下为实际目标（未版本化项不会自动添加）：\n"
                + string.Join("\n", plan.Targets) + "\n\n提交说明：\n" + message,
                (root, token) => client.CommitAsync(root, paths, message, token, plan.Targets, plan.Fingerprint), true);
        }
        private async void Update_Click(object sender, RoutedEventArgs e)
        {
            await RunWriteAsync("更新工作副本", "更新整个工作副本到 HEAD（不更新 externals）。\n本地修改会参与合并，冲突保留待处理；取消不能撤销已应用的更新。",
                (root, token) => client.UpdateAsync(root, token));
        }
        private string[] SelectedPaths() => currentCopy?.Entries.Where(x => x.IsSelected).Select(x => x.Path).ToArray() ?? new string[0];
        private async void Add_Click(object sender, RoutedEventArgs e)
        {
            var paths = SelectedPaths();
            if (paths.Length == 0) { Message.Text = "请勾选待添加的未版本化项。"; return; }
            await RunWriteAsync("添加", "将以下目录及子项递归加入版本管理（遵循 SVN ignore），尚不提交：\n" + string.Join("\n", paths),
                (root, token) => client.AddAsync(root, paths, token));
        }
        private async void Delete_Click(object sender, RoutedEventArgs e)
        {
            var paths = SelectedPaths();
            if (paths.Length == 0) { Message.Text = "请勾选待标记删除的项。"; return; }
            await RunWriteAsync("标记删除", "以下目录及子项将从版本管理中计划删除，下次 Commit 生效。保留本地文件（--keep-local），不清除磁盘内容：\n" + string.Join("\n", paths),
                (root, token) => client.DeleteAsync(root, paths, token));
        }
        private async void Revert_Click(object sender, RoutedEventArgs e)
        {
            var paths = SelectedPaths();
            if (paths.Length == 0) { Message.Text = "请勾选待撤销的项。"; return; }
            await RunWriteAsync("撤销修改", "将所选目录及子项递归恢复到 BASE，丢弃本地文本、属性及计划操作。\n执行前保存恢复副本（默认 %LOCALAPPDATA%/ModernSVN/Recovery）；副本失败则不撤销。\n撤销不能靠取消按钮回滚；需要时根据副本手动恢复。\n\n" + string.Join("\n", paths),
                (root, token) => client.RevertAsync(root, paths, token));
        }
        private async void Resolve_Click(object sender, RoutedEventArgs e)
        {
            var paths = SelectedPaths();
            if (paths.Length == 0) { Message.Text = "请勾选已手工处理的冲突项。"; return; }
            await RunWriteAsync("标记已解决", "请先编辑并保存文件、处理属性/树冲突。保留当前 working 内容，仅清除所选项的冲突状态（不递归）。\n本操作不自动合并，不选择覆盖本地或远程版本；执行前创建恢复副本。\n\n" + string.Join("\n", paths),
                (root, token) => client.ResolveAsync(root, paths, token));
        }
        private async void Diff_Click(object sender, RoutedEventArgs e)
        {
            await StopQuietRefreshAsync();
            if (committing || refresh != null || currentCopy == null) return;
            var paths = SelectedPaths();
            if (paths.Length == 0 && StatusGrid.SelectedItem is StatusEntry entry) paths = new[] { entry.Path };
            if (paths.Length == 0) { Message.Text = "请勾选目标或选中一行。"; return; }
            await ShowDiffAsync(paths);
        }

        private async Task ShowDiffAsync(string[] paths)
        {
            await StopQuietRefreshAsync();
            if (committing || refresh != null || currentCopy == null) return;
            var root = currentCopy.Root;
            var readEpoch = contextEpoch;
            committing = true;
            var request = new CancellationTokenSource(); refresh = request;
            RefreshButton.IsEnabled = false; PathInput.IsEnabled = false; StatusGrid.IsEnabled = false;
            CommitButton.IsEnabled = false; ActionsPanel.IsEnabled = false; CancelButton.IsEnabled = true;
            try
            {
                Message.Text = "读取差异中…";
                var diff = await client.DiffAsync(root, paths, request.Token);
                if (disposed || readEpoch != contextEpoch) return;
                var viewer = new Window { Title = "ModernSVN 差异（只读）", Width = 1050, Height = 720, WindowStartupLocation = WindowStartupLocation.CenterScreen };
                viewer.Content = new TextBox { Text = diff, IsReadOnly = true, AcceptsReturn = true, AcceptsTab = true,
                    FontFamily = new System.Windows.Media.FontFamily("Consolas"), HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
                var owner = Window.GetWindow(this); if (owner != null) viewer.Owner = owner;
                ThemeDialog(viewer);
                viewer.Show(); Message.Text = "差异已打开，只读；可选择复制。";
            }
            catch (OperationCanceledException) { Message.Text = "差异读取已取消。"; }
            catch (Exception ex) { Message.Text = ex.Message; }
            finally
            {
                refresh = null; request.Dispose(); committing = false;
                RefreshButton.IsEnabled = true; PathInput.IsEnabled = true; StatusGrid.IsEnabled = true;
                CommitButton.IsEnabled = currentCopy != null; ActionsPanel.IsEnabled = currentCopy != null; CancelButton.IsEnabled = false;
                if (!disposed && pendingContext != null) { var nextContext = pendingContext; pendingContext = null; await SetContextAsync(nextContext); }
            }
        }
#pragma warning restore VSTHRD100

        private async Task RunWriteAsync(string title, string details, Func<string, CancellationToken, Task<string>> operation, bool clearMessage = false)
        {
            await StopQuietRefreshAsync();
            if (committing || refresh != null || currentCopy == null) return;
            var root = currentCopy.Root;
            var epoch = contextEpoch;
            if (!Confirm("确认 SVN " + title, "工作副本：" + root + "\n\n" + details)) return;
            committing = true;
            var request = new CancellationTokenSource(); refresh = request;
            RefreshButton.IsEnabled = false; PathInput.IsEnabled = false; StatusGrid.IsEnabled = false;
            CommitButton.IsEnabled = false; CommitMessage.IsEnabled = false; CancelButton.IsEnabled = true;
            ActionsPanel.IsEnabled = false;
            string result; bool succeeded = false;
            try
            {
                Message.Text = "正在" + title + "；中断后需刷新并检查实际结果。";
                result = title + "命令已完成：\n" + await operation(root, request.Token);
                succeeded = true;
                if (clearMessage) CommitMessage.Clear();
            }
            catch (Exception ex) { result = ex.Message; }
            finally
            {
                refresh = null; request.Dispose(); committing = false;
                StatusGrid.IsEnabled = true; CommitMessage.IsEnabled = true;
            }
            try { result += "\n操作记录：" + OperationJournal.Record(root, title, result, succeeded); }
            catch (Exception ex) { result += "\n操作记录未能保存：" + ex.Message; }
            if (disposed) return;
            if (epoch != contextEpoch)
            {
                var next = pendingContext; pendingContext = null; await SetContextAsync(next); return;
            }
            await LoadPathAsync(root);
            Message.Text = result + "\n\n刷新结果：" + Message.Text;
        }

        private bool Confirm(string title, string details)
        {
            var dialog = new Window { Title = title, Width = 740, Height = 500, WindowStartupLocation = WindowStartupLocation.CenterScreen };
            var panel = new DockPanel { Margin = new Thickness(12) };
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
            var cancel = new Button { Content = "取消", IsCancel = true, Padding = new Thickness(16, 5, 16, 5) };
            var accept = new Button { Content = "确认执行", Padding = new Thickness(16, 5, 16, 5), Margin = new Thickness(8, 0, 0, 0) };
            accept.Click += (s, e) => dialog.DialogResult = true;
            buttons.Children.Add(cancel); buttons.Children.Add(accept); DockPanel.SetDock(buttons, Dock.Bottom); panel.Children.Add(buttons);
            panel.Children.Add(new TextBox { Text = details, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            dialog.Content = panel;
            ThemeDialog(dialog);
            var owner = Window.GetWindow(this); if (owner != null) dialog.Owner = owner;
            return dialog.ShowDialog() == true;
        }

        public async Task LoadPathAsync(string path, bool quiet = false)
        {
            if (committing || disposed) return;
            var previousRoot = currentCopy?.Root;
            var checkedPaths = new System.Collections.Generic.HashSet<string>(SelectedPaths(), StringComparer.OrdinalIgnoreCase);
            Cancel();
            var request = new CancellationTokenSource();
            refresh = request;
            quietRead = quiet;
            if (!quiet)
            {
                PathInput.Text = path;
                RefreshButton.IsEnabled = false; PathInput.IsEnabled = false; CancelButton.IsEnabled = true;
                CommitButton.IsEnabled = false; currentCopy = null; ActionsPanel.IsEnabled = false;
                StatusGrid.ItemsSource = null; RootLabel.Tag = null; RepositoryUrl.Clear();
                RootLabel.Text = "正在检测工作副本…"; Message.Text = "读取中…";
            }
            var previousMessage = Message.Text;
            try
            {
                if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("请输入工作副本内的本地目录。");
                var copy = await client.ReadAsync(path, request.Token);
                if (refresh != request || (quiet && (rowMenuOpen || !IsVisible || !IsKeyboardFocusWithin || SelectedPaths().Length > 0 || CommitMessage.IsKeyboardFocusWithin || RepositoryUrl.IsKeyboardFocusWithin))) return;
                if (ModernSvnPackage.SourceControl?.Active == true)
                {
                    try
                    {
                        var snapshot = await client.ReadSnapshotAsync(copy.Root, request.Token);
                        if (refresh != request) return;
                        ModernSvnPackage.SourceControl.Publish(snapshot);
                    }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception)
                    {
                        await Microsoft.VisualStudio.Shell.ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
                        if (refresh == request) ModernSvnPackage.SourceControl.Publish(null);
                    }
                }
                if (refresh != request || (quiet && (rowMenuOpen || !IsVisible || !IsKeyboardFocusWithin || SelectedPaths().Length > 0 || CommitMessage.IsKeyboardFocusWithin || RepositoryUrl.IsKeyboardFocusWithin))) return;
                RootLabel.Tag = copy.Root;
                RepositoryUrl.Text = copy.Url ?? "";
                if (string.Equals(previousRoot, copy.Root, StringComparison.OrdinalIgnoreCase))
                    foreach (var entry in copy.Entries) entry.IsSelected = checkedPaths.Contains(entry.Path);
                StatusGrid.ItemsSource = copy.Entries;
                currentCopy = copy;
                int conflicts = copy.Entries.Count(x => x.Item == "conflicted" || x.Properties == "conflicted" || x.TreeConflicted);
                RootLabel.Text = "工作副本根目录：" + copy.Root;
                if (quiet) RootLabel.Text += " （自动刷新 " + DateTime.Now.ToString("HH:mm:ss") + "）";
                Message.Text = copy.Entries.Count == 0 ? "工作副本无本地更改。" : copy.Entries.Count + " 项本地状态；包含未版本化项，不包含 ignored。";
                if (conflicts > 0) Message.Text += " 存在 " + conflicts + " 项冲突，需要处理后再提交/更新。";
                if (quiet) Message.Text = previousMessage;
            }
            catch (OperationCanceledException) { if (refresh == request && !quiet) { StatusGrid.ItemsSource = null; RepositoryUrl.Clear(); RootLabel.Text = "读取已取消"; Message.Text = "已取消，列表已清空。"; } }
            catch (Exception ex) { if (refresh == request) { StatusGrid.ItemsSource = null; currentCopy = null; RootLabel.Tag = null; RepositoryUrl.Clear(); RootLabel.Text = "未能读取状态"; Message.Text = ex.Message; CommitButton.IsEnabled = false; ActionsPanel.IsEnabled = false; } }
            finally
            {
                if (refresh == request)
                {
                    refresh = null; quietRead = false;
                    if (!quiet) { RefreshButton.IsEnabled = true; PathInput.IsEnabled = true; CancelButton.IsEnabled = false; CommitButton.IsEnabled = currentCopy != null; ActionsPanel.IsEnabled = currentCopy != null; }
                }
                request.Dispose();
            }
        }
    }
}
