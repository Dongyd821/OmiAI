param([string]$Version='1.2.1',[string]$Iscc='C:\Program Files (x86)\Inno Setup 6\ISCC.exe')
$ErrorActionPreference='Stop'
if($Version -notmatch '^\d+\.\d+\.\d+$'){throw 'Invalid version'}
$root=Split-Path $PSScriptRoot -Parent
$stage=Join-Path $PSScriptRoot 'stage'
if(Test-Path $stage){throw 'Use a fresh staging directory'}
New-Item -ItemType Directory -Force "$stage\Docs" | Out-Null
& "$root\build.ps1" -OutputPath "$stage\DesktopPet.exe"
Copy-Item "$root\docs\User-Guide.md" "$stage\Docs\User-Guide-English.md"
Copy-Item "$PSScriptRoot\Setup-Info-Standard.txt" "$stage\Docs\Standard-Edition.txt"
& $Iscc "/DAppVersion=$Version" /DStandardEdition "$PSScriptRoot\Omi-English.iss"
if($LASTEXITCODE -ne 0){throw 'Installer compilation failed'}
$setup=Join-Path $root "dist\OmiAI-Setup-$Version-English-win-x64.exe"
$hash=(Get-FileHash $setup -Algorithm SHA256).Hash.ToLowerInvariant()
[IO.File]::WriteAllText((Join-Path $root 'dist\SHA256SUMS.txt'),"$hash  $([IO.Path]::GetFileName($setup))`n")
