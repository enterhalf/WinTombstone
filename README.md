# Win墓碑 (WinTombstone)

![Platform](https://img.shields.io/badge/Platform-Windows-0078D6?style=flat-square)
![.NET](https://img.shields.io/badge/.NET-10.0-512BD4?style=flat-square)
![License](https://img.shields.io/badge/License-MIT-green?style=flat-square)

> 无感 墓碑&冻结&挂起 你的Windows程序，直到你需要它们的那一刻。

[🇺🇸 **Read in English**](./README_EN.md)

**Win墓碑** 是一款基于 .NET 10 开发的 Windows 性能优化工具。它能自动挂起（Suspend）进程以节省系统资源，并生成**墓碑窗口**提升交互体验。

---

## 运行与升级

- Windows 10 2004（19041）或更新版本，x64。通过根目录的 `WinTombstone.exe` 启动，**保留整个 `Shell` 文件夹**，不要单独运行其中的程序。
- 如果旧版正在运行，先在旧版托盘选择「全部解冻」，确认恢复后正常退出。可将旧版旁的 `settings.json` 复制到新版根目录，再启动新版。配置不会迁移正在冻结的会话。
- 管理界面使用 WinUI 3。关闭或最小化时，界面进程会退出以释放内存；左键点击托盘图标重新打开。退出常驻程序请使用托盘菜单。
- 清单为空且无待清理会话时，不启动后台轮询。打开界面时会临时加载 Windows App SDK，后台只保留托盘、热键、冻结管理和必要的截图窗口。

## 💡 为什么需要Win墓碑
* 玩游戏玩到一半有其他事做。若关闭游戏，下一次启动时间太长，且存档也没了；若游戏一直挂在后台，耗电且占用硬件资源。
* 后台运行程序太多导致电脑卡顿。某些软件需临时用一下，重新打开麻烦，在后台又占用硬件资源。

## ✨ 核心亮点
*   **墓碑窗口**: 冻结时用带状态边框的截图替代原窗口，右下角显示应用图标和名称，模糊预览还会在左上角显示一份清晰的标识。主界面也会用蓝色描边标出已冻结的程序。
*   **流畅交互**: 单击墓碑窗口主体即可解冻。若先拖动墓碑窗口，原窗口会在新位置恢复。
*   **无感冻结**: 单击右下角的雪花或状态文字，或在主界面单击「自动冻结」及其开关，即可切换自动冻结。

## 📖 用户指南

### 快速开始
1.  运行 `WinTombstone.exe`，软件会申请管理员权限。
2.  将你想要冻结的程序置于前台，按下默认的快捷键 **`Ctrl + ~`**。
3.  程序加入主界面列表。墓碑窗口盖住原窗口后，Win墓碑会立即尝试释放被前台程序锁定的鼠标。入场动效结束后才隐藏原窗口并冻结进程；不播放动效时，预览也会保留至少 0.5 秒。准备期间单击墓碑窗口主体可取消冻结。
4.  单击窗口右下角的雪花或状态文字启用自动冻结，默认等待程序转入后台 30 秒后冻结。
5.  需要使用时，**单击**墓碑窗口主体即可解冻。


### 主界面功能
*   **列表管理**：可批量添加程序，在「全部 / 已冻结 / 自动冻结」之间筛选。拖动左侧手柄或使用右侧菜单排序、移除。开启自动冻结后可编辑后台等待时间（1–86400 秒）。
  * **设置**：设置更改立即生效，由托盘程序自动保存。添加或编辑列表条目时仍需确认。
    *  **快捷键**: 默认快捷键为 **`Ctrl + ~`**，可自行设置。
    *   **黑名单**: 设置禁止冻结的程序，重要的Windows系统进程不可冻结。
    *   **同时冻结子进程**：默认开启。关闭后不再递归选择子进程；显式关联的程序仍受关联规则控制。
    *   **关联冻结**：按可执行文件名匹配。若两个应用共用一个进程，最后一个持有者解冻时才恢复它。修改关联规则不会改变已冻结的进程集合。
    *   **外观 → 冻结窗口截图**：默认使用清晰原图，保留文字和细节。选择「模糊预览」后，截图的宽高各缩至约 1/4，再做一次高斯模糊并释放原图。播放入场动效时，模糊预览逐渐盖住仍可见的原窗口；不播放动效时直接显示模糊预览。常驻截图像素数约为原来的 1/16，不代表整个程序的内存或截图时的峰值。更改从下次冻结开始生效。
    *   **外观 → 主题**：可选跟随系统、浅色或深色，切换后立即生效。
    *   **外观 → 冻结动效**：「光界力」（默认）在窗口四边柔和展开银蓝色折射光，冻结期间保持静止，不持续刷新。解冻时光带从静止状态收拢消散。「冰蓝」的高光从四角汇向各边中点，随后只保留蓝色描边。「关闭」仅显示普通蓝边。播放解冻动效时，程序先恢复，淡出的预览不拦截点击。最小化的窗口跳过动效。
    *   **外观 → 播放方式**：可选「跟随系统」（默认）或「始终播放」。跟随系统时，若 Windows 已关闭动画或正在使用远程桌面，会跳过动画；「光界力」仍直接显示静态折射边框。
*   **系统托盘**: 软件最小化至托盘，**右键**托盘图标可彻底退出程序。

## ❓ Q&A
* 为什么有时候看不到窗口截图？
    * 原窗口最小化、截图超时或超出截图预算时会显示占位背景，点击仍可恢复。
* 冻结失败怎么办？
    * 应用已退出、受保护或无法加入 Job 时，本次冻结会回滚。不会尝试接管其他工具挂起的进程。
* 如何安全退出？
    * 右键托盘图标退出会先取消准备中的冻结，再恢复本次运行持有的进程和窗口，最后等待配置写入。若提示“重试解冻”，请重试或执行“全部解冻”，不要直接强制结束 Win墓碑。强制终止、崩溃或断电后无法保证自动恢复。
    * 配置保存在程序目录下的 `settings.json`。读取到损坏的 JSON 时会先备份原文件。运行错误记录在 `%LOCALAPPDATA%\WinTombstone\errors.log`。

## 回归检查

使用 Windows x64、.NET 10 SDK。默认检查使用模拟 Job、临时配置和测试托盘；`--native` 只冻结测试自己启动的探针进程。`--shell` 检查界面开关、最小化、管道与重新连接；`--render` 生成中英文、明暗主题和截图预览（结果位于日志首行的临时目录）。`--bench` 单独运行，界面关闭稳定 2.5 秒后采样 10 秒，记录空列表测试宿主的专用内存、工作集、CPU 时间与句柄数，不代表游戏运行时开销。

```powershell
dotnet run --project tests/WinTombstone.Checks.csproj -c Release -p:Platform=x64
dotnet run --project tests/WinTombstone.Checks.csproj -c Release -p:Platform=x64 -- --native --shell --render
dotnet run --project tests/WinTombstone.Checks.csproj -c Release -p:Platform=x64 -- --bench
```

## 编译命令

**不需要装 .NET 依赖的 Release（独立版，体积大）**
```powershell
dotnet publish WinTombstone.csproj -c Release -r win-x64 --self-contained true -p:Platform=x64 -o .\publish_full
```

**需要装 .NET 依赖的 Release（框架依赖，体积小）**
```powershell
dotnet publish WinTombstone.csproj -c Release -r win-x64 --self-contained false -p:Platform=x64 -o .\publish_standard
```

**仅编译 Release（用于调试，体积小）**
```powershell
dotnet build WinTombstone.csproj -c Release -p:Platform=x64
```

**仅编译 Debug（用于开发调试）**
```powershell
dotnet build WinTombstone.csproj -c Debug -p:Platform=x64
```

产物位置：
- `publish_*`: `-o` 参数指定目录，请为独立版和框架依赖版使用不同的空目录
- `build`: `bin\x64\Release\net10.0-windows10.0.19041.0\`

## 🙌 致谢

本项目在开发中获得了宝贵的灵感与帮助：

*  感谢 [Suspend-Process-GUI](https://github.com/TomIsFat/Suspend-Process-GUI) 项目提供的灵感。
*  感谢 **Gemini 3 Pro** 完成项目的初创。感谢 **HFreezer** 和 **Mimo** ，实现特殊软件的冻结

---
Copyright © 2025 WinTombstone Developers.
