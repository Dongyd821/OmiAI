param(
    [Parameter(Mandatory=$true)][string]$PythonBase,
    [Parameter(Mandatory=$true)][string]$SitePackages,
    [Parameter(Mandatory=$true)][string]$Iscc
)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$stage=Join-Path $PSScriptRoot 'stage'
$voice=Join-Path $root 'local-voice'
foreach($item in @($Iscc,(Join-Path $PythonBase 'python.exe'),$SitePackages,(Join-Path $voice 'reference.mp3'),(Join-Path $voice 'models'),(Join-Path $voice 'interaction-cache'))){if(!(Test-Path -LiteralPath $item)){throw ('Required build input missing: '+$item)}}
if(Test-Path -LiteralPath $stage){throw 'Use a fresh packaging/stage directory to prevent accidental inclusion of private files.'}
New-Item -ItemType Directory -Force "$stage\local-voice\runtime\Lib\site-packages","$stage\Docs" | Out-Null
& (Join-Path $root 'build.ps1') -OutputPath (Join-Path $stage 'DesktopPet.exe')
if($LASTEXITCODE -ne 0){throw 'Application compilation failed'}
function CopyTree([string]$From,[string]$To) {
    & robocopy $From $To /E /XD __pycache__ .git /XF *.pyc /NFL /NDL /NJH /NJS /NP
    if($LASTEXITCODE -ge 8){throw ('Copy failed: '+$From)}
}
$runtime="$stage\local-voice\runtime"
CopyTree $PythonBase $runtime
CopyTree $SitePackages "$runtime\Lib\site-packages"
CopyTree "$voice\models" "$stage\local-voice\models"
CopyTree "$voice\interaction-cache" "$stage\local-voice\interaction-cache"
Copy-Item -LiteralPath "$voice\worker.py","$voice\reference.mp3" -Destination "$stage\local-voice"
Copy-Item -LiteralPath "$root\docs\User-Guide.md" -Destination "$stage\Docs\User-Guide-English.md"
Copy-Item -LiteralPath "$root\assets\omi.ico" -Destination $stage
# A full Python distribution is relocatable with Lib and DLLs; a virtualenv alone is not.
& "$runtime\python.exe" -c 'from qwen_tts import Qwen3TTSModel; import sys; print(sys.executable)'
if($LASTEXITCODE -ne 0){throw 'Standalone Python/model import check failed'}
& $Iscc (Join-Path $PSScriptRoot 'Omi-English.iss')
if($LASTEXITCODE -ne 0){throw 'Installer compilation failed'}
