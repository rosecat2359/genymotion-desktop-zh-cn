param(
    [string]$Root = 'D:\Genymotion',
    [string]$Resources = (Join-Path $PSScriptRoot 'build'),
    [string]$WorkDir = (Join-Path $PSScriptRoot 'build\it')
)
$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$null = New-Item -ItemType Directory -Path $WorkDir -Force
$exe = Join-Path $WorkDir 'TestInstaller.exe'
$launchpad = Join-Path $Resources 'launchpad_zh_cn.qm'
$player = Join-Path $Resources 'player_zh_cn.qm'
& $compiler /nologo /codepage:65001 /langversion:5 /platform:x64 /warnaserror+ /target:exe "/win32manifest:$PSScriptRoot\app.manifest" "/out:$exe" "/resource:$launchpad,launchpad_zh_cn.qm" "/resource:$player,player_zh_cn.qm" (Join-Path $PSScriptRoot 'TestInstaller.cs') (Join-Path $PSScriptRoot 'Installer.cs')
if ($LASTEXITCODE -ne 0) { throw 'TestInstaller compilation failed' }
& $exe (Resolve-Path -LiteralPath $Root).ProviderPath
if ($LASTEXITCODE -ne 0) { throw 'TestInstaller failed' }
