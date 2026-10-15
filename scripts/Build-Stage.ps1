param([Parameter(Mandatory=$true)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version)
$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)
foreach ($project in @('src/ModernSvn.Core/ModernSvn.Core.csproj','src/ModernSvn.Vsix/ModernSvn.Vsix.csproj')) {
    $content = Get-Content $project -Raw
    $content = $content -replace '<Version>[^<]+</Version>', "<Version>$Version</Version>"
    Set-Content $project $content -Encoding utf8 -NoNewline
}
$manifest = 'src/ModernSvn.Vsix/source.extension.vsixmanifest'
(Get-Content $manifest -Raw) -replace '(Identity[^>]* Version=")[^"]+', "`${1}$Version" | Set-Content $manifest -Encoding utf8 -NoNewline
$package = 'src/ModernSvn.Vsix/ModernSvnPackage.cs'
(Get-Content $package -Raw) -replace '(InstalledProductRegistration\("ModernSVN", "SVN Pending Changes", ")[^"]+', "`${1}$Version" | Set-Content $package -Encoding utf8 -NoNewline
$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe'
$installation = & $vswhere -latest -requires Microsoft.Component.MSBuild -property installationPath
if (!$installation) { throw 'Visual Studio MSBuild not found' }
$msbuild = Join-Path $installation 'MSBuild/Current/Bin/MSBuild.exe'
New-Item -ItemType Directory -Force artifacts | Out-Null
& $msbuild ModernSVN.sln /restore /t:Rebuild /p:Configuration=Release /v:minimal /fl "/flp:logfile=artifacts/build-$Version.log;encoding=UTF-8"
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
$windowsPowerShell = Join-Path $env:SystemRoot 'System32/WindowsPowerShell/v1.0/powershell.exe'
& $windowsPowerShell -NoProfile -STA -File scripts/Test-Window.ps1 -VisualStudioPath $installation -AssemblyPath (Join-Path $PWD 'src/ModernSvn.Vsix/bin/Release/net472/ModernSvn.Vsix.dll') 2>&1 | Tee-Object "artifacts/window-smoke-$Version.log"
if ($LASTEXITCODE -ne 0) { throw 'Compiled WPF window smoke test failed' }
$svn = (Get-Command svn.exe -ErrorAction Stop).Source
$svnadmin = (Get-Command svnadmin.exe -ErrorAction Stop).Source
$fixture = Join-Path $PWD ('artifacts/stage-' + $Version + '-' + [Guid]::NewGuid().ToString('N'))
& tests/ModernSvn.Tests/bin/Release/net472/ModernSvn.Tests.exe $svn $svnadmin $fixture 2>&1 | Tee-Object "artifacts/tests-$Version.log"
if ($LASTEXITCODE -ne 0) { throw 'Tests failed' }
$releaseDir = "releases/v$Version"
New-Item -ItemType Directory -Force $releaseDir | Out-Null
$artifactName = "ModernSVN-$Version.vsix"
Copy-Item src/ModernSvn.Vsix/bin/Release/net472/ModernSvn.Vsix.vsix (Join-Path $releaseDir $artifactName)
Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = [IO.Compression.ZipFile]::OpenRead((Join-Path $PWD "$releaseDir/$artifactName"))
try {
    foreach ($required in @('extension.vsixmanifest','ModernSvn.Vsix.dll','ModernSvn.Core.dll','ModernSvn.Vsix.pkgdef')) {
        if (!$archive.GetEntry($required)) { throw "Missing VSIX entry: $required" }
    }
    $reader = [IO.StreamReader]::new($archive.GetEntry('extension.vsixmanifest').Open())
    try { [xml]$manifestXml = $reader.ReadToEnd() } finally { $reader.Dispose() }
    if ($manifestXml.PackageManifest.Metadata.Identity.Version -ne $Version) { throw 'Wrong VSIX version' }
} finally { $archive.Dispose() }
$assembly = [Reflection.Assembly]::LoadFile((Join-Path $PWD 'src/ModernSvn.Vsix/bin/Release/net472/ModernSvn.Vsix.dll'))
$resourceStream = $assembly.GetManifestResourceStream('VSPackage.resources')
if (!$resourceStream) { $resourceStream = $assembly.GetManifestResourceStream('_EmptyResource.resources') }
$resources = [Resources.ResourceReader]::new($resourceStream)
try { $keys = @(); foreach ($entry in $resources) { $keys += $entry.Key }; if ($keys -notcontains 'Menus.ctmenu') { throw 'Menu resource missing' } } finally { $resources.Dispose() }
$digest = (Get-FileHash "$releaseDir/$artifactName" -Algorithm SHA256).Hash.ToLowerInvariant()
"$digest  $artifactName" | Set-Content "$releaseDir/SHA256SUMS.txt" -Encoding ascii
Get-Content "artifacts/tests-$Version.log" | Where-Object { $_ -notlike 'Fixture retained:*' } | Set-Content "$releaseDir/tests.txt" -Encoding utf8
Copy-Item "artifacts/window-smoke-$Version.log" "$releaseDir/window-smoke.txt"
@("Release build succeeded: $Version", 'VSIX DLLs, dependency, pkgdef, manifest version, menu resource: PASS',
  'Compiled WPF construction, layout, refresh command and row menu smoke: PASS',
  'IDE installation/UI acceptance: NOT EXECUTED', "SHA256: $digest") | Set-Content "$releaseDir/verification.txt" -Encoding utf8
Write-Output "Stage $Version built and tested; publish only after reviewing release notes."
