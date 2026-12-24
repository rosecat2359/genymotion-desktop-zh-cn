param([string]$Root = 'D:\Genymotion',[switch]$Tests)
$ErrorActionPreference='Stop'
Push-Location $PSScriptRoot
try {
    $framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
    $csc = Join-Path $framework 'csc.exe'
    & python catalog.py $Root
    if ($LASTEXITCODE) { throw 'Failed to compile translations' }
    $options = @('/nologo','/codepage:65001','/platform:x64','/langversion:5','/warnaserror+','/optimize+',
        '/r:System.Xaml.dll','/r:System.Windows.Forms.dll','/r:System.Drawing.dll',
        '/resource:Window.xaml,Window.xaml','/win32manifest:app.manifest',
        '/resource:build\launchpad_zh_cn.qm,launchpad_zh_cn.qm','/resource:build\player_zh_cn.qm,player_zh_cn.qm')
    foreach($dll in 'WindowsBase','PresentationFramework','PresentationCore'){
        $options += "/r:$framework\WPF\$dll.dll"
    }
    if(Test-Path -LiteralPath 'App.ico'){ $options+='/win32icon:App.ico' }
    & $csc @options /target:winexe /out:build\GenymotionZH.exe App.cs Installer.cs
    if ($LASTEXITCODE) { throw 'C# compilation failed' }
    if($Tests) {
        & python test_catalog.py $Root
        if($LASTEXITCODE) {throw 'Catalog smoke test failed'}
        & python verify_qt.py $Root
        if($LASTEXITCODE) {throw 'Qt lookup test failed'}
        & $csc @options /target:exe /main:GmZh.TestUi /out:build\TestUi.exe App.cs Installer.cs TestUi.cs
        if ($LASTEXITCODE) { throw 'UI test compilation failed' }
        & .\build\TestUi.exe
        if ($LASTEXITCODE) { throw 'UI checks failed' }
        & .\test-installer.ps1 -Root $Root
        $refs = $options | Where-Object { $_ -like '/r:*' }
        & $csc /nologo /codepage:65001 /platform:x64 @refs /win32manifest:app.manifest /target:exe /out:build\TestPackage.exe TestPackage.cs
        if ($LASTEXITCODE) { throw 'Package test compilation failed' }
        & .\build\TestPackage.exe $Root
        if ($LASTEXITCODE) { throw 'Package checks failed' }
    }
    Get-FileHash -LiteralPath 'build\GenymotionZH.exe' -Algorithm SHA256
} finally { Pop-Location }
