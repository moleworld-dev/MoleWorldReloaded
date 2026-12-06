#requires -Version 7.2
[CmdletBinding(DefaultParameterSetName='Build')]
param(
    [Parameter(ParameterSetName='Sessions', Mandatory)]
    [ValidateNotNullOrEmpty()][string[]]$Session,
    [Parameter(ParameterSetName='Full', Mandatory)][switch]$Full
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$clientTests = Join-Path $root 'tests/MoleWorld.Client.Tests'
if ($PSCmdlet.ParameterSetName -eq 'Build') {
    dotnet build (Join-Path $root 'platforms/MoleWorld.Windows')
    exit $LASTEXITCODE
}
if ($Session) {
    $runId = [guid]::NewGuid().ToString('N')
    $profile = Join-Path ([IO.Path]::GetTempPath()) "MoleWorld-session-$runId"
    $images = Join-Path $root "outputs/verification/sessions/$runId"
    New-Item -ItemType Directory -Path $profile,$images | Out-Null
    Write-Output "Screenshots: $images"
    foreach ($name in $Session) {
        dotnet run --project $clientTests -- --session $name $profile $images
        if ($LASTEXITCODE) { exit $LASTEXITCODE }
    }
    exit 0
}
if (!$Full) { exit 0 }
dotnet run --project (Join-Path $root 'tests/MoleWorld.Simulation.Tests') -- --full
if ($LASTEXITCODE) { exit $LASTEXITCODE }
dotnet run --project $clientTests -- --safe-area
if ($LASTEXITCODE) { exit $LASTEXITCODE }
dotnet run --no-build --project $clientTests -- --friend-praises-model
if ($LASTEXITCODE) { exit $LASTEXITCODE }
$islandMap = Join-Path $root 'assets/regions/golden-island/GoldenIslandMap.json'
foreach ($model in '--island-shop-yield', '--island-medal-model', '--island-edit-model', '--island-interactive-shop-model') {
    dotnet run --no-build --project $clientTests -- $model $islandMap
    if ($LASTEXITCODE) { exit $LASTEXITCODE }
}
dotnet run --no-build --project $clientTests -- --island-night-model $islandMap (Join-Path $root 'assets/scenery/night_positions.json')
if ($LASTEXITCODE) { exit $LASTEXITCODE }
dotnet run --no-build --project $clientTests -- --main-quest-continuous (Join-Path $root 'assets/manor/home.json') 386
if ($LASTEXITCODE) { exit $LASTEXITCODE }
dotnet run --no-build --project $clientTests -- --full --screenshots (Join-Path $root 'outputs/verification')
exit $LASTEXITCODE
