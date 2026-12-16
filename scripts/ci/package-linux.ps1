#requires -Version 7.2
param(
    [Parameter(Mandatory)][string]$RuntimeIdentifier,
    [Parameter(Mandatory)][string]$OutputDirectory
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../..')).Path
$project = Join-Path $root 'platforms/MoleWorld.Linux/MoleWorld.Linux.csproj'
$player = Join-Path $root "outputs/ci-linux/$RuntimeIdentifier"
$dist = (New-Item -ItemType Directory -Path $OutputDirectory -Force).FullName

& "$env:WINDENGINE_SOURCE/build/prepare-linux-publish-sdk.ps1" -Feed $env:WINDENGINE_FEED -RuntimeIdentifier $RuntimeIdentifier
& "$env:WINDENGINE_SOURCE/build/publish-nativeaot.ps1" -Project $project -Target $RuntimeIdentifier -PackageFeed $env:WINDENGINE_FEED -OutputDirectory $player
if (!(Test-Path -LiteralPath (Join-Path $player 'Game.content') -PathType Leaf)) { throw 'Missing Linux player resources.' }

@'
import struct
import sys
import tarfile
from pathlib import Path

player, archive = map(Path, sys.argv[1:3])
rid = sys.argv[3]
machines = {"x64": 62, "arm64": 183, "riscv64": 243, "loongarch64": 258}
with (player / "MoleWorld").open("rb") as binary:
    header = binary.read(64)
if header[:6] != b"\x7fELF\x02\x01" or struct.unpack_from("<H", header, 18)[0] != machines[rid.rsplit("-", 1)[1]]:
    raise SystemExit(f"Wrong ELF architecture for {rid}")

def release_entry(entry):
    if entry.name.endswith((".dbg", ".pdb")):
        return None
    entry.mode = 0o755 if entry.isdir() or entry.name == "MoleWorld/MoleWorld" else 0o644
    return entry

with tarfile.open(archive, "w:gz") as output:
    output.add(player, arcname="MoleWorld", filter=release_entry)
'@ | python - $player (Join-Path $dist "MoleWorld-$RuntimeIdentifier.tar.gz") $RuntimeIdentifier
if ($LASTEXITCODE) { throw 'Could not package the Linux player.' }
