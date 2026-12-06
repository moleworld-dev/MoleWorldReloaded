#requires -Version 7.2
param([Parameter(Mandatory)][string]$OutputDirectory)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$build = Join-Path $root 'artifacts/ci-android'
$project = Join-Path $root 'platforms/MoleWorld.Android/MoleWorld.Android.csproj'
$sdk = $env:ANDROID_HOME
$tools = Join-Path $sdk 'build-tools/37.0.0'
$suffix = if ($IsWindows) { '.exe' } else { '' }

dotnet build $project -c Release -r android-arm64 --artifacts-path $build -t:Package @(
    '-p:AndroidKeyStore=false'
    "-p:AndroidSdkDirectory=$sdk"
    "-p:AndroidNdkDirectory=$(Join-Path $sdk 'ndk/27.3.13750724')"
    "-p:JavaSdkDirectory=$env:JAVA_HOME"
    '-p:AndroidSdkBuildToolsVersion=37.0.0'
    "-p:ApplicationDisplayVersion=$env:RELEASE_VERSION"
    "-p:ApplicationVersion=$env:RELEASE_VERSION_CODE"
)
if ($LASTEXITCODE) { throw 'Android NativeAOT packaging failed.' }

$raw = Join-Path $build 'bin/MoleWorld.Android/release_android-arm64/org.moleworld.manor.apk'
$dist = (New-Item -ItemType Directory -Path $OutputDirectory -Force).FullName
$output = Join-Path $dist 'MoleWorld-android-arm64-unsigned.apk'
$zipalign = Join-Path $tools "zipalign$suffix"
& $zipalign -f -P 16 4 $raw $output
if ($LASTEXITCODE) { throw 'APK alignment failed.' }
& $zipalign -c -P 16 4 $output
if ($LASTEXITCODE) { throw 'APK alignment verification failed.' }
$archive = [IO.Compression.ZipFile]::OpenRead($output)
try {
    $libraries = @($archive.Entries | Where-Object FullName -like 'lib/*/*.so')
    if ($libraries.Count -ne 1 -or $libraries[0].FullName -notlike 'lib/arm64-v8a/*' -or
        !$archive.GetEntry('assets/mole.catalog') -or !$archive.GetEntry('assets/engine.catalog')) {
        throw 'The APK is missing its ARM64 NativeAOT player or resource catalogs.'
    }
} finally {
    $archive.Dispose()
}
