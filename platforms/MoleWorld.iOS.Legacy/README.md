# iOS Legacy 本地构建

在 Apple 芯片 Mac 上使用 .NET 11.0.100 SDK、.NET 10 SDK、Xcode 27.2 和 PowerShell 7。目标为 `net11.0-ioslegacy`，保留 iPhoneOS 9.3 SDK 的接口和 iOS 7.0 部署下限。已验证的设备是 iOS 10.0.2 的 iPad mini 4。现代 iOS 仍使用相邻的 MoleWorld.iOS 项目。

将 [WindEngine 45e02e98](https://github.com/YingFengTingYu/WindEngine/commit/45e02e984e9778ae070001c243eb94336306a7ba) 放在本仓库的同级目录。从本仓库根目录运行以下命令。安装脚本会下载并校验 [NativeAOT_Apple 9.3.6 Preview 1](https://github.com/YingFengTingYu/NativeAOT_Apple/releases/tag/ioslegacy-9.3.6-preview.1)，在新目录里安装独立的链接工具和工作负载。这个版本修复了本游戏 ARMv7 接口分派的远跳问题。已有相同版本的独立 CLI 时，直接激活即可。

```sh
export IOSLEGACY_CLI="$HOME/.dotnet-ioslegacy-9.3.6"
bash scripts/ci/setup-ioslegacy.sh "$IOSLEGACY_CLI"
source "$IOSLEGACY_CLI/activate.sh"
export WindEngineVersion=0.1.0-dev.99
pwsh -NoProfile -File scripts/ci/pack-engine.ps1 -Platform iOS.Legacy -EngineDirectory ../WindEngine
export RestoreConfigFile="$PWD/../WindEngine/artifacts/packages/NuGet.Config"
app=platforms/MoleWorld.iOS.Legacy
dotnet build "$app"
dotnet publish "$app"
dotnet publish "$app" -c Release -r ioslegacy-arm
dotnet publish "$app" -c Release -r ioslegacy-arm64
```

也可运行 `pwsh -File scripts/publish.ps1 iOS.Legacy -RuntimeIdentifier ioslegacy-arm`。普通构建默认选择 ARM64 真机，发布默认生成 ARMv7 和 ARM64 通用 IPA。安装前需要自行签名。使用工作负载 9.3.7 时，APP 保留在构建目录，发布目录包含 IPA 和 dSYM 副本。`-p:BuildIpa=false` 关闭 IPA 打包，`-p:CopyDSYMToPublishDirectory=false` 关闭符号复制。上述安装脚本固定的旧版工作负载会将 APP 一并放入发布目录。

默认应用标识为 `org.moleworld.manor.legacy`。要在同一设备并排测试，请分别指定 `-p:ApplicationId=org.moleworld.manor.legacy.armv7 "-p:ApplicationTitle=Mole ARMv7"` 和 `-p:ApplicationId=org.moleworld.manor.legacy.arm64 "-p:ApplicationTitle=Mole ARM64"`。两者各有自己的存档。真机检查包括进入庄园、拖动地图、点菜单、音频和切到后台后恢复。

## 发版检查

推送符合 `v主版本.次版本.修订号` 格式的版本标签后，[发布工作流](../../.github/workflows/release.yml) 会把标签版本写进应用，校验架构、部署下限、签名状态、原生代码、资源和横屏设置。Release 包含以下三份未签名 IPA 和统一的 `SHA256SUMS.txt`。

| 文件 | 架构 |
| --- | --- |
| `MoleWorld-ioslegacy-arm-unsigned.ipa` | ARMv7 |
| `MoleWorld-ioslegacy-arm64-unsigned.ipa` | ARM64 |
| `MoleWorld-ioslegacy-universal-unsigned.ipa` | ARMv7 与 ARM64 |

三份发布包使用相同的应用标识，按设备选择一份签名安装。iOS 7.0 是最低部署目标，尚未在 iOS 7 真机上测试。
