#!/usr/bin/env bash
set -euo pipefail

# Publish once per RID. Keep the IPA produced by the workload byte for byte.
rid=${1:?Pass the device RID}
case "$rid" in
    ioslegacy-arm) expected=armv7 ;;
    ioslegacy-arm64) expected=arm64 ;;
    ioslegacy-universal) expected='armv7 arm64' ;;
    *) echo "Unsupported iOS Legacy device RID $rid" >&2; exit 1 ;;
esac
mkdir -p "${2:?Pass the output directory}"
out=$(cd "$2" && pwd)
work=$(mktemp -d "$out/.moleworld-legacy.XXXXXXXX")
trap 'rm -rf "$work"' EXIT
cd "$(dirname "${BASH_SOURCE[0]}")/../.."
name=MoleWorld.iOS.Legacy
dotnet publish "platforms/$name/$name.csproj" -c Release -r "$rid" \
    --artifacts-path "$work/build" -o "$work/publish" -p:EnableCodeSigning=false \
    "-p:ApplicationDisplayVersion=${RELEASE_VERSION:?Missing release version}" \
    "-p:ApplicationVersion=${RELEASE_VERSION_CODE:?Missing build number}"
ipa="$work/publish/$name.ipa"
[[ -s $ipa ]] || { echo "Missing unsigned IPA" >&2; exit 1; }
/usr/bin/ditto -x -k "$ipa" "$work/check"
app="$work/check/Payload/$name.app"
binary="$app/$name"
shopt -s nullglob
apps=("$work/check/Payload/"*.app)
[[ ${#apps[@]} == 1 && -x $binary ]] || { echo "Expected one executable app in Payload" >&2; exit 1; }
# The SDK places the app in the build tree since 9.3.7. Earlier kits used PublishDir.
built=$(find "$work/build/bin" "$work/publish" -type d -name "$name.app" -prune -print)
[[ -n $built && -x "$built/$name" ]] || { echo "Expected exactly one built $name.app" >&2; exit 1; }
cmp "$binary" "$built/$name"
plist="$app/Info.plist"
[[ $(plutil -extract CFBundleIdentifier raw "$plist") == org.moleworld.manor.legacy &&
   $(plutil -extract CFBundleExecutable raw "$plist") == "$name" &&
   $(plutil -extract CFBundlePackageType raw "$plist") == APPL &&
   $(plutil -extract CFBundleShortVersionString raw "$plist") == "$RELEASE_VERSION" &&
   $(plutil -extract CFBundleVersion raw "$plist") == "$RELEASE_VERSION_CODE" &&
   $(plutil -extract UISupportedInterfaceOrientations.0 raw "$plist") == UIInterfaceOrientationLandscapeLeft &&
   $(plutil -extract UISupportedInterfaceOrientations.1 raw "$plist") == UIInterfaceOrientationLandscapeRight &&
   $(plutil -extract MinimumOSVersion raw "$plist") == 7.0 &&
   $(plutil -extract DTSDKName raw "$plist") == iphoneos9.3 ]] || {
    echo "Unexpected identity, release version, orientations or SDK in Info.plist" >&2
    exit 1
}
for file in wind-assets/{mole,engine}.catalog {zh,en}.lproj/InfoPlist.strings app_icon_76.png; do
    [[ -s $app/$file ]] || { echo "Missing resource $file" >&2; exit 1; }
done
bundles=("$app"/wind-assets/*.bundle)
[[ ${#bundles[@]} -gt 0 ]] || { echo "Missing resource bundles" >&2; exit 1; }
unexpected=$(find "$work/check" \( -name _CodeSignature -o -name '*.mobileprovision' -o -name '*.provisionprofile' \
    -o -name '*.dll' -o -name '*.dylib' -o -name '*.framework' -o -name '*.appex' \) -print)
[[ -z $unexpected ]] || { echo "Unexpected IPA contents $unexpected" >&2; exit 1; }
actual=$(xcrun lipo -archs "$binary")
[[ $actual == "$expected" ]] || { echo "Expected $expected, found $actual" >&2; exit 1; }
for cpu in $expected; do
    thin="$work/$cpu"
    if [[ $rid == ioslegacy-universal ]]; then
        xcrun lipo "$binary" -thin "$cpu" -output "$thin"
    else
        cp "$binary" "$thin"
    fi
    xcrun otool -l "$thin" > "$work/commands"
    if grep -q 'cmd LC_CODE_SIGNATURE' "$work/commands"; then echo "Unexpected $cpu signature" >&2; exit 1; fi
    awk '
        $1 == "sectname" { managed = ($2 == "__managedcode") }
        managed && $1 == "size" && $2 ~ /^0x0*[1-9a-fA-F]/ { aot = 1 }
        END { exit !aot }
    ' "$work/commands" || { echo "Missing NativeAOT code for $cpu" >&2; exit 1; }
    python3 "$DOTNET_ROOT/audit.py" --arch "${cpu%v7}" --binary "$thin"
done
mv "$ipa" "$out/MoleWorld-$rid-unsigned.ipa"
shasum -a 256 "$out/MoleWorld-$rid-unsigned.ipa"
