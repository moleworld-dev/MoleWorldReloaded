#requires -Version 7.2
param(
    [Parameter(Mandatory)][string]$InputApk,
    [Parameter(Mandatory)][string]$OutputDirectory
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
if (!$env:ANDROID_SIGNING_KEYSTORE_BASE64 -or !$env:ANDROID_SIGNING_PASSWORD -or
    $env:ANDROID_SIGNING_CERT_SHA256 -notmatch '^[a-fA-F0-9]{64}$') {
    throw 'Android release signing is not configured.'
}

$dist = (New-Item -ItemType Directory -Path $OutputDirectory -Force).FullName
$output = Join-Path $dist 'MoleWorld-android-arm64.apk'
$tools = Join-Path $env:ANDROID_HOME 'build-tools/37.0.0'
$suffix = if ($IsWindows) { '.exe' } else { '' }
$zipalign = Join-Path $tools "zipalign$suffix"
$signer = Join-Path $tools 'lib/apksigner.jar'
$java = Join-Path $env:JAVA_HOME "bin/java$suffix"
$key = Join-Path ([IO.Path]::GetTempPath()) ('moleworld-signing-' + [guid]::NewGuid().ToString('N') + '.p12')

try {
    [IO.File]::WriteAllBytes($key, [Convert]::FromBase64String($env:ANDROID_SIGNING_KEYSTORE_BASE64))
    & $java -jar $signer sign --ks $key --ks-type PKCS12 --ks-key-alias moleworld --ks-pass env:ANDROID_SIGNING_PASSWORD --v2-signing-enabled true --v3-signing-enabled true --v4-signing-enabled false --out $output $InputApk
    if ($LASTEXITCODE) { throw 'APK signing failed.' }

    $verification = & $java -jar $signer verify --Werr --verbose --print-certs $output
    if ($LASTEXITCODE) { throw 'APK signature verification failed.' }
    $fingerprints = @($verification | ForEach-Object {
        if ($_ -match 'certificate SHA-256 digest:\s*([0-9a-fA-F]{64})\s*$') { $Matches[1] }
    } | Sort-Object -Unique)
    if ($fingerprints.Count -ne 1 -or $fingerprints[0] -ine $env:ANDROID_SIGNING_CERT_SHA256) {
        throw 'The APK was signed by an unexpected certificate.'
    }
    & $zipalign -c -P 16 4 $output
    if ($LASTEXITCODE) { throw 'APK alignment verification failed after signing.' }
    Write-Output $output
} finally {
    if (Test-Path -LiteralPath $key -PathType Leaf) { Remove-Item -LiteralPath $key -Force }
}
