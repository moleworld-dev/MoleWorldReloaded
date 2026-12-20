#!/usr/bin/env bash
set -euo pipefail
mkdir -p "$1"
dist=$(cd "$1" && pwd)
work=$(mktemp -d "${RUNNER_TEMP}/moleworld-harmony.XXXXXXXX")
trap 'rm -rf -- "$work"' EXIT

: "${DEVECO_TOOLCHAIN_ROOT:?Set the DevEco command-line tools path.}"
export DEVECO_SDK_HOME="$DEVECO_TOOLCHAIN_ROOT/sdk"
ndk="$DEVECO_SDK_HOME/default/openharmony/native"
export PATH="$DEVECO_TOOLCHAIN_ROOT/tool/node/bin:$DEVECO_TOOLCHAIN_ROOT/bin:$ndk/llvm/bin:$PATH"
feed="$work/feed"
mkdir -p "$feed"
aot_release=https://github.com/springmin/sdk-ohos/releases/download/aot-packs-11.0.1
runtime_release=https://github.com/springmin/runtime-ohos/releases/download/v11.0.1-ohos
download() {
  local origin=$1 file=$2 checksum=$3
  curl --fail --silent --show-error --location --retry 3 --output "$feed/$file" "$origin/$file"
  printf '%s  %s\n' "$checksum" "$feed/$file" | sha256sum --check --quiet
}
# sdk-ohos refreshed the 11.0.1 packs from full build 48419728904.
download "$aot_release" Microsoft.DotNet.ILCompiler.11.0.1.nupkg c0f69fab5a773bb83259f508619ad3f2cccf480b2762eda1cf840411076b4392
download "$aot_release" Microsoft.NET.ILLink.Tasks.11.0.0-rtm.26472.124.nupkg 9df0c53dbda5feb4f8df06fe0a8fe66fa5c3db7d021e6b3fa5c079d601630e0e
download "$aot_release" Microsoft.NETCore.App.Runtime.NativeAOT.openharmony-arm64.11.0.1.nupkg f057494dc3b25552d4408daef867a6c6e95c2273c6277d42f72a3eb4dffb353a
download "$aot_release" runtime.linux-x64.Microsoft.DotNet.ILCompiler.11.0.1.nupkg ecd9551b37c0b71a231dfc80b91b5aeea36fb0776943e8795fe20292a6231c15
download "$aot_release" runtime.openharmony-arm64.Microsoft.DotNet.ILCompiler.11.0.1.nupkg 46ac22c15aaa74f53594fba7c3117b8fe4ac55257074e884611aaeea0e1d9edd
download "$runtime_release" Microsoft.NETCore.App.Host.openharmony-arm64.11.0.1.nupkg 1f1759358e4fff79f663762b05a7ff50263fd019afd6e7da704bbaa4621c1fd4
download "$runtime_release" Microsoft.NETCore.App.Runtime.openharmony-arm64.11.0.1.nupkg a17283e0dbead4fe5b722a97fc307d2c48133d771d92870c7d4b204ed304e960

sdk="$(dirname "$(readlink -f "$(command -v dotnet)")")/sdk/$(dotnet --version)"
python3 - "${RestoreConfigFile:-NuGet.Config}" "$work" "$sdk" <<'PY'
import json
import sys
from pathlib import Path
import xml.etree.ElementTree as ET

base, work, sdk = map(Path, sys.argv[1:])
graph = json.loads((sdk / "PortableRuntimeIdentifierGraph.json").read_text())
graph["runtimes"].setdefault("openharmony-arm64", {"#import": ["unix-arm64"]})
(work / "runtime-graph.json").write_text(json.dumps(graph))
config = ET.parse(base)
ET.SubElement(config.find("packageSources"), "add", key="OpenHarmony NativeAOT", value=str(work / "feed"))
config.write(work / "NuGet.Config", encoding="utf-8", xml_declaration=True)
PY

project=platforms/MoleWorld.OpenHarmony
publish="$work/publish"
stage="$work/Harmony"
dotnet publish "$project/MoleWorld.OpenHarmony.csproj" -c Release --artifacts-path "$work/build" \
  -o "$publish" -p:MoleWorldOpenHarmonyCi=true "-p:RestoreConfigFile=$work/NuGet.Config" \
  "-p:RuntimeIdentifierGraphPath=$work/runtime-graph.json" \
  "-p:SysRoot=$ndk/sysroot" "-p:CppCompilerAndLinker=$ndk/llvm/bin/clang++"

cp -R -- "$project/Harmony" "$stage"
sed -i 's/5\.1\.0(18)/26.0.0/' "$stage/build-profile.json5"
shopt -s nullglob
libraries=()
for library in "$publish"/*.so.[0-9]*; do libraries+=(--library "$library"); done
node "$publish/wind/native/stage-hap.mjs" --project "$stage" --publish "$publish" --abi arm64-v8a \
  "${libraries[@]}"

(
  cd "$stage"
  ohpm install
  hvigorw --no-daemon --mode module -p product=default -p module=entry@default -p buildMode=release assembleHap
)
hap="$stage/entry/build/default/outputs/default/entry-default-unsigned.hap"
[[ -s "$hap" ]]
python3 - "$hap" <<'PY'
import sys
import zipfile
with zipfile.ZipFile(sys.argv[1]) as hap:
    names = set(hap.namelist())
    if "libs/arm64-v8a/libgame.so" not in names or not any(name.endswith("/mole.catalog") for name in names):
        raise SystemExit("OpenHarmony HAP is missing the player library or its resource catalog.")
PY
cp -- "$hap" "$dist/MoleWorld-openharmony-arm64-unsigned.hap"
