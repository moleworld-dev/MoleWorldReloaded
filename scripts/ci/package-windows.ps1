#requires -Version 7.2
param(
    [Parameter(Mandatory)][string]$PlayerDirectory,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [Parameter(Mandatory)][string]$Version,
    [string]$Compiler,
    [switch]$VerifyInstall
)

$ErrorActionPreference = 'Stop'
$player = (Resolve-Path -LiteralPath $PlayerDirectory).Path
$dist = (New-Item -ItemType Directory -Path $OutputDirectory -Force).FullName
if (!$Compiler) { $Compiler = Join-Path ${env:ProgramFiles(x86)} 'NSIS/makensis.exe' }
$setup = Join-Path $dist 'MoleWorld-windows-x64-setup.exe'
$script = Join-Path $PSScriptRoot '../installer/moleworld.nsi'
& $Compiler /INPUTCHARSET UTF8 "/DPRODUCT_VERSION=$Version" "/DPLAYER_DIR=$player" "/DOUTPUT_FILE=$setup" $script
if ($LASTEXITCODE -ne 0 -or !(Test-Path -LiteralPath $setup -PathType Leaf)) { throw 'NSIS did not create the installer.' }

if ($VerifyInstall) {
    $install = Join-Path ([IO.Path]::GetTempPath()) ('moleworld-install-check-' + [guid]::NewGuid().ToString('N'))
    $process = Start-Process -FilePath $setup -ArgumentList @('/S',"/D=$install") -WindowStyle Hidden -Wait -PassThru
    if ($process.ExitCode) { throw "Installation failed with exit code $($process.ExitCode)." }
    foreach ($name in 'MoleWorld.exe','Game.content') {
        if ((Get-FileHash -LiteralPath (Join-Path $player $name)).Hash -ne
            (Get-FileHash -LiteralPath (Join-Path $install $name)).Hash) {
            throw "Installed $name does not match the player build."
        }
    }
    $process = Start-Process -FilePath (Join-Path $install 'Uninstall.exe') -ArgumentList @('/S',"_?=$install") -WindowStyle Hidden -Wait -PassThru
    if ($process.ExitCode -or (Test-Path -LiteralPath (Join-Path $install 'MoleWorld.exe'))) {
        throw 'Uninstall verification failed.'
    }
}
Write-Output $setup
