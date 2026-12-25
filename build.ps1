param([switch]$Test)
$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
$fx=Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
$csc=Join-Path $fx 'csc.exe'
New-Item -ItemType Directory -Force -Path build | Out-Null
$opts=@('/nologo','/codepage:65001','/optimize+','/r:System.Drawing.dll')
& $csc @opts /out:build\MakeIcon.exe src\MakeIcon.cs
if ($LASTEXITCODE) {throw 'Icon build failed'}
& .\build\MakeIcon.exe build\fish.ico
if ($LASTEXITCODE) {throw 'Icon rendering failed'}
$opts+=@('/r:System.Windows.Forms.dll','/r:System.Xaml.dll',"/r:$fx\WPF\WindowsBase.dll","/r:$fx\WPF\PresentationCore.dll","/r:$fx\WPF\PresentationFramework.dll",'/win32manifest:src\app.manifest','/win32icon:build\fish.ico','/resource:src\Main.xaml,Main.xaml','src\Native.cs','src\Engine.cs','src\AppRow.cs','src\Program.cs')
$outputName=([string][char]0x9690)+[char]0x8eab+[char]0x9c7c+'.exe'
& $csc /target:winexe "/out:$outputName" @opts
if ($LASTEXITCODE) {throw 'Compile failed'}
if ($Test) {
    & $csc /nologo /target:winexe /out:build\Sample.exe /r:System.Drawing.dll /r:System.Windows.Forms.dll /win32manifest:src\app.manifest tests\Sample.cs
    if ($LASTEXITCODE) {throw 'Sample build failed'}
    & $csc /target:exe /main:Fish.Tests /out:build\Tests.exe @opts tests\Tests.cs
    if ($LASTEXITCODE) {throw 'Test build failed'}
    & .\build\Tests.exe
    if ($LASTEXITCODE) {throw 'Tests failed'}
}


