#requires -Version 7.2
param(
    [Parameter(Mandatory)][string]$EngineDirectory,
    [Parameter(Mandatory)]
    [ValidateSet('Windows','Linux','Android','iOS','iOS.Legacy','macOS','Switch','OpenHarmony')]
    [string]$Platform
)

$ErrorActionPreference = 'Stop'
$engine = (Resolve-Path -LiteralPath $EngineDirectory).Path
$feed = (New-Item -ItemType Directory -Force -Path (Join-Path $engine 'artifacts/packages')).FullName
$graphics = @{
    Windows = 'Direct3D9','Direct3D11','Direct3D12','OpenGL','Vulkan'
    Linux = 'OpenGL','Vulkan'
    Android = 'OpenGL','Vulkan'
    iOS = 'OpenGL','Metal'
    'iOS.Legacy' = 'OpenGL'
    macOS = 'OpenGL','Metal'
    Switch = 'OpenGL','Deko3d'
    OpenHarmony = 'OpenGL','Vulkan'
}
$projects = @(
    'src/WindEngine/WindEngine.csproj'
    'src/WindEngine.Build.Abstractions/WindEngine.Build.Abstractions.csproj'
    'src/particles/WindEngine.Particles.Cocos/WindEngine.Particles.Cocos.csproj'
    'tools/WindEngine.Particles.Cocos.Build/WindEngine.Particles.Cocos.Build.csproj'
    'tools/WindEngine.Build/WindEngine.Build.csproj'
)
$projects += $graphics[$Platform] | ForEach-Object { "src/graphics/WindEngine.Graphics.$_/WindEngine.Graphics.$_.csproj" }
$platformProject = if ($Platform -eq 'Switch') { 'WindEngine.Platforms.Switch.Homebrew' } else { "WindEngine.Platforms.$Platform" }
$projects += "src/platforms/$platformProject/$platformProject.csproj"

foreach ($project in $projects) {
    $properties = @("-p:Version=$env:WindEngineVersion", '-p:NuGetAudit=false')
    if ($Platform -in 'iOS','macOS') {
        $properties += "-p:WindEngineAppleTarget=net10.0-$($Platform.ToLowerInvariant())"
    }
    dotnet pack (Join-Path $engine $project) -c Release -o $feed @properties --nologo -v:q
    if ($LASTEXITCODE) { throw "Could not package $project." }
}

$config = Join-Path $feed 'NuGet.Config'
$escapedFeed = [Security.SecurityElement]::Escape($feed)
@"
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="WindEngine" value="$escapedFeed" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
</configuration>
"@ | Set-Content -LiteralPath $config -Encoding utf8
if ($env:GITHUB_ENV) {
    "WINDENGINE_SOURCE=$engine","WINDENGINE_FEED=$feed","RestoreConfigFile=$config" |
        Add-Content -LiteralPath $env:GITHUB_ENV -Encoding utf8
}
