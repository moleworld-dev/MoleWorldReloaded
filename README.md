# 摩尔庄园 Reloaded

在电脑上离线经营自己的摩尔庄园。你可以种植和养殖、派居民工作、布置庄园、推进 386 项主线任务，也可以乘水上飞机去黄金岛，或登上红枫号出海寻宝。

## 下载与安装

到 [GitHub Releases](https://github.com/moleworld-dev/MoleWorldReloaded/releases/latest) 打开最新版本，在 **Assets** 中选择与你的设备对应的附件。

- **Windows**　运行 `MoleWorld-windows-setup.exe`。安装器会选择 x86、x64 或 ARM64 版本。Windows XP 使用 x86 兼容版本，实际运行情况待验证。
- **Android 7.0 及以上**　下载 `MoleWorld-android.apk`，按系统提示安装。同一个 APK 支持 ARM32、ARM64 和 x86_64。
- **iPhone 和 iPad**　下载 `MoleWorld-ios-arm64-unsigned.ipa`，自行签名后安装。
- **旧款 iPhone 和 iPad**　下载 `MoleWorld-ioslegacy-universal-unsigned.ipa`，支持 ARMv7 和 ARM64，自行签名后安装。
- **Apple 芯片 Mac**　解压 `MoleWorld-osx-arm64.zip`，打开 `MoleWorld.app`。
- **Linux**　解压与系统架构和 libc 对应的 `.tar.gz`，在解压目录运行 `./MoleWorld`。 [原生 Linux 后端源码运行说明](platforms/MoleWorld.Linux/README.md)
- **Nintendo Switch**　把 `.nro` 放进 SD 卡的 `switch/MoleWorld/`，从 Homebrew Menu 启动。
- **鸿蒙 ARM64**　下载 `.hap`，自行签名后安装。

官方安装包免费。启动后，点击标题画面右上角的「本游戏免费 · GitHub」可打开项目仓库，点击画面的其他空白区域可进入庄园。游戏不需要账号，安装或解压完成后可以断网游玩。

## 从第一块田开始

1. 读完序章，找菩提接下开垦任务。点「建造」购买两块土地，在空地摆好，等居民开垦完成，再领取任务奖励。
2. 点击空田选种。居民到场后作物开始生长，成熟时点地块上方的旗子收获。未到期的作物在退出后也会继续计时。
3. 点菩提头上的感叹号继续主线。通过住宅、桥梁和台阶逐步扩建庄园。达到 18 级后，到西岸点水上飞机前往黄金岛。

鼠标或触屏可以操作地图和菜单。按 **Tab** 可打开任务簿，按 **Esc** 可关闭面板。标题画面右下角的「帮助」有更完整的操作说明。

## 语言和存档

首次启动跟随系统语言，也可从标题画面右下角的「设置」切换简体中文、繁體中文或 English。三种语言共用同一份存档。

主庄园和两个季节庄园各自保存。打开西岸的「本地庄园存档」可以切换。Windows 存档位于 `%LOCALAPPDATA%\MoleWorld\v45`。换电脑前退出游戏，再复制该文件夹即可备份。

## 当前玩法范围

### 玩法和入口缺口

- **爱丽丝仙境**目前没有游玩入口，掷骰走迷宫、收集碎片和活动回收均未开放。
- **黄金岛旧限时任务**未开放。岛上的主线、每日委托和咖啡馆委托可正常游玩。
- **春日华章**在活动日历里可以翻阅三章乐谱和规则，活动以「已结束」档案展示。
- **布多多**在主线剧情中登场，庄园赠礼入口未开放。「风之舞」和「艾草」可以在晶玉图鉴查看原有取得说明，相关旧活动仅供查阅。

### 已可玩但有原版差异

- **好友与会员**。可以邀请和拜访本地邻居、点赞、洗护动物、给水塔和贝壳树回浇。会员档位随庄园等级提升，超级贝壳可在游戏内获得或兑换。
- **签到与活动**。脚印兑换、拉姆家园、占卜、活动兑换码、海底寻宝和部分委托使用单机规则。加勒比寻宝保留五站和十五个奖池，航程和每日次数按本地规则计算。
- **画室与摆件**。画室提供四幅可独立保存的单机补绘。装饰商店出售标注「单机原创」的塔罗摆件和星图石坪。
- **操作和演出**。「左左右右」通过按键、摇杆或点屏操作。拍虫的路线和时序，以及部分界面字体和演出效果，与原版有差异。
- **主线备选物件**。第 38 项可以用黄色或粉色小旗，第 131 项可以用小黄牛。可用这些物件继续完成任务。

遇到问题时，可以在 [Issues](https://github.com/moleworld-dev/MoleWorldReloaded/issues) 描述游戏版本、所在任务和问题出现前的操作。

## 从源码构建

用 .NET 和 Windows C++ 构建工具。默认从 NuGet.org 获取 [WindEngine](https://github.com/YingFengTingYu/WindEngine)，也会自动识别相邻的 `../WindEngine/artifacts/packages` 包源。在仓库根目录运行 `./scripts/publish.ps1 Windows`。各端打包配置见 [GitHub Actions 工作流](.github/workflows/release.yml)。

旧款 iPhone 和 iPad 的通用包和本地单架构测试方法见 [iOS Legacy 构建说明](platforms/MoleWorld.iOS.Legacy/README.md)。推送 `v主版本.次版本.修订号` 标签时，工作流会构建并发布各平台安装包。

## 许可证

本项目自有的程序源代码采用 [GNU 通用公共许可证第 3 版（GPL-3.0-only）](LICENSE)。第三方组件和游戏素材各自适用其原有许可与权利。每个 GitHub Release 附有对应源码和许可证全文。
