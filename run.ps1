$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'platforms/MoleWorld.Windows/MoleWorld.Windows.csproj'
dotnet run --project $project -- @args
exit $LASTEXITCODE
