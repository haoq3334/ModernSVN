param([Parameter(Mandatory=$true)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version, [switch]$ResumeRelease)
$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)
$releaseDir = "releases/v$Version"
$notesFile = "$releaseDir/RELEASE_NOTES.md"
if (!(Test-Path $notesFile) -or !(Test-Path "$releaseDir/verification.txt")) { throw 'Build verification and release notes required' }
$artifactName = "ModernSVN-$Version.vsix"
$expected = ((Get-Content "$releaseDir/SHA256SUMS.txt" -Raw).Split(' ')[0]).Trim()
if ((Get-FileHash "$releaseDir/$artifactName" -Algorithm SHA256).Hash.ToLowerInvariant() -ne $expected) { throw 'Artifact digest mismatch' }
if (!$ResumeRelease) {
git add -- src tests scripts docs releases .github AGENTS.md README.md task_plan.md findings.md progress.md .gitignore
if ($LASTEXITCODE -ne 0) { throw 'Git stage failed' }
git diff --cached --check
if ($LASTEXITCODE -ne 0) { throw 'Git whitespace verification failed' }
git diff --cached --quiet
if ($LASTEXITCODE -eq 1) { git commit -F $notesFile; if ($LASTEXITCODE -ne 0) { throw 'Git commit failed' } }
function Push-Checked([string[]]$GitArgs) {
    for ($attempt = 0; $attempt -lt 3; $attempt++) { & git @GitArgs; if ($LASTEXITCODE -eq 0) { return } }
    throw 'Git push failed after three attempts; local commit retained'
}
Push-Checked @('push','origin','main')
git rev-parse --verify --quiet "refs/tags/v$Version" | Out-Null
if ($LASTEXITCODE -ne 0) { git tag -a "v$Version" -F $notesFile; if ($LASTEXITCODE -ne 0) { throw 'Tag creation failed' } }
Push-Checked @('push','origin',"v$Version")
}
$env:GIT_TERMINAL_PROMPT = '0'; $env:GCM_INTERACTIVE = 'Never'
$credential = "protocol=https`nhost=github.com`n`n" | git credential fill
if ($LASTEXITCODE -ne 0) { throw 'GitHub credentials unavailable' }
$fields = @{}
foreach ($line in $credential) { $pair = $line.Split('=',2); if ($pair.Length -eq 2) { $fields[$pair[0]] = $pair[1] } }
$headers = @{Authorization='Bearer ' + $fields.password; Accept='application/vnd.github+json'; 'User-Agent'='ModernSVN-Publish'}
$api = 'https://api.github.com/repos/haoq3334/ModernSVN'
$release = $null
try { $release = Invoke-RestMethod "$api/releases/tags/v$Version" -Headers $headers }
catch { if ([int]$_.Exception.Response.StatusCode -ne 404) { throw } }
if (!$release) {
    $body = @{tag_name="v$Version"; target_commitish=(git rev-parse HEAD).Trim(); name="ModernSVN v$Version 预发布版";
        body=(Get-Content $notesFile -Raw); draft=$false; prerelease=$true} | ConvertTo-Json
    $release = Invoke-RestMethod -Method Post "$api/releases" -Headers $headers -ContentType 'application/json; charset=utf-8' -Body ([Text.Encoding]::UTF8.GetBytes($body))
}
$assetNames = @($artifactName,'SHA256SUMS.txt','RELEASE_NOTES.md','tests.txt','verification.txt')
if (Test-Path "$releaseDir/window-smoke.txt") { $assetNames += 'window-smoke.txt' }
if (Test-Path "$releaseDir/performance.txt") { $assetNames += 'performance.txt' }
foreach ($name in $assetNames) {
    if ($release.assets.name -contains $name) { continue }
    $endpoint = $release.upload_url.Split('{')[0] + '?name=' + [Uri]::EscapeDataString($name)
    $asset = Invoke-RestMethod -Method Post $endpoint -Headers $headers -ContentType 'application/octet-stream' -InFile "$releaseDir/$name"
    if ($asset.state -ne 'uploaded') { throw "Upload incomplete: $name" }
}
$verified = Invoke-RestMethod "$api/releases/tags/v$Version" -Headers $headers
$vsix = $verified.assets | Where-Object name -eq $artifactName
if (!$vsix -or ($vsix.digest -and $vsix.digest -ne ('sha256:' + $expected))) { throw 'Remote asset verification failed' }
$remote = Invoke-RestMethod "$api/git/ref/heads/main" -Headers $headers
if ($remote.object.sha -ne (git rev-parse HEAD).Trim()) { throw 'Remote main differs from local HEAD' }
Write-Output "Published and verified $($verified.html_url)"
