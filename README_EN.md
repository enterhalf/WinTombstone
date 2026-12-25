# WinTombstone

![Platform](https://img.shields.io/badge/Platform-Windows-0078D6?style=flat-square)
![.NET](https://img.shields.io/badge/.NET-10.0-512BD4?style=flat-square)
![License](https://img.shields.io/badge/License-MIT-green?style=flat-square)

> Seamlessly **Tombstone** (Hibernate), **Freeze**, and **Suspend** your Windows applications until the moment you need them.

[🇨🇳 **阅读中文**](./README.md)

**WinTombstone** is a Windows performance optimization tool developed based on .NET 10. It automatically suspends (freezes) processes to save system resources and generates a **Tombstone Window** to enhance user interaction.

---

## 💡 Why WinTombstone is Necessary
* You're halfway through a game and need to do something else. Closing the game means a long restart time and losing unsaved progress; leaving it running in the background consumes power and hardware resources.
* Too many background programs cause your computer to lag. Some software is only needed temporarily; reopening it is a hassle, but running it in the background drains hardware resources.

## ✨ Core Features
* **Tombstone Window**: The frozen application window is hidden, replaced by a **Tombstone Window** that looks almost identical.
* **Smooth Interaction**: Single-click the Tombstone Window to immediately unfreeze and restore the original program, ensuring a seamless interaction experience.
* **Seamless Freezing**: Double-click the snowflake icon in the bottom-right corner of the Tombstone Window to quickly toggle the automatic freezing switch. The application will be seamlessly suspended after a timeout when running in the background.

## 📖 User Guide

### Quick Start
1.  Run `WinTombstone.exe`. The software will request administrator privileges.
2.  Bring the program you want to freeze to the foreground and press the default shortcut **`Ctrl + ~`**.
3.  The program is now added to the main interface list, and a Tombstone Window has been generated.
4.  Double-click the snowflake icon in the bottom-right corner of the Tombstone Window to quickly toggle the automatic freezing switch. The program will be seamlessly frozen after a 30-second timeout when in the background.
5.  When you need to use it, **single-click** the Tombstone Window, and the program instantly revives.

### Main Interface Features
* **List Management**: Supports drag-and-drop to reorder. Options on the right include: Freeze/Unfreeze program, Auto-Freeze Switch & Timeout, Delete.
* **Settings**
    * **Shortcut Key**: The default shortcut is **`Ctrl + ~`** and can be customized.
    * **Blacklist**: Set programs that are forbidden to freeze. Important Windows system processes cannot be frozen.
    * **Include child processes**: On by default. Explicitly linked programs are independent of this switch.
    * **Linked apps**: Programs are matched by executable name. A shared process resumes when its final owner releases it. Editing the rules does not change an existing freeze session.
    * **Appearance → Frozen window preview**: Clear (default) keeps text and details at the original resolution. Blurred reduces each dimension to about one quarter, blurs the preview once and releases the original. This retains about 1/16 of the screenshot pixels, not 1/16 of total app memory or peak capture memory. Changes apply on the next freeze.
    * **Appearance → Enable window animations**: Turn this off to disable WinTombstone's window transitions immediately, including on existing overlays. When enabled, transitions follow Windows animation settings. This does not affect preview quality.
* **System Tray**: The software minimizes to the tray. **Right-click** the tray icon to completely exit the program.

## ❓ Q&A
* Why is a screenshot missing?
    * Minimized windows and slow or oversized captures use a placeholder. You can still click to resume.
* What happens if freezing fails?
    * If a selected process exits or cannot be added to a Job, the operation rolls back. WinTombstone does not take over processes suspended by other tools.
* How do I exit safely?
    * Exit from the system tray. Pending freezes are cancelled, owned processes and windows are restored, and settings are flushed before exit. If recovery fails, use Retry or Unfreeze All. Recovery is not guaranteed after forced termination, a crash or power loss.
    * Settings are stored in `settings.json` beside the executable. Invalid JSON is backed up before being replaced. Errors are logged to `%LOCALAPPDATA%\WinTombstone\errors.log`.

## Regression checks

On Windows x64 with the .NET 10 SDK, run `dotnet run --project tests/WinTombstone.Checks.csproj -c Release -p:Platform=x64`. Append `-- --native --render` to exercise a dedicated test process and check WinForms layout.

## 🙌 Acknowledgements

This project gained valuable inspiration and help during development:

* 💡 **Inspiration**: Thanks to the [Suspend-Process-GUI](https://github.com/TomIsFat/Suspend-Process-GUI) project for providing the core idea.
* 🤖 **Assistance**: Thanks to **Gemini 3 Pro** for providing powerful support in architectural design and code optimization.

---
Copyright © 2025 WinTombstone Developers.
