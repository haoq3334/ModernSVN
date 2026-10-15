$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)
$fixture = Join-Path $PWD ('artifacts/ide-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force $fixture | Out-Null
$repo = Join-Path $fixture 'repo'; $wc = Join-Path $fixture 'wc'
svnadmin create $repo
if ($LASTEXITCODE -ne 0) { throw 'svnadmin failed' }
svn checkout ([Uri]$repo).AbsoluteUri $wc --non-interactive
if ($LASTEXITCODE -ne 0) { throw 'checkout failed' }
@'
Microsoft Visual Studio Solution File, Format Version 12.00
# Visual Studio Version 17
VisualStudioVersion = 17.0.31903.59
MinimumVisualStudioVersion = 10.0.40219.1
Project("{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}") = "Demo", "Demo.csproj", "{9ADFA79A-E03B-4474-8550-F2B30716C4DF}"
EndProject
Global
EndGlobal
'@ | Set-Content (Join-Path $wc 'Demo.sln') -Encoding utf8
@'
<Project ToolsVersion="15.0" xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
  <PropertyGroup><Configuration Condition="'$(Configuration)'==''">Debug</Configuration><OutputType>Library</OutputType><TargetFrameworkVersion>v4.7.2</TargetFrameworkVersion><OutputPath>bin\Debug\</OutputPath><ProjectGuid>{9ADFA79A-E03B-4474-8550-F2B30716C4DF}</ProjectGuid></PropertyGroup>
  <ItemGroup><Compile Include="Demo.cs"/><Reference Include="System"/></ItemGroup>
  <Import Project="$(MSBuildToolsPath)\Microsoft.CSharp.targets"/>
</Project>
'@ | Set-Content (Join-Path $wc 'Demo.csproj') -Encoding utf8
'public class Demo { public int Version => 1; }' | Set-Content (Join-Path $wc 'Demo.cs') -Encoding utf8
svn add (Join-Path $wc 'Demo.sln') (Join-Path $wc 'Demo.csproj') (Join-Path $wc 'Demo.cs') --non-interactive
if ($LASTEXITCODE -ne 0) { throw 'add failed' }
svn commit -m 'Isolated IDE fixture seed' $wc --non-interactive
if ($LASTEXITCODE -ne 0) { throw 'seed commit failed' }
'// local modification for ModernSVN acceptance' | Add-Content (Join-Path $wc 'Demo.cs') -Encoding utf8
'New local text for Add and Diff acceptance.' | Set-Content (Join-Path $wc 'New.txt') -Encoding utf8
$wc | Set-Content artifacts/ide-fixture-path.txt
Write-Output "IDE fixture: $wc"
