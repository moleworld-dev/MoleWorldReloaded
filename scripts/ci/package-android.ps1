#requires -Version 7.2
param(
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$NdkDirectory = (Join-Path $env:ANDROID_HOME 'ndk/27.3.13750724')
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$projectDirectory = Join-Path $root 'platforms/MoleWorld.Android'
$project = Join-Path $projectDirectory 'MoleWorld.Android.csproj'
$sdk = $env:ANDROID_HOME
$tools = Join-Path $sdk 'build-tools/37.0.0'
$suffix = if ($IsWindows) { '.exe' } else { '' }

# The Android SDK locates NativeAOT graphs under obj/Release/<framework>/<RID>.
dotnet build $project -c Release -t:Package @(
    '-p:AndroidKeyStore=false'
    "-p:AndroidSdkDirectory=$sdk"
    "-p:AndroidNdkDirectory=$NdkDirectory"
    "-p:JavaSdkDirectory=$env:JAVA_HOME"
    '-p:AndroidSdkBuildToolsVersion=37.0.0'
    "-p:ApplicationDisplayVersion=$env:RELEASE_VERSION"
    "-p:ApplicationVersion=$env:RELEASE_VERSION_CODE"
)
if ($LASTEXITCODE) { throw 'Android NativeAOT packaging failed.' }

$raw = Join-Path $projectDirectory 'bin/Release/net11.0-android/org.moleworld.manor.apk'
$dist = (New-Item -ItemType Directory -Path $OutputDirectory -Force).FullName
$output = Join-Path $dist 'MoleWorld-android-unsigned.apk'
$zipalign = Join-Path $tools "zipalign$suffix"
& $zipalign -f -P 16 4 $raw $output
if ($LASTEXITCODE) { throw 'APK alignment failed.' }
& $zipalign -c -P 16 4 $output
if ($LASTEXITCODE) { throw 'APK alignment verification failed.' }
$archive = [IO.Compression.ZipFile]::OpenRead($output)
try {
    $libraries = @($archive.Entries | Where-Object FullName -like 'lib/*/*.so')
    $machines = @{ 'armeabi-v7a' = 40; 'arm64-v8a' = 183; 'x86_64' = 62 }
    if ($libraries.Count -ne $machines.Count -or !$archive.GetEntry('assets/mole.catalog') -or
        !$archive.GetEntry('assets/engine.catalog')) {
        throw 'The universal APK is missing its NativeAOT players or resource catalogs.'
    }
    foreach ($abi in $machines.Keys) {
        $player = @($libraries | Where-Object FullName -like "lib/$abi/*")
        if ($player.Count -ne 1) { throw "Expected one NativeAOT player for $abi." }
        $stream = $player[0].Open()
        try {
            $header = [byte[]]::new(20)
            $stream.ReadExactly($header)
            if ([BitConverter]::ToUInt32($header, 0) -ne 0x464c457f -or
                [BitConverter]::ToUInt16($header, 18) -ne $machines[$abi]) {
                throw "Unexpected ELF machine for $($player[0].FullName)."
            }
        } finally {
            $stream.Dispose()
        }
    }
} finally {
    $archive.Dispose()
}
