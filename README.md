# Win墓碑 (WinTombstone)

![Platform](https://img.shields.io/badge/Platform-Windows-0078D6?style=flat-square)
![.NET](https://img.shields.io/badge/.NET-10.0-512BD4?style=flat-square)
![License](https://img.shields.io/badge/License-MIT-green?style=flat-square)

> 无感 墓碑&冻结&挂起 你的Windows程序，直到你需要它们的那一刻。

[🇺🇸 **Read in English**](./README_EN.md)

**Win墓碑** 是一款基于 .NET 10 开发的 Windows 性能优化工具。它能自动挂起（Suspend）进程以节省系统资源，并生成**墓碑窗口**提升交互体验。

---

## 💡 为什么需要Win墓碑
* 玩游戏玩到一半有其他事做。若关闭游戏，下一次启动时间太长，且存档也没了；若游戏一直挂在后台，耗电且占用硬件资源。
* 后台运行程序太多导致电脑卡顿。某些软件需临时用一下，重新打开麻烦，在后台又占用硬件资源。

## ✨ 核心亮点
*   **墓碑窗口**: 被冻结的软件窗口隐藏，取而代之的是外观几乎一致的墓碑窗口。
*   **流畅交互**: 单击墓碑窗口，立即解冻并恢复原程序，交互体验顺畅。
*   **无感冻结**: 双击墓碑窗口右下角雪花图标，快速切换自动冻结开关，后台超时后无感冻结。

## 📖 用户指南

### 快速开始
1.  运行 `WinTombstone.exe`，软件会申请管理员权限。
2.  将你想要冻结的程序置于前台，按下默认的快捷键 **`Ctrl + ~`**。
3.  该程序现已加入主界面列表中，并生成了墓碑窗口。
4.  双击墓碑窗口右下角雪花图标，快速切换自动冻结开关，后台超时30s后无感冻结。
5.  需要使用时，**单击**墓碑窗口，程序瞬间复活。


### 主界面功能
*   **列表管理**: 支持拖拽上下排序。右侧选项：冻结&解冻程序、自动冻结开关&超时时间、删除。
  * **设置**
    *  **快捷键**: 默认快捷键为 **`Ctrl + ~`**，可自行设置。
    *   **黑名单**: 设置禁止冻结的程序，重要的Windows系统进程不可冻结。
    *   **同时冻结子进程**：默认开启。关闭后不再递归选择子进程；显式关联的程序仍受关联规则控制。
    *   **关联冻结**：按可执行文件名匹配。若两个应用共用一个进程，最后一个持有者解冻时才恢复它。修改关联规则不会改变已冻结的进程集合。
    *   **外观 → 冻结窗口截图**：默认使用清晰原图，保留文字和细节。选择「模糊预览」后，截图的宽高各缩至约 1/4，再模糊一次并释放原图。常驻截图像素数约为原来的 1/16，不代表整个程序的内存或截图时的峰值。更改从下次冻结开始生效。
    *   **外观 → 启用窗口动效**：关闭后立即禁用 Win墓碑自身的窗口过渡，包括已经打开的墓碑窗口。开启时遵循 Windows 动画设置。动效和截图清晰度互不影响。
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

在 Windows x64 和 .NET 10 SDK 下运行。默认检查使用模拟 Job 和临时配置，不接触实际进程。`--native` 仅冻结测试自己启动的独立窗口进程，`--render` 额外检查 WinForms 布局。

```powershell
dotnet run --project tests/WinTombstone.Checks.csproj -c Release -p:Platform=x64
dotnet run --project tests/WinTombstone.Checks.csproj -c Release -p:Platform=x64 -- --native --render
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
- `publish_*`: `.publish` 参数指定目录
- `build`: `bin\Release\net10.0-windows\win-x64`

## 🙌 致谢

本项目在开发中获得了宝贵的灵感与帮助：

*  感谢 [Suspend-Process-GUI](https://github.com/TomIsFat/Suspend-Process-GUI) 项目提供的灵感。
*  感谢 **Gemini 3 Pro** 完成项目的初创。感谢 **HFreezer** 和 **Mimo** ，实现特殊软件的冻结

---
Copyright © 2025 WinTombstone Developers.
