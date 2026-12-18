param([string]$OutputPath = "DesktopPet.exe")
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$refs = @('System.dll','System.Core.dll','System.Net.Http.dll','System.Web.Extensions.dll','System.Security.dll','System.Drawing.dll','System.Windows.Forms.dll','WPF\WindowsBase.dll','WPF\PresentationCore.dll','WPF\PresentationFramework.dll','System.Xaml.dll','WPF\System.Speech.dll')
$argsList = @('/nologo','/target:winexe','/codepage:65001',('/out:' + $OutputPath),'/win32icon:assets\omi.ico','/resource:assets\omi.ico,Omi.ico','/resource:Pet.xaml,Pet.xaml','/resource:assets\portrait.png,Portrait.png','/resource:assets\portrait-shadow.png,Shadow.png','/resource:assets\golden-radiance.png,GoldenLight.png')
foreach ($ref in $refs) { $argsList += ('/reference:' + (Join-Path $framework $ref)) }
$argsList += 'DesktopPet.cs'
$argsList += 'ClientSync.cs'
$argsList += 'DesktopProgress.cs'
$argsList += 'ResponseStream.cs'
$argsList += 'Voice.cs'
$argsList += 'LocalVoice.cs'
$argsList += 'Appearance.cs'
$argsList += 'EnglishUiTest.cs'
& (Join-Path $framework 'csc.exe') @argsList
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
Write-Host 'Built DesktopPet.exe'
