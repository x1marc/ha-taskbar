# Baut HATaskleiste.exe mit dem in Windows enthaltenen C#-Compiler. Nichts zu installieren.
$ErrorActionPreference = 'Stop'
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$refs = 'System.dll','System.Core.dll','System.Net.Http.dll','System.Security.dll','System.Web.Extensions.dll','System.Xaml.dll',
        'WPF\PresentationCore.dll','WPF\PresentationFramework.dll','WPF\WindowsBase.dll','WPF\UIAutomationClient.dll','WPF\UIAutomationTypes.dll' |
        ForEach-Object { "/r:$fw\$_" }
# Video-Player von Windows (LiveVideo.cs)
$refs += 'Windows.Foundation','Windows.Graphics','Windows.Media','Windows.Storage','Windows.Web' | ForEach-Object { "/r:$env:WINDIR\System32\WinMetadata\$_.winmd" }
$refs += 'System.Runtime.dll','System.Runtime.InteropServices.WindowsRuntime.dll','System.Runtime.WindowsRuntime.dll' | ForEach-Object { "/r:$fw\$_" }
& "$fw\csc.exe" /nologo /codepage:65001 /target:winexe /platform:x64 /optimize+ /main:HaTaskbar.App `
    "/out:$PSScriptRoot\HATaskleiste.exe" "/win32manifest:$PSScriptRoot\src\app.manifest" "/win32icon:$PSScriptRoot\src\app.ico" `
    "/resource:$PSScriptRoot\src\theme.xaml,theme.xaml" $refs "$PSScriptRoot\src\*.cs"
if ($LASTEXITCODE) { throw 'Kompilieren fehlgeschlagen' }
'OK: HATaskleiste.exe'
