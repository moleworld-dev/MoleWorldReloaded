#!/usr/bin/env bash
set -euo pipefail

root=${1:?Pass a new absolute path for the iOS Legacy CLI}
[[ $(uname -sm) == 'Darwin arm64' && $root == /* && ! -e $root ]] || {
    echo "Use an Apple Silicon Mac and a new absolute CLI path." >&2
    exit 1
}
version=9.3.6
release="https://github.com/YingFengTingYu/NativeAOT_Apple/releases/download/ioslegacy-$version-preview.1"
archive="NativeAOT.iOSLegacy.Sdk.net11.0-$version-osx-arm64.zip"
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
cd "$work"
curl -fsSL --retry 3 --proto '=https' --proto-redir '=https' "$release/$archive" -o "$archive"
echo "efd1a29f0f092ea6446896bd7e57a51cf344c3f173eb6ffe6568042d32e107df  $archive" | shasum -a 256 -c -
unzip -q "$archive"
bash ioslegacy/install-sdk.sh --output "$root" --link-only
source "$root/activate.sh"
dotnet workload list
if [[ -n ${GITHUB_ENV:-} ]]; then
    echo "$root" >> "$GITHUB_PATH"
    printf '%s\n' "DOTNET_ROOT=$root" "DOTNET_ROOT_ARM64=$root" "DOTNET_CLI_HOME=$DOTNET_CLI_HOME" \
        "IOSLEGACY_LINK_ROOT=$IOSLEGACY_LINK_ROOT" "DOTNET_CLI_USE_MSBUILD_SERVER=0" >> "$GITHUB_ENV"
fi
