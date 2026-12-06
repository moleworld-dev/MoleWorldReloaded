#requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory, Position = 0)]
    [ValidateSet('Windows', 'Linux', 'Android', 'iOS', 'macOS', 'OpenHarmony', 'Web', 'Switch')]
    [string]$Platform,
    [string]$RuntimeIdentifier,
    [string[]]$Property = @(),
    [string]$OpenHarmonyRuntime = $env:OpenHarmonyDotNetRuntimePath,
    [string]$OpenHarmonyCross = $env:OpenHarmonyPublishAotCrossPath,
    [switch]$StageOnly,
    [string]$Hvigor = $env:HVIGOR_JS,
    [ValidateSet('debug', 'release')]
    [string]$HarmonyBuildMode = 'release'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$defaults = @{ Windows='win-x64'; Linux='linux-x64'; Android='android-arm64'; iOS='ios-arm64'; macOS='osx-arm64'; OpenHarmony='linux-musl-arm64' }
if (!$RuntimeIdentifier) { $RuntimeIdentifier = $defaults[$Platform] }
if ($RuntimeIdentifier -and $RuntimeIdentifier -notmatch '^[a-zA-Z0-9]+([.-][a-zA-Z0-9]+)*$') { throw "Invalid runtime identifier: $RuntimeIdentifier" }
if ($Platform -eq 'macOS' -and $RuntimeIdentifier -notin 'osx-arm64','osx-x64') { throw "Unsupported macOS runtime: $RuntimeIdentifier" }
$hostName = if ($Platform -eq 'Linux') { 'SDL' } else { $Platform }
$projectDir = Join-Path $root "platforms/MoleWorld.$hostName"
$project = Join-Path $projectDir "MoleWorld.$hostName.csproj"
$target = if ($RuntimeIdentifier) { "$Platform/$RuntimeIdentifier" } else { $Platform }
$output = Join-Path $root "outputs/player/$target"
$options = @('-c', 'Release')
if ($RuntimeIdentifier) { $options += @('-r', $RuntimeIdentifier) }
$options += @($Property | ForEach-Object { "-p:$_" })

if ($Platform -in @('Windows', 'Linux')) { $options += '--self-contained' }
if ($Platform -eq 'iOS') { $options += '-p:BuildIpa=true' }
if ($Platform -eq 'OpenHarmony') {
    if (!$OpenHarmonyRuntime -or !$OpenHarmonyCross -or (!$StageOnly -and !$Hvigor)) {
        throw 'Supply -OpenHarmonyRuntime and -OpenHarmonyCross, plus -Hvigor to assemble the HAP, or -StageOnly to stage it.'
    }
    if ($RuntimeIdentifier -notin @('linux-musl-arm64','linux-musl-x64')) { throw "Unsupported OpenHarmony RID: $RuntimeIdentifier" }
    $harmonyBuild = Join-Path $root ("artifacts/openharmony/" + $RuntimeIdentifier + "-" + [Guid]::NewGuid().ToString('N'))
    $managedOutput = Join-Path $harmonyBuild 'publish'
    $options += @('-p:WindOpenHarmonyPublish=true', "-p:OpenHarmonyDotNetRuntimePath=$OpenHarmonyRuntime", "-p:OpenHarmonyPublishAotCrossPath=$OpenHarmonyCross")
} elseif ($Platform -eq 'Windows') {
    # Publishing over an old self-contained directory would leave its CLR and managed DLLs in the player.
    $windowsBuild = Join-Path $root ("artifacts/windows/" + [Guid]::NewGuid().ToString('N'))
    $managedOutput = Join-Path $windowsBuild 'publish'
} elseif ($Platform -eq 'macOS') {
    $macBuild = Join-Path $root ("artifacts/macos/" + [Guid]::NewGuid().ToString('N'))
    $bundle = Join-Path $macBuild 'MoleWorld.app'
    $managedOutput = Join-Path $macBuild 'publish'
    $options += "-p:AppBundleDir=$bundle"
} else {
    $managedOutput = $output
}

if ($Platform -eq 'Web') {
    if ($RuntimeIdentifier) { throw 'The Web build uses browser-wasm and does not require -RuntimeIdentifier.' }
    $webBuild = Join-Path $root ("artifacts/web/" + [Guid]::NewGuid().ToString('N'))
    $newSite = Join-Path $webBuild 'site'
    $options += "-p:WindEngineWebSiteDirectory=$newSite"
    $webProperties = @($options | Where-Object { $_ -like '-p:*' }) + '-p:Configuration=Release'
    dotnet restore $project @webProperties
    if ($LASTEXITCODE) { throw 'Could not restore the Web project.' }
    $options += '--no-restore'
    $bin = dotnet msbuild $project @webProperties -getProperty:EmscriptenUpstreamBinPath
    if ($LASTEXITCODE) { throw 'The .NET 10 WebAssembly workload is required for this target.' }
    if ($bin -and (Test-Path -LiteralPath $bin -PathType Container)) {
        $toolchainConfig = (Resolve-Path (Join-Path $bin '../emscripten/.emscripten')).Path
        $savedPath = $env:PATH
        $savedConfig = $env:EM_CONFIG
        $env:PATH = $bin + [IO.Path]::PathSeparator + $env:PATH
        $env:EM_CONFIG = $toolchainConfig
    }
} else {
    $options += @('-o', $managedOutput)
}

try {
    dotnet publish $project @options
    if ($LASTEXITCODE) { throw "dotnet publish failed for $Platform." }
} finally {
    if ($savedPath) {
        $env:PATH = $savedPath
        $env:EM_CONFIG = $savedConfig
    }
}
if ($Platform -eq 'Windows') {
    foreach ($name in 'MoleWorld.exe','Game.content') {
        if (!(Test-Path -LiteralPath (Join-Path $managedOutput $name) -PathType Leaf)) { throw "Missing Windows player file: $name" }
    }
    foreach ($name in 'coreclr.dll','clrjit.dll','hostfxr.dll','MoleWorld.dll','MoleWorld.Client.dll') {
        if (Test-Path -LiteralPath (Join-Path $managedOutput $name)) { throw "Unexpected managed runtime in Windows NativeAOT output: $name" }
    }
    $playerRoot = [IO.Path]::GetFullPath((Join-Path $root 'outputs/player/Windows'))
    $destination = [IO.Path]::GetFullPath($output)
    if ((Split-Path $destination -Parent) -ne $playerRoot) { throw "Unexpected Windows player path: $destination" }
    New-Item -ItemType Directory -Path $playerRoot -Force | Out-Null
    $previous = Join-Path $windowsBuild 'previous-player'
    if (Test-Path -LiteralPath $destination) {
        $old = Get-Item -LiteralPath $destination -Force
        if (!$old.PSIsContainer -or ($old.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "Unexpected Windows player directory: $destination" }
        Move-Item -LiteralPath $destination -Destination $previous
    }
    try { Move-Item -LiteralPath $managedOutput -Destination $destination }
    catch {
        if ((Test-Path -LiteralPath $previous) -and !(Test-Path -LiteralPath $destination)) { Move-Item -LiteralPath $previous -Destination $destination }
        throw
    }
}
if ($Platform -eq 'Web') {
    foreach ($relative in 'index.html','app.mjs','runtime/index.mjs','runtime/wasm/moleworld.wasm','wind/wind-start.mjs','wind/wind-assets/mole.catalog','icon-32.png','apple-touch-icon.png') {
        if (!(Test-Path -LiteralPath (Join-Path $newSite $relative) -PathType Leaf)) { throw "Web output is missing $relative" }
    }
    node (Join-Path $PSScriptRoot 'prepare-web-offline.mjs') $newSite
    if ($LASTEXITCODE) { throw 'Could not prepare the offline Web game.' }
    $destination = [IO.Path]::GetFullPath((Join-Path $root 'outputs/player/Web'))
    New-Item -ItemType Directory -Path (Split-Path $destination -Parent) -Force | Out-Null
    if (Test-Path -LiteralPath $destination) {
        $existing = Get-Item -LiteralPath $destination -Force
        if ($existing.FullName -ne $destination -or ($existing.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Unexpected Web output path: $destination"
        }
        Move-Item -LiteralPath $destination -Destination (Join-Path $webBuild 'previous-site')
    }
    try { Move-Item -LiteralPath $newSite -Destination $destination }
    catch {
        $previous = Join-Path $webBuild 'previous-site'
        if ((Test-Path -LiteralPath $previous) -and !(Test-Path -LiteralPath $destination)) {
            Move-Item -LiteralPath $previous -Destination $destination
        }
        throw
    }
}
if ($Platform -eq 'Switch') {
    # The Windows libnx tool passes non-ASCII argv in the local code page. NACP uses UTF-8.
    & (Join-Path $PSScriptRoot 'set-switch-title.ps1') -Nro (Join-Path $output 'MoleWorld.Switch.nro') -Title '摩尔庄园'
}
if ($Platform -eq 'macOS') {
    $archive = Join-Path $root "outputs/player/macOS/MoleWorld-$RuntimeIdentifier.zip"
    $packager = Join-Path $PSScriptRoot 'package-macos.py'
    $arch = $RuntimeIdentifier.Substring(4)
    python3 $packager $bundle $archive --arch $arch
    if ($LASTEXITCODE) { throw "macOS app bundle packaging failed for $RuntimeIdentifier." }
    Write-Output $archive
    return
}
if ($Platform -eq 'OpenHarmony') {
    $stage = Join-Path $harmonyBuild 'Harmony'
    Copy-Item -LiteralPath (Join-Path $projectDir 'Harmony') -Destination $stage -Recurse
    $abi = if ($RuntimeIdentifier -eq 'linux-musl-arm64') { 'arm64-v8a' } else { 'x86_64' }
    $stageArgs = @('--project', $stage, '--publish', $managedOutput, '--abi', $abi)
    $runtimeLibraries = Get-ChildItem -LiteralPath $managedOutput -File -Filter '*.so.*' | Where-Object Name -match '\.so\.\d'
    foreach ($library in $runtimeLibraries) { $stageArgs += @('--library', $library.FullName) }
    node (Join-Path $managedOutput 'wind/native/stage-hap.mjs') @stageArgs
    if ($LASTEXITCODE) { throw 'Staging the Harmony application failed.' }
    $apiPatch = Join-Path $projectDir 'windengine-dev59-api18.patch'
    git -C $stage apply --no-index --ignore-space-change $apiPatch
    if ($LASTEXITCODE) { throw 'The staged WindEngine ArkTS sources do not match the API 18 host patch.' }
    if ($StageOnly) {
        New-Item -ItemType Directory -Path $output -Force | Out-Null
        $archive = Join-Path $harmonyBuild 'MoleWorld-DevEco-project.zip'
        [IO.Compression.ZipFile]::CreateFromDirectory($stage, $archive)
        Move-Item -LiteralPath $archive -Destination (Join-Path $output 'MoleWorld-DevEco-project.zip') -Force
        Write-Output $stage
        return
    }
    $hvigorEntry = (Resolve-Path -LiteralPath $Hvigor).Path
    Push-Location -LiteralPath $stage
    try {
        node $hvigorEntry --mode module -p product=default -p module=entry@default -p "buildMode=$HarmonyBuildMode" assembleHap --no-daemon
        if ($LASTEXITCODE) { throw 'Hvigor could not assemble the Harmony application.' }
    } finally {
        Pop-Location
    }
    $packages = @(Get-ChildItem -LiteralPath (Join-Path $stage 'entry/build') -Recurse -Filter '*.hap' -File)
    if (!$packages) { throw 'Hvigor did not produce a HAP.' }
    New-Item -ItemType Directory -Path $output -Force | Out-Null
    $packages | Copy-Item -Destination $output
}
Write-Output $output
