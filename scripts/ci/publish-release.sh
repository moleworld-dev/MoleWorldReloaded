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
  MoleWorld-ioslegacy-arm-unsigned.ipa
  MoleWorld-ioslegacy-arm64-unsigned.ipa
  MoleWorld-ioslegacy-universal-unsigned.ipa
  MoleWorld-osx-arm64.zip
  MoleWorld-switch-arm64.nro
  MoleWorld-openharmony-arm64-unsigned.hap
  LICENSE.txt
)
cp "$repo/LICENSE" LICENSE.txt
for file in "${files[@]}"; do
  [[ -s "$file" ]] || { echo "Missing package $file" >&2; exit 1; }
done
sha256sum "${files[@]}" > SHA256SUMS.txt
files+=(SHA256SUMS.txt)

tagged_commit=$(gh api "repos/$GH_REPO/commits/refs/tags/$RELEASE_TAG" --jq '.sha')
if [[ "$tagged_commit" != "$GITHUB_SHA" ]]; then
  echo "Tag $RELEASE_TAG points to a different commit." >&2
  exit 1
fi
if draft=$(gh release view "$RELEASE_TAG" --json isDraft --jq '.isDraft'); then
  if [[ "$draft" == false ]]; then
    names=$(gh release view "$RELEASE_TAG" --json assets --jq '.assets[].name')
    for file in "${files[@]}"; do grep -Fxq "$file" <<< "$names" || exit 1; done
    exit 0
  fi
else
  gh release create "$RELEASE_TAG" --draft --verify-tag \
    --title "MoleWorld Reloaded $RELEASE_TAG" \
    --notes '本游戏官方安装包免费。标题画面可点击 GitHub 入口。项目自有代码采用 GPL v3，许可证见 LICENSE.txt，对应源码见本页的 Source code 附件。Windows 请运行安装程序，Android 直接安装 APK。iOS 与鸿蒙附件需要自行签名后安装。iOS Legacy 的 arm、arm64、universal 分别对应 ARMv7、ARM64、双架构。'
fi
gh release upload "$RELEASE_TAG" "${files[@]}" --clobber
gh release edit "$RELEASE_TAG" --draft=false
