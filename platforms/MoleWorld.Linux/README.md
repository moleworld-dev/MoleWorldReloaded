# Linux 原生后端

源码运行和 Linux 发行包都使用此入口。在 Wayland 会话里默认使用 Wayland，否则使用 X11。渲染、音频和桌面集成使用系统已安装的库。

## 从源码运行

需要 .NET 11 SDK、.NET 10 运行时、PowerShell 7.2+（用于打包引擎依赖），以及有可用图形驱动的 X11 或 Wayland 桌面。把 WindEngine 检出到 MoleWorldReloaded 的同级目录。以下命令从 MoleWorldReloaded 根目录执行：

```sh
git clone https://github.com/YingFengTingYu/WindEngine.git ../WindEngine # 已有目录则跳过
git -C ../WindEngine fetch origin main
git -C ../WindEngine checkout --detach 6cc6e07e1b45a1b1197ea8cc6b6a0d77b036e929

export WindEngineVersion=0.1.0-dev.94
pwsh -NoProfile -File scripts/ci/pack-engine.ps1 -EngineDirectory ../WindEngine -Platform Linux
dotnet run --project platforms/MoleWorld.Linux
```

这里使用本地 NuGet 源，不依赖尚未发布到 NuGet.org 的 Linux 平台包。
调试时可以用下面的方式指定窗口系统、渲染后端和独立存档目录：

```sh
MOLEWORLD_NATIVE_WINDOW_SYSTEM=x11 MOLEWORLD_NATIVE_GRAPHICS=vulkan \
  dotnet run --project platforms/MoleWorld.Linux -- --data-root /tmp/moleworld-native
```

- 窗口系统：`auto`、`x11`、`wayland`。
- 渲染后端：`auto`、`gles`、`gl`、`vulkan`。自动模式使用引擎的回退顺序；显式指定时不会偷偷切到别的后端。

## 发布

在 Windows x64 上，先将对应的 `WindEngine.Publish.<RID>` 包放入本地包源，再运行 `./scripts/publish.ps1 Linux -RuntimeIdentifier linux-x64`。发行流程为 x64、ARM64、RISC-V64 和 LoongArch64 分别生成 glibc 和 musl 包。
