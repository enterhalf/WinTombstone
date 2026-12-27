<h1 align="center">WinTombstone · Win墓碑</h1>

<p align="center"><strong>按下快捷键，让游戏停在眼前。点一下原来的窗口，接着用。</strong></p>
<p align="center">
  <a href="https://github.com/enterhalf/WinTombstone/releases/latest">下载最新版</a> ·
  <a href="#选哪个版本">版本选择</a> ·
  <a href="https://github.com/enterhalf/WinTombstone/issues">反馈问题</a> ·
  <a href="README_EN.md">English</a>
</p>

![光界力演示：按 Ctrl + ~，银蓝色边缘沿窗口展开；单击预览，边缘随窗口恢复而消散。](docs/images/zh-demo.webp)

Win墓碑是一个 Windows 托盘工具。它能暂停后台程序，减少不必要的 CPU 和 GPU 活动，同时把最后一帧留在桌面上。你可以拖动这张预览，也可以直接点它恢复程序，无需打开进程列表。

有些游戏很难用常规挂起工具暂停。以《原神》PC 客户端为例，项目维护者已用 Win墓碑成功冻结并恢复游戏。实际兼容性会随游戏版本和运行环境变化。

> 冻结的是本机进程，不是服务器。联网游戏可能需要重连。冻结不等于存档，程序仍会占用内存。

## 选哪个版本

适用于 **Windows 10 2004（19041）及以上版本，包括 Windows 11，x64**。运行时需要管理员权限。

| 使用方式 | Full · 自带 .NET | Lite · 使用系统 .NET |
| :--- | :--- | :--- |
| **绿色便携版** · 解压即用 | [下载 ZIP](https://github.com/enterhalf/WinTombstone/releases/latest/download/WinTombstone-win-x64-Portable-Full.zip) | [下载 ZIP](https://github.com/enterhalf/WinTombstone/releases/latest/download/WinTombstone-win-x64-Portable-Lite.zip) |
| **安装版** · 开始菜单、系统卸载 | [下载安装程序](https://github.com/enterhalf/WinTombstone/releases/latest/download/WinTombstone-win-x64-Setup-Full.exe) | [下载安装程序](https://github.com/enterhalf/WinTombstone/releases/latest/download/WinTombstone-win-x64-Setup-Lite.exe) |

不确定就选 **便携版 Full**。将整个 ZIP 解压到独立目录，运行根目录的 `WinTombstone.exe`，保留旁边的 `Shell` 文件夹。

四个版本都包含 WinUI 组件。Lite 体积更小，需要 [.NET 10 桌面运行时（x64）](https://aka.ms/dotnet/10.0/windowsdesktop-runtime-win-x64.exe)。缺少时，安装版会在安装过程中提示，便携版通常会在首次启动时显示 .NET 下载提示。运行下载的安装程序后，再打开 Win墓碑即可。

## 从冻结到恢复

1. **按下 <kbd>Ctrl</kbd> + <kbd>~</kbd>。** 让目标窗口处于前台，按下快捷键（通常是 Esc 下方那颗键，不用按 Shift）。程序自动加入列表。预览盖住窗口时，Win墓碑会尝试释放游戏锁定的鼠标。
2. **把窗口留在桌面上。** 银蓝色的「光界力」沿四边展开，随后保持静止。冻结完成后可以把预览拖到一旁，原窗口会在新位置恢复。按错了？在准备阶段单击预览就能取消。
3. **单击预览主体。** 程序先恢复，预览再淡出。淡出期间，后续点击会直接落到原窗口上，不用等动画播完。

想让程序在切走后自己暂停？单击预览右下角的**雪花或状态文字**，即可切换自动冻结。默认在后台连续停留 **30 秒**后冻结。每个程序都能单独设置等待时间（1–86,400 秒）。

## 管理应用

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/zh-dark.webp">
  <img src="docs/images/zh-light.webp" alt="应用管理：按状态筛选、设置各程序的后台等待时间，或一键全部解冻" width="100%">
</picture>

- **托盘与列表**：左键单击托盘图标，批量添加程序、筛选冻结状态或拖动排序。关闭或最小化管理窗口会退出界面进程，不影响托盘、快捷键和已冻结的程序。
- **外观**：默认保留清晰原图。多窗口或高分辨率场景可改用「模糊预览」，保留的截图像素约为原来的 1/16。也可以把默认的「光界力」切换为「冰蓝」或关闭动效。
- **进程范围**：默认包含子进程。需要同时暂停模拟器等程序的独立后台组件时，可按可执行文件名添加关联。共享进程会在最后一个关联应用解冻后恢复。重要程序可加入黑名单。

## 退出、升级与恢复

**升级前，请在旧版托盘菜单中选择「全部解冻」，确认窗口恢复后再选择「退出」。** 便携版请解压到新目录，只需复制旧版 `WinTombstone.exe` 旁的 `settings.json` 即可保留设置。安装版从 Full 改用 Lite 时，先卸载 Full，避免混用运行时。配置文件不保存冻结会话。

<details>
<summary>没有截图，或单击后程序仍未恢复？</summary>

最小化、截图超时或窗口过大时，预览可能只显示占位背景，仍可单击恢复。如果程序没有恢复，打开管理界面选择「重试解冻」，或从托盘选择「全部解冻」。不要强制结束 Win墓碑。

反馈问题时，请附上 Windows 版本、目标程序版本、手动或自动冻结方式，以及复现步骤。错误日志位于 `%LOCALAPPDATA%\WinTombstone\errors.log`，分享前请隐去个人路径等信息。

</details>

<details>
<summary>从源码构建与测试</summary>

在 Windows x64 上安装 .NET 10 SDK，先全部解冻并从托盘退出，再在仓库根目录运行：

```powershell
.\Build-Local.ps1
dotnet run --project tests/WinTombstone.Checks.csproj -c Release -p:Platform=x64 -- --native --shell --render
```

日常测试入口固定为 `publish_rim\WinTombstone.exe`。原生测试只冻结它自己启动的探针程序。托盘宿主通过 Windows Job Objects 管理冻结会话，WinUI 3 界面按需启动。

[发布工作流](.github/workflows/release.yml)在推送标签时自动构建两套便携版、两套安装包和 SHA-256 校验文件。也可以用 PowerShell 7 运行 `./packaging/Build-Release.ps1 -Tag 3.0.0`，在独立目录中本地打包，不会发布到 GitHub。

</details>
