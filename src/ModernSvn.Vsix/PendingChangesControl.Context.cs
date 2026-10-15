using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ModernSvn.Core;

namespace ModernSvn.Vsix
{
    public partial class PendingChangesControl
    {
        public async Task SelectContextPathAsync(string path)
        {
            if (committing || disposed) return;
            string full = Path.GetFullPath(path);
            await SetContextAsync(Directory.Exists(full) ? full : Path.GetDirectoryName(full));
            if (currentCopy == null) return;
            var entries = currentCopy.Entries.ToList();
            var selected = entries.FirstOrDefault(x => string.Equals(Path.GetFullPath(x.Path.Replace('/', Path.DirectorySeparatorChar)), full, StringComparison.OrdinalIgnoreCase));
            if (selected == null && (File.Exists(full) || Directory.Exists(full)) && full.StartsWith(currentCopy.Root.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
            {
                // A clean file is absent from default status, but can still be diffed/deleted from context.
                selected = new StatusEntry { Path = full, Item = "normal", Properties = "none" }; entries.Add(selected);
                currentCopy.Entries = entries;
            }
            if (selected != null) { selected.IsSelected = true; StatusGrid.ItemsSource = entries; StatusGrid.SelectedItem = selected; StatusGrid.ScrollIntoView(selected); }
        }
    }
}
