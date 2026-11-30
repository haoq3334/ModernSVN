using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using ModernSvn.Core;

namespace ModernSvn.Vsix
{
    public partial class PendingChangesControl
    {
        private bool rowMenuOpen;

        private void ActionsMenu_Click(object sender, RoutedEventArgs e)
        {
            if (committing || (refresh != null && !quietRead)) return;
            rowMenuOpen = true;
            if (quietRead) Cancel();
            ActionsMenu.PlacementTarget = ActionsMenuButton;
            ActionsMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            ActionsMenu.IsOpen = true;
        }

        private void ActionsMenu_Closed(object sender, RoutedEventArgs e) => rowMenuOpen = false;


        private void StatusGrid_LoadingRow(object sender, DataGridRowEventArgs e)
        {
            // Each recycled row receives its own menu and explicit placement target.
            var context = new ContextMenu { Style = (Style)FindResource("ModernSvnContextMenu") };
            context.Closed += (s, args) => rowMenuOpen = false;
            Action<string, string> add = (header, tag) =>
            {
                var item = new MenuItem { Header = header, Tag = tag };
                item.Click += RowAction_Click; context.Items.Add(item);
            };
            add("查看此项差异", "diff"); context.Items.Add(new Separator { Style = (Style)FindResource("ModernSvnMenuSeparator") });
            add("添加此项到版本管理…", "add");
            add("标记此项删除（保留本地）…", "delete");
            add("撤销此项修改（先备份）…", "revert");
            add("标记此项已解决…", "resolve");
            e.Row.ContextMenu = context;
        }

        private void Row_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            if (!(sender is DataGridRow row) || !(row.Item is StatusEntry entry) || committing || (refresh != null && !quietRead) || currentCopy == null)
            { e.Handled = true; return; }
            rowMenuOpen = true;
            if (quietRead) Cancel();
            StatusGrid.SelectedItem = entry;
            bool conflict = entry.Item == "conflicted" || entry.Properties == "conflicted" || entry.TreeConflicted;
            foreach (var item in row.ContextMenu.Items)
            {
                if (!(item is MenuItem menu)) continue;
                switch ((string)menu.Tag)
                {
                    case "add": menu.IsEnabled = entry.Item == "unversioned"; break;
                    case "delete": menu.IsEnabled = entry.Item != "unversioned" && entry.Item != "deleted" && !conflict; break;
                    case "revert": menu.IsEnabled = entry.Item != "unversioned" && (entry.Item != "normal" || entry.Properties == "modified" || conflict); break;
                    case "resolve": menu.IsEnabled = conflict; break;
                    default: menu.IsEnabled = true; break;
                }
            }
        }

#pragma warning disable VSTHRD100
        private async void RowAction_Click(object sender, RoutedEventArgs e)
        {
            await StopQuietRefreshAsync();
            if (IsBusy || currentCopy == null || !(sender is MenuItem menu)) return;
            // ContextMenu has its own visual tree. Use its explicit placement target, never checked rows.
            var context = ItemsControl.ItemsControlFromItemContainer(menu) as ContextMenu;
            var row = context?.PlacementTarget as DataGridRow;
            if (!(row?.Item is StatusEntry entry) || !currentCopy.Entries.Contains(entry)) return;
            var paths = new[] { entry.Path };
            try
            {
                switch ((string)menu.Tag)
                {
                    case "diff": await ShowDiffAsync(paths); break;
                    case "add": await RunWriteAsync("添加", "仅当前项（目录递归，尊重忽略规则），不自动提交：\n" + entry.Path,
                        (root, token) => client.AddAsync(root, paths, token)); break;
                    case "delete": await RunWriteAsync("标记删除", "仅当前项（目录递归）；保留本地内容，下次提交生效：\n" + entry.Path,
                        (root, token) => client.DeleteAsync(root, paths, token)); break;
                    case "revert": await RunWriteAsync("撤销修改", "仅当前项（目录递归）恢复到BASE，丢弃本地修改；先保存恢复副本，失败不撤销。移动需从勾选项菜单明确选择两端。\n" + entry.Path,
                        (root, token) => client.RevertAsync(root, paths, token)); break;
                    case "resolve": await RunWriteAsync("标记已解决", "仅当前项，不递归。请先手工处理并保存内容，保留working并创建恢复副本：\n" + entry.Path,
                        (root, token) => client.ResolveAsync(root, paths, token)); break;
                }
            }
            catch (Exception ex) { Message.Text = ex.Message; }
        }
#pragma warning restore VSTHRD100
    }
}
