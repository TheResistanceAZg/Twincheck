param([switch]$Test, [switch]$UiTest)
$ErrorActionPreference="Stop"
$net=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
if (!(Test-Path -LiteralPath "$net\csc.exe")) {$net=Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319'}
$compiler="$net\csc.exe"
Push-Location -LiteralPath $PSScriptRoot
try {
  $options=@('/nologo','/optimize+','/platform:anycpu',"/r:$net\System.Xaml.dll","/r:$net\WPF\WindowsBase.dll","/r:$net\WPF\PresentationCore.dll","/r:$net\WPF\PresentationFramework.dll",'/resource:Window.xaml,Window.xaml','/win32manifest:app.manifest')
  if (Test-Path -LiteralPath 'Twincheck.ico') {$options+='/win32icon:Twincheck.ico'}
  & $compiler @options /target:winexe /out:Twincheck.exe Scanner.cs Desktop.cs App.cs
  if ($LASTEXITCODE -ne 0) {throw 'Application build failed'}
  if ($Test) {
    & $compiler @options /target:exe /out:Tests.exe /main:Tests Scanner.cs Desktop.cs App.cs Tests.cs
    if ($LASTEXITCODE -ne 0) {throw 'Tests build failed'}
    & .\Tests.exe
    if ($LASTEXITCODE -ne 0) {throw 'Tests failed'}
  }
  if ($UiTest) {
    & $compiler @options /target:exe /out:VisualTest.exe /main:UiTest Scanner.cs Desktop.cs App.cs VisualTest.cs
    if ($LASTEXITCODE -ne 0) {throw 'UI test build failed'}
    & .\VisualTest.exe
    if ($LASTEXITCODE -ne 0) {throw 'UI tests failed'}
  }
} finally { Pop-Location }

