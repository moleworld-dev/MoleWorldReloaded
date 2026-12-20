# Linux 原生后端

源码运行和 Linux 发行包都使用此入口。在 Wayland 会话里默认使用 Wayland，否则使用 X11。渲染、音频和桌面集成使用系统已安装的库。

## 从源码运行

需要 .NET 11 SDK、.NET 10 运行时和有可用图形驱动的 X11 或 Wayland 桌面。项目从 NuGet.org 还原固定版本的 WindEngine。在仓库根目录运行以下命令。

```sh
dotnet run --project platforms/MoleWorld.Linux
```

调试时可以用下面的方式指定窗口系统、渲染后端和独立存档目录：

```sh
MOLEWORLD_NATIVE_WINDOW_SYSTEM=x11 MOLEWORLD_NATIVE_GRAPHICS=vulkan \
  dotnet run --project platforms/MoleWorld.Linux -- --data-root /tmp/moleworld-native
```

- 窗口系统：`auto`、`x11`、`wayland`。
- 渲染后端：`auto`、`gles`、`gl`、`vulkan`。自动模式使用引擎的回退顺序；显式指定时不会偷偷切到别的后端。

## 发布

在 Windows x64 上运行 `./scripts/publish.ps1 Linux -RuntimeIdentifier linux-x64`，发布 SDK 从 NuGet.org 还原。其他架构使用 `./scripts/ci/package-linux.ps1 -RuntimeIdentifier linux-arm64 -OutputDirectory dist`，按需替换 RID。脚本会根据已还原的 Linux 平台包版本下载对应的交叉发布工具。发行流程为 x64、ARM64、RISC-V64 和 LoongArch64 分别生成 glibc 和 musl 包。
