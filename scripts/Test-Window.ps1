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
    foreach ($name in @('StatusGrid','CommitButton','RefreshButton','CommitMessage','Message')) {
        if (!$control.FindName($name)) { throw "Missing window element: $name" }
    }
    $core = [Reflection.Assembly]::LoadFrom((Join-Path (Split-Path $AssemblyPath -Parent) 'ModernSvn.Core.dll'))
    $entry = [Activator]::CreateInstance($core.GetType('ModernSvn.Core.StatusEntry', $true))
    $entry.Path = 'C:\ModernSVN-smoke-fixture\sample.txt'; $entry.Item = 'modified'; $entry.Properties = 'none'
    $grid = $control.FindName('StatusGrid')
    $grid.ItemsSource = @($entry)
    $control.UpdateLayout()
    $row = $grid.ItemContainerGenerator.ContainerFromIndex(0)
    if (!$row -or !$row.ContextMenu -or $row.ContextMenu.Items.Count -ne 6) { throw 'Row context menu did not materialize' }
    Write-Output 'PASS: Compiled WPF control constructs and completes layout'
    Write-Output 'PASS: Refresh command resolves and required controls exist'
    Write-Output 'PASS: Row creation materializes its independent context menu'
    Write-Output 'Window smoke: 3 checks passed; no IDE installation or visual acceptance implied.'
}
catch { Write-Output $_.Exception.ToString(); exit 1 }
finally {
    if ($control) { $control.Shutdown() }
    [AppDomain]::CurrentDomain.remove_AssemblyResolve($resolver)
}
