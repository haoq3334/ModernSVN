param(
    [Parameter(Mandatory=$true)][string]$VisualStudioPath,
    [Parameter(Mandatory=$true)][string]$AssemblyPath
)
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Window smoke test requires Windows PowerShell -STA' }
Add-Type -AssemblyName PresentationFramework, PresentationCore, WindowsBase
$AssemblyPath = [IO.Path]::GetFullPath($AssemblyPath)
$script:windowAssemblyDirs = @(
    (Split-Path $AssemblyPath -Parent),
    (Join-Path $VisualStudioPath 'Common7/IDE/PublicAssemblies'),
    (Join-Path $VisualStudioPath 'Common7/IDE/PrivateAssemblies')
)
$resolver = [ResolveEventHandler]{
    param($sender, $eventArgs)
    $name = ([Reflection.AssemblyName]::new($eventArgs.Name)).Name + '.dll'
    foreach ($directory in $script:windowAssemblyDirs) {
        $candidate = Join-Path $directory $name
        if (Test-Path -LiteralPath $candidate) { return [Reflection.Assembly]::LoadFrom($candidate) }
    }
    return $null
}
[AppDomain]::CurrentDomain.add_AssemblyResolve($resolver)
$control = $null
try {
    $assembly = [Reflection.Assembly]::LoadFrom($AssemblyPath)
    $control = [Activator]::CreateInstance($assembly.GetType('ModernSvn.Vsix.PendingChangesControl', $true))
    $control.Measure([Windows.Size]::new(960, 720))
    $control.Arrange([Windows.Rect]::new(0, 0, 960, 720))
    $control.UpdateLayout()
    if ($control.InputBindings.Count -ne 1 -or $control.InputBindings[0].Command -ne [Windows.Input.NavigationCommands]::Refresh) {
        throw 'Refresh shortcut did not resolve to the WPF navigation command'
    }
    foreach ($name in @('StatusGrid','CommitButton','RefreshButton','CommitMessage','Message','RepositoryUrl')) {
        if (!$control.FindName($name)) { throw "Missing window element: $name" }
    }
    $urlInput = $control.FindName('RepositoryUrl')
    if (!$urlInput.IsReadOnly -or !$urlInput.IsEnabled) { throw 'SVN URL must be read-only but selectable' }
    $urlInput.Text = 'https://svn.example.invalid/repository/branches/feature%20中文/path'
    $urlInput.SelectAll()
    if ($urlInput.SelectedText -ne $urlInput.Text) { throw 'SVN URL cannot be selected for copying' }
    $core = [Reflection.Assembly]::LoadFrom((Join-Path (Split-Path $AssemblyPath -Parent) 'ModernSvn.Core.dll'))
    $entry = [Activator]::CreateInstance($core.GetType('ModernSvn.Core.StatusEntry', $true))
    $entry.Path = 'C:\ModernSVN-smoke-fixture\sample.txt'; $entry.Item = 'modified'; $entry.Properties = 'none'
    $grid = $control.FindName('StatusGrid')
    $control.FindName('RootLabel').Tag = 'C:\ModernSVN-smoke-fixture'
    $grid.ItemsSource = @($entry)
    $control.UpdateLayout()
    $row = $grid.ItemContainerGenerator.ContainerFromIndex(0)
    if (!$row -or !$row.ContextMenu -or $row.ContextMenu.Items.Count -ne 6) { throw 'Row context menu did not materialize' }
    $cell = $grid.Columns[1].GetCellContent($row)
    if ($cell.Text -ne 'sample.txt') { throw 'Status path did not render relative to its working copy root' }
    $entry.Properties = 'conflicted'; $grid.Items.Refresh(); $control.UpdateLayout()
    $row = $grid.ItemContainerGenerator.ContainerFromIndex(0)
    if (!$grid.Columns[2].GetCellContent($row).Text.Contains([char]0x51B2)) { throw 'Property conflict is missing from the visible summary' }
    $control.Measure([Windows.Size]::new(1200, 280))
    $control.Arrange([Windows.Rect]::new(0, 0, 1200, 280)); $control.UpdateLayout()
    if ($control.FindName('CommitExpander').IsExpanded -or $grid.ActualHeight -lt 140) { throw 'Compact layout does not leave enough space for status rows' }
    $draft = $control.FindName('CommitMessage'); $draft.Text = 'Preserve this draft'
    $expander = $control.FindName('CommitExpander'); $expander.IsExpanded = $true; $control.UpdateLayout()
    $body = $expander.Template.FindName('Body', $expander)
    if ($body.Visibility -ne [Windows.Visibility]::Visible -or $draft.ActualHeight -lt 40) { throw 'Commit editor does not appear when expanded' }
    $expander.IsExpanded = $false; $control.UpdateLayout()
    if ($body.Visibility -ne [Windows.Visibility]::Collapsed -or $draft.Text -ne 'Preserve this draft') { throw 'Collapsing the commit editor lost its draft or failed to hide it' }
    $expander.IsExpanded = $true
    $control.Measure([Windows.Size]::new(400, 190))
    $control.Arrange([Windows.Rect]::new(0, 0, 400, 190)); $control.UpdateLayout()
    $viewport = $control.FindName('LayoutViewport')
    if ($grid.ActualHeight -lt 80 -or $viewport.ScrollableHeight -le 0) { throw 'Short expanded pane lost its rows or scrolling fallback' }
    $viewport.ScrollToBottom(); $control.UpdateLayout()
    if ($viewport.VerticalOffset -le 0) { throw 'Short pane list cannot be reached by scrolling' }
    $expander.IsExpanded = $false; $viewport.ScrollToTop()
    $rows = New-Object 'System.Collections.Generic.List[object]'
    for ($i = 0; $i -lt 10000; $i++) {
        $item = [Activator]::CreateInstance($core.GetType('ModernSvn.Core.StatusEntry', $true))
        $item.Path = 'C:\ModernSVN-smoke-fixture\file-' + $i + '.txt'; $item.Item = 'modified'; $item.Properties = 'none'
        $rows.Add($item)
    }
    $grid.ItemsSource = $rows
    $control.Measure([Windows.Size]::new(1200, 720))
    $control.Arrange([Windows.Rect]::new(0, 0, 1200, 720)); $control.UpdateLayout()
    $realized = 0
    for ($i = 0; $i -lt $rows.Count; $i++) {
        if ($grid.ItemContainerGenerator.ContainerFromIndex($i)) { $realized++ }
    }
    if ($grid.Items.Count -ne 10000 -or $realized -lt 1 -or $realized -gt 100) { throw "Large list did not virtualize: $realized realized rows" }
    $control.Dispatcher.Invoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, [Action]{}) | Out-Null
    $control.UpdateLayout()
    if ($grid.Columns[1].ActualWidth -lt 600 -or $grid.Columns[2].ActualWidth -lt 170) { throw ("Scrolling layout squeezed columns: path={0}, status={1}, viewport={2}, body={3}" -f $grid.Columns[1].ActualWidth,$grid.Columns[2].ActualWidth,$viewport.ViewportWidth,$control.FindName('LayoutBody').ActualWidth) }
    $actions = $control.FindName('ActionsMenu')
    $rowMenu = $row.ContextMenu
    $sharedStyle = $control.Resources['ModernSvnContextMenu']
    if (!$actions -or $actions.Style -ne $sharedStyle -or $rowMenu.Style -ne $sharedStyle) { throw 'Toolbar and row menus do not share the theme template' }
    $backgroundKey = [Microsoft.VisualStudio.Shell.VsBrushes]::ToolWindowBackgroundKey
    $foregroundKey = [Microsoft.VisualStudio.Shell.VsBrushes]::ToolWindowTextKey
    foreach ($palette in @(@('#252526','#F1F1F1'), @('#FFFFFF','#1E1E1E'))) {
        foreach ($menu in @($actions, $rowMenu)) {
            $background = [Windows.Media.BrushConverter]::new().ConvertFromString($palette[0])
            $foreground = [Windows.Media.BrushConverter]::new().ConvertFromString($palette[1])
            $menu.Resources[$backgroundKey] = $background; $menu.Resources[$foregroundKey] = $foreground
            $menu.ApplyTemplate() | Out-Null
            $frame = $menu.Template.FindName('MenuFrame', $menu)
            if (!$frame -or $frame.Background.Color -ne $background.Color -or $menu.Foreground.Color -ne $foreground.Color) { throw 'Popup background and foreground are not paired theme resources' }
            $probe = [Windows.Controls.MenuItem]::new()
            $probe.Header = 'Theme contrast probe'; $probe.Style = $menu.ItemContainerStyle
            $probe.Resources[$backgroundKey] = $background; $probe.Resources[$foregroundKey] = $foreground
            $probe.ApplyTemplate() | Out-Null
            $chrome = $probe.Template.FindName('MenuItemChrome', $probe)
            $header = $probe.Template.FindName('MenuHeader', $probe)
            if (!$chrome -or $chrome.Background.Color -ne $background.Color -or $probe.Foreground.Color -ne $foreground.Color) { throw 'Menu entry lost themed text/background pairing' }
            $probe.IsEnabled = $false
            if ($header.Opacity -lt 0.5 -or $probe.Foreground.Color -ne $foreground.Color) { throw 'Disabled entry text is not readable in this palette' }
            $probe.IsCheckable = $true; $probe.IsChecked = $true
            if ($probe.Template.FindName('CheckMark', $probe).Visibility -ne [Windows.Visibility]::Visible) { throw 'Checkable menu entry lost its check mark' }
        }
    }
    if (!$control.FindName('DetailsMenu').IsCheckable) { throw 'Details option no longer exposes a checkable menu item' }
    # Exercise the real Unloaded event with live cancellation sources: hiding must
    # cancel a status read, but must not implicitly cancel a confirmed operation.
    $flags = [Reflection.BindingFlags]'Instance,NonPublic'
    $busyField = $control.GetType().GetField('committing', $flags)
    $requestField = $control.GetType().GetField('refresh', $flags)
    $operation = [Threading.CancellationTokenSource]::new()
    $busyField.SetValue($control, $true); $requestField.SetValue($control, $operation)
    $control.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.FrameworkElement]::UnloadedEvent))
    if ($operation.IsCancellationRequested) { throw 'Auto-hide cancelled an active operation' }
    $busyField.SetValue($control, $false)
    $control.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.FrameworkElement]::UnloadedEvent))
    if (!$operation.IsCancellationRequested) { throw 'Hiding did not cancel an idle status read' }
    $requestField.SetValue($control, $null); $operation.Dispose()
    $shutdownRequest = [Threading.CancellationTokenSource]::new()
    $busyField.SetValue($control, $true); $requestField.SetValue($control, $shutdownRequest)
    $control.Shutdown()
    if (!$shutdownRequest.IsCancellationRequested) { throw 'Shutdown failed to cancel an active operation' }
    $requestField.SetValue($control, $null); $shutdownRequest.Dispose()
    Write-Output 'PASS: Compiled WPF control constructs and completes layout'
    Write-Output 'PASS: Refresh command resolves and required controls exist'
    Write-Output 'PASS: Row creation materializes its independent context menu'
    Write-Output 'PASS: Status paths render relative to the working copy root'
    Write-Output 'PASS: Property conflicts remain visible with detailed columns collapsed'
    Write-Output 'PASS: 280px-high layout leaves at least 140px for status rows'
    Write-Output 'PASS: Commit editor expands and collapses without losing the draft'
    Write-Output 'PASS: Unloading preserves active operations and cancels status reads'
    Write-Output 'PASS: Explicit shutdown cancels active operations'
    Write-Output "PASS: 10000 status records virtualize to $realized realized rows"
    Write-Output 'PASS: Short expanded pane retains rows with a reachable scrolling fallback'
    Write-Output 'PASS: Scrolling layout preserves path and status column widths'
    Write-Output 'PASS: Toolbar and per-row menus share the theme template'
    Write-Output 'PASS: Dark theme pairs popup and entry foreground/background, including disabled text'
    Write-Output 'PASS: Light theme pairs popup and entry foreground/background, including disabled text'
    Write-Output 'PASS: Checkable menu entries retain their visible check mark'
    Write-Output 'PASS: SVN URL field is read-only and enabled'
    Write-Output 'PASS: SVN URL can be selected in full for copying'
    Write-Output 'Window smoke: 18 checks passed; no IDE installation or visual acceptance implied.'
}
catch { Write-Output $_.Exception.ToString(); exit 1 }
finally {
    if ($control) { $control.Shutdown() }
    [AppDomain]::CurrentDomain.remove_AssemblyResolve($resolver)
}
