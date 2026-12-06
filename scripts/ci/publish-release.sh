#!/usr/bin/env bash
set -euo pipefail
repo=$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)
cd "$1"
files=(
  MoleWorld-windows-setup.exe
  MoleWorld-linux-x64.tar.gz
  MoleWorld-linux-arm64.tar.gz
  MoleWorld-linux-riscv64.tar.gz
  MoleWorld-linux-loongarch64.tar.gz
  MoleWorld-linux-musl-x64.tar.gz
  MoleWorld-linux-musl-arm64.tar.gz
  MoleWorld-linux-musl-riscv64.tar.gz
  MoleWorld-linux-musl-loongarch64.tar.gz
  MoleWorld-android.apk
  MoleWorld-ios-arm64-unsigned.ipa
  MoleWorld-osx-arm64.zip
  MoleWorld-switch-arm64.nro
  MoleWorld-openharmony-arm64-unsigned.hap
  LICENSE.txt
)
if [[ "${INSTALLERS_ONLY:-false}" == true ]]; then
  installers=(MoleWorld-windows-setup.exe MoleWorld-android.apk)
  superseded=(MoleWorld-windows-x64-setup.exe MoleWorld-android-arm64.apk)
  for file in "${installers[@]}"; do
    [[ -s "$file" ]] || { echo "Missing package $file" >&2; exit 1; }
  done

  release=$(gh api "repos/$GH_REPO/releases/tags/$RELEASE_TAG")
  jq -e '.draft == false and .immutable != true' >/dev/null <<< "$release"
  release_id=$(jq -r '.id' <<< "$release")
  tag_ref="refs/tags/$RELEASE_TAG"
  old_ref=$(gh api "repos/$GH_REPO/git/ref/tags/$RELEASE_TAG" --jq '.object.sha')
  old_commit=$(gh api "repos/$GH_REPO/commits/$RELEASE_TAG" --jq '.sha')
  relation=$(gh api "repos/$GH_REPO/compare/$old_commit...$GITHUB_SHA" --jq '.status')
  [[ "$relation" == ahead || "$relation" == identical ]] || { echo 'Release tag is not an ancestor of the build.' >&2; exit 1; }

  for file in "${files[@]}"; do
    case "$file" in
      MoleWorld-windows-setup.exe|MoleWorld-android.apk) ;;
      *) jq -e --arg name "$file" '.assets | any(.name == $name and .state == "uploaded")' >/dev/null <<< "$release" ;;
    esac
  done

  # Derive checksums for retained assets from GitHub without downloading every platform.
  jq -er '.assets[] | select(.name != "SHA256SUMS.txt"
      and .name != "MoleWorld-windows-x64-setup.exe" and .name != "MoleWorld-android-arm64.apk"
      and .name != "MoleWorld-windows-setup.exe" and .name != "MoleWorld-android.apk")
      | if .state == "uploaded" and (.digest | test("^sha256:[0-9a-f]{64}$"))
        then "\(.digest | ltrimstr("sha256:"))  \(.name)" else error("Missing digest for \(.name)") end' \
      <<< "$release" > SHA256SUMS.txt
  sha256sum "${installers[@]}" >> SHA256SUMS.txt
  LC_ALL=C sort -k2 -o SHA256SUMS.txt SHA256SUMS.txt

  gh release upload "$RELEASE_TAG" "${installers[@]}" --clobber
  uploaded=$(gh api "repos/$GH_REPO/releases/$release_id")
  while read -r digest file; do
    jq -e --arg name "$file" --arg digest "sha256:$digest" \
        '.assets | any(.name == $name and .digest == $digest and .state == "uploaded")' >/dev/null <<< "$uploaded"
  done < SHA256SUMS.txt

  if [[ "$old_commit" != "$GITHUB_SHA" ]]; then
    git -C "$repo" -c credential.helper= -c 'credential.helper=!gh auth git-credential' push \
      --force-with-lease="$tag_ref:$old_ref" origin "$GITHUB_SHA:$tag_ref"
  fi
  gh release upload "$RELEASE_TAG" SHA256SUMS.txt --clobber
  for file in "${superseded[@]}"; do
    if jq -e --arg name "$file" '.assets | any(.name == $name)' >/dev/null <<< "$uploaded"; then
      gh release delete-asset "$RELEASE_TAG" "$file" --yes
    fi
  done
  exit 0
fi

cp "$repo/LICENSE" LICENSE.txt
for file in "${files[@]}"; do
  [[ -s "$file" ]] || { echo "Missing package $file" >&2; exit 1; }
done
sha256sum "${files[@]}" > SHA256SUMS.txt
files+=(SHA256SUMS.txt)

tag_refs=$(gh api "repos/$GH_REPO/git/matching-refs/tags/$RELEASE_TAG" --jq '.[].ref')
if grep -Fxq "refs/tags/$RELEASE_TAG" <<< "$tag_refs"; then
  tagged_commit=$(gh api "repos/$GH_REPO/commits/$RELEASE_TAG" --jq '.sha')
  if [[ "$tagged_commit" != "$GITHUB_SHA" ]]; then
    echo "Tag $RELEASE_TAG points to a different commit." >&2
    exit 1
  fi
fi
if draft=$(gh release view "$RELEASE_TAG" --json isDraft --jq '.isDraft'); then
  if [[ "$draft" == false ]]; then
    names=$(gh release view "$RELEASE_TAG" --json assets --jq '.assets[].name')
    for file in "${files[@]}"; do grep -Fxq "$file" <<< "$names" || exit 1; done
    exit 0
  fi
else
  gh release create "$RELEASE_TAG" --draft --target "$GITHUB_SHA" \
    --title "MoleWorld Reloaded $RELEASE_TAG" \
    --notes '本游戏官方安装包免费。标题画面可点击 GitHub 入口。项目自有代码采用 GPL v3，许可证见 LICENSE.txt，对应源码见本页的 Source code 附件。Windows 请运行安装程序，Android 直接安装 APK。iOS 与鸿蒙附件需要自行签名后安装。'
fi
gh release upload "$RELEASE_TAG" "${files[@]}" --clobber
gh release edit "$RELEASE_TAG" --draft=false
