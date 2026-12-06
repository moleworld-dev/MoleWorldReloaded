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
$setup = Join-Path $dist 'MoleWorld-windows-setup.exe'
$script = Join-Path $PSScriptRoot '../installer/moleworld.nsi'
$machines = @{ 'win-x86' = 0x014c; 'win-x64' = 0x8664; 'win-arm64' = 0xaa64 }
$contentHash = (Get-FileHash -LiteralPath (Join-Path $player 'win-x64/Game.content')).Hash
foreach ($rid in $machines.Keys) {
    $directory = Join-Path $player $rid
    if ((Get-FileHash -LiteralPath (Join-Path $directory 'Game.content')).Hash -ne $contentHash) {
        throw "The resources for $rid differ from the shared Game.content."
    }
    $reader = [IO.BinaryReader]::new([IO.File]::OpenRead((Join-Path $directory 'MoleWorld.exe')))
    try {
        $reader.BaseStream.Position = 0x3c
        $reader.BaseStream.Position = $reader.ReadUInt32()
        if ($reader.ReadUInt32() -ne 0x4550 -or $reader.ReadUInt16() -ne $machines[$rid]) {
            throw "Unexpected PE machine for $rid."
        }
    } finally {
        $reader.Dispose()
    }
}
& $Compiler /INPUTCHARSET UTF8 "/DPRODUCT_VERSION=$Version" "/DPLAYER_DIR=$player" "/DOUTPUT_FILE=$setup" $script
if ($LASTEXITCODE -ne 0 -or !(Test-Path -LiteralPath $setup -PathType Leaf)) { throw 'NSIS did not create the installer.' }

if ($VerifyInstall) {
    $installedRid = switch ([Runtime.InteropServices.RuntimeInformation]::OSArchitecture) {
        X86 { 'win-x86' }
        X64 { 'win-x64' }
        Arm64 { 'win-arm64' }
        default { throw 'Cannot verify installation on this architecture.' }
    }
    $expected = Join-Path $player $installedRid
    $install = Join-Path ([IO.Path]::GetTempPath()) ('moleworld-install-check-' + [guid]::NewGuid().ToString('N'))
    $process = Start-Process -FilePath $setup -ArgumentList @('/S',"/D=$install") -WindowStyle Hidden -Wait -PassThru
    if ($process.ExitCode) { throw "Installation failed with exit code $($process.ExitCode)." }
    foreach ($name in 'MoleWorld.exe','Game.content') {
        if ((Get-FileHash -LiteralPath (Join-Path $expected $name)).Hash -ne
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
