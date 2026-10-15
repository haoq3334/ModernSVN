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
        private readonly ISvnClient client = new SvnClient(Environment.GetEnvironmentVariable("MODERNSVN_SVN_EXE") ?? "svn.exe");
        public PendingChangesControl() { InitializeComponent(); }
        public void Cancel() { refresh?.Cancel(); }
        private void Cancel_Click(object sender, RoutedEventArgs e) { Cancel(); }
        // WPF routed event requires void; LoadPathAsync handles failures for display.
#pragma warning disable VSTHRD100
        private async void Refresh_Click(object sender, RoutedEventArgs e) { await LoadPathAsync(PathInput.Text); }
        private async void Commit_Click(object sender, RoutedEventArgs e)
        {
            if (committing || refresh != null || currentCopy == null) return;
            var paths = currentCopy.Entries.Where(x => x.IsSelected).Select(x => x.Path).ToArray();
            var root = currentCopy.Root;
            if (paths.Length == 0 || string.IsNullOrWhiteSpace(CommitMessage.Text))
            { Message.Text = "请勾选文件并填写提交说明。"; return; }
            var confirmation = "工作副本：" + root + "\n\n提交以下 " + paths.Length + " 个目标（不递归目录）：\n"
                + string.Join("\n", paths) + "\n\n提交说明：\n" + CommitMessage.Text;
            if (MessageBox.Show(confirmation, "确认 SVN 提交", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
            committing = true;
            var request = new CancellationTokenSource(); refresh = request;
            RefreshButton.IsEnabled = false; PathInput.IsEnabled = false; StatusGrid.IsEnabled = false;
            CommitButton.IsEnabled = false; CommitMessage.IsEnabled = false; CancelButton.IsEnabled = true;
            string result;
            try
            {
                Message.Text = "正在检查目标并提交；中断后需检查服务端日志确认结果。";
                result = "提交命令已完成：\n" + await client.CommitAsync(root, paths, CommitMessage.Text, request.Token);
                CommitMessage.Clear();
            }
            catch (Exception ex) { result = ex.Message; }
            finally
            {
                refresh = null; request.Dispose(); committing = false;
                StatusGrid.IsEnabled = true; CommitMessage.IsEnabled = true;
            }
            await LoadPathAsync(root);
            Message.Text = result + "\n\n刷新结果：" + Message.Text;
        }
#pragma warning restore VSTHRD100

        public async Task LoadPathAsync(string path)
        {
            if (committing) return;
            Cancel();
            var request = new CancellationTokenSource();
            refresh = request;
            PathInput.Text = path;
            RefreshButton.IsEnabled = false; PathInput.IsEnabled = false; CancelButton.IsEnabled = true;
            CommitButton.IsEnabled = false; currentCopy = null;
            StatusGrid.ItemsSource = null; RootLabel.Text = "正在检测工作副本…"; Message.Text = "读取中…";
            try
            {
                if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("请输入工作副本内的本地目录。");
                var copy = await client.ReadAsync(path, request.Token);
                if (refresh != request) return;
                StatusGrid.ItemsSource = copy.Entries;
                currentCopy = copy;
                RootLabel.Text = "工作副本根目录：" + copy.Root;
                Message.Text = copy.Entries.Count == 0 ? "工作副本无本地更改。" : copy.Entries.Count + " 项本地状态；包含未版本化项，不包含 ignored。";
            }
            catch (OperationCanceledException) { if (refresh == request) { RootLabel.Text = "读取已取消"; Message.Text = "已取消，列表已清空。"; } }
            catch (Exception ex) { if (refresh == request) { RootLabel.Text = "未能读取状态"; Message.Text = ex.Message; } }
            finally
            {
                if (refresh == request) { refresh = null; RefreshButton.IsEnabled = true; PathInput.IsEnabled = true; CancelButton.IsEnabled = false; CommitButton.IsEnabled = currentCopy != null; }
                request.Dispose();
            }
        }
    }
}
