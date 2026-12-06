#!/usr/bin/env bash
set -euo pipefail

rid=$1
mkdir -p "$2"
dist=$(cd "$2" && pwd)
work=$(mktemp -d "${RUNNER_TEMP}/moleworld-apple.XXXXXXXX")
trap 'rm -rf -- "$work"' EXIT
case "$rid" in
  ios-arm64) target=iOS ;;
  osx-arm64) target=macOS ;;
  *) echo "Unexpected Apple target $rid" >&2; exit 1 ;;
esac

project="platforms/MoleWorld.$target/MoleWorld.$target.csproj"
args=(-c Release -r "$rid" -o "$work/publish" -p:EnableCodeSigning=false
      -p:CodesignRequireProvisioningProfile=false "-p:ApplicationDisplayVersion=$RELEASE_VERSION"
      "-p:ApplicationVersion=$RELEASE_VERSION_CODE")
if [[ $target == iOS ]]; then
  dotnet publish "$project" "${args[@]}" -p:BuildIpa=true "-p:IpaPackagePath=$work/MoleWorld.ipa"
  [[ -s "$work/MoleWorld.ipa" ]]
  ditto -x -k "$work/MoleWorld.ipa" "$work/ipa"
  shopt -s nullglob
  apps=("$work/ipa/Payload/"*.app)
  [[ ${#apps[@]} == 1 ]]
  app=${apps[0]}
  bundle=$app
  assets="$app/wind-assets"
  binary_dir=$app
else
  app="$work/MoleWorld.app"
  dotnet publish "$project" "${args[@]}" -p:CreatePackage=false "-p:AppBundleDir=$app"
  bundle="$app/Contents"
  assets="$bundle/Resources/wind-assets"
  binary_dir="$bundle/MacOS"
fi

identifier=$(/usr/libexec/PlistBuddy -c 'Print :CFBundleIdentifier' "$bundle/Info.plist")
executable=$(/usr/libexec/PlistBuddy -c 'Print :CFBundleExecutable' "$bundle/Info.plist")
[[ "$identifier" == org.moleworld.manor && -x "$binary_dir/$executable" ]]
[[ $(xcrun lipo -archs "$binary_dir/$executable") == arm64 ]]
[[ -s "$assets/mole.catalog" && -s "$assets/engine.catalog" ]]

if [[ $target == iOS ]]; then
  while IFS= read -r -d '' file; do
    if file -b "$file" | grep -q '^Mach-O'; then
      if codesign -d "$file" >/dev/null 2>&1; then codesign --remove-signature "$file"; fi
    fi
  done < <(find "$app" -type f -print0)
  [[ ! -e "$app/_CodeSignature" && ! -e "$app/embedded.mobileprovision" ]]
  ditto -c -k --norsrc "$work/ipa" "$dist/MoleWorld-ios-arm64-unsigned.ipa"
else
  ditto -c -k --keepParent "$app" "$dist/MoleWorld-osx-arm64.zip"
fi
