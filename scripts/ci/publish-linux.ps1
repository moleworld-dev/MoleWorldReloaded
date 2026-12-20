#requires -Version 7.2
param(
    [Parameter(Mandatory)][string]$Project,
    [Parameter(Mandatory)][string]$RuntimeIdentifier,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$ArtifactsPath
)
$ErrorActionPreference = 'Stop'
$config = (Resolve-Path "$PSScriptRoot/../../NuGet.Config").Path
$arguments = @('publish', $Project, '-c', 'Release', '-r', $RuntimeIdentifier, '--self-contained',
    '--disable-build-servers', '-o', $OutputDirectory, '-p:WindEnginePublishContentArchive=true')
if ($ArtifactsPath) { $arguments += @('--artifacts-path', $ArtifactsPath) }

# linux-x64 ships on NuGet.org. For the other RIDs only stage the missing
# cross-publish SDK and community runtime packs, never rebuild the game dependencies.
if ($RuntimeIdentifier -ne 'linux-x64') {
    dotnet restore $Project --configfile $config
    if ($LASTEXITCODE) { throw 'Could not resolve the Linux platform package.' }
    $assets = Join-Path (Split-Path $Project) 'obj/project.assets.json'
    $libraries = (Get-Content -LiteralPath $assets -Raw | ConvertFrom-Json -AsHashtable).libraries
    $platform = @($libraries.Keys -like 'WindEngine.Platforms.Linux/*')
    if ($platform.Count -ne 1) { throw 'Expected a single WindEngine.Platforms.Linux version.' }
    $version = $platform[0].Split('/')[1]
    $work = Join-Path ([IO.Path]::GetTempPath()) ('wind-linux-' + [guid]::NewGuid().ToString('N'))
    $tools = Join-Path $work 'tools'
    $feed = (New-Item -ItemType Directory -Path "$work/sdk").FullName
    git -c core.autocrlf=false clone --quiet --depth 1 --branch "v$version" https://github.com/YingFengTingYu/WindEngine.git $tools
    if ($LASTEXITCODE) { throw "Could not fetch the Linux publishing tools for $version." }

    # Keep the upstream digests when the original mirrors are unavailable.
    if ($RuntimeIdentifier -like 'linux-musl-*') {
        $licenses = Join-Path $tools 'tools/WindEngine.Publish/licenses.json'
        (Get-Content -LiteralPath $licenses -Raw).Replace('https://git.musl-libc.org/cgit/musl/plain/COPYRIGHT?h=v1.2.5',
            'https://raw.githubusercontent.com/ifduyue/musl/v1.2.5/COPYRIGHT') |
            Set-Content -LiteralPath $licenses -Encoding utf8NoBOM -NoNewline
    }
    if ($RuntimeIdentifier -eq 'linux-loongarch64') {
        $manifest = Join-Path $tools 'tools/WindEngine.Publish/syslibs.json'
        $package = 'pool/main/o/openssl/libssl3t64_3.6.5-1_loong64.deb'
        (Get-Content -LiteralPath $manifest -Raw).Replace("https://deb.debian.org/debian/$package",
            "https://snapshot.debian.org/archive/debian/20260930T023522Z/$package") |
            Set-Content -LiteralPath $manifest -Encoding utf8NoBOM -NoNewline
    }
    & "$tools/build/prepare-linux-publish-sdk.ps1" -Feed $feed -RuntimeIdentifier $RuntimeIdentifier -Version $version
    $config = Join-Path $work 'NuGet.Config'
    $runtimePatterns = if ($RuntimeIdentifier -match '(riscv64|loongarch64)$') {
        foreach ($id in 'Microsoft.NETCore.App.Host','Microsoft.NETCore.App.Runtime',
                'Microsoft.NETCore.App.Runtime.NativeAOT','Microsoft.AspNetCore.App.Runtime') {
            '<package pattern="{0}.{1}"/>' -f $id, $RuntimeIdentifier
        }
    }
    $escapedFeed = [Security.SecurityElement]::Escape($feed)
    @"
<configuration>
  <packageSources>
    <clear/>
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json"/>
    <add key="cross-sdk" value="$escapedFeed"/>
  </packageSources>
  <packageSourceMapping>
    <clear/>
    <packageSource key="nuget.org"><package pattern="*"/></packageSource>
    <packageSource key="cross-sdk">
      <package pattern="WindEngine.Publish.$RuntimeIdentifier"/>
      $runtimePatterns
    </packageSource>
  </packageSourceMapping>
</configuration>
"@ | Set-Content -LiteralPath $config -Encoding utf8NoBOM
}

dotnet @arguments "-p:RestoreConfigFile=$config"
if ($LASTEXITCODE) { throw "NativeAOT publish failed for $RuntimeIdentifier." }
