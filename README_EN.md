# WinTombstone

![Platform](https://img.shields.io/badge/Platform-Windows-0078D6?style=flat-square)
![.NET](https://img.shields.io/badge/.NET-10.0-512BD4?style=flat-square)
![License](https://img.shields.io/badge/License-MIT-green?style=flat-square)

> Seamlessly **Tombstone** (Hibernate), **Freeze**, and **Suspend** your Windows applications until the moment you need them.

[🇨🇳 **阅读中文**](./README.md)

**WinTombstone** is a Windows performance optimization tool developed based on .NET 10. It automatically suspends (freezes) processes to save system resources and generates a **Tombstone Window** to enhance user interaction.

---

## Running and upgrading

- Windows 10 version 2004 (build 19041) or later, x64. Start the root `WinTombstone.exe` and keep its `Shell` subdirectory intact.
- Before upgrading, unfreeze all apps in the old version, verify recovery, and exit from the tray. You can then copy `settings.json` beside the new executable. Do not try to migrate active jobs.
- Closing or minimizing unloads the WinUI 3 interface. Left-click the tray icon to reopen. The tray process retains hotkeys, jobs and overlays without loading WinUI. When there is nothing to monitor or clean up, the polling timer stops.

## 💡 Why WinTombstone is Necessary
* You're halfway through a game and need to do something else. Closing the game means a long restart time and losing unsaved progress; leaving it running in the background consumes power and hardware resources.
* Too many background programs cause your computer to lag. Some software is only needed temporarily; reopening it is a hassle, but running it in the background drains hardware resources.

## ✨ Core Features
* **Tombstone Window**: A bordered preview replaces each frozen window. The app icon and name appear at the bottom right and, on blurred previews, also at the top left. The app list marks frozen entries with a blue outline.
* **Smooth Interaction**: Click the body of the preview to resume the app. If you drag the preview first, the app window is restored at the new position.
* **Seamless Freezing**: Click the snowflake or its label once to toggle auto-freeze. You can also click the auto-freeze label or switch in the app list.

## 📖 User Guide

### Quick Start
1.  Run `WinTombstone.exe`. The software will request administrator privileges.
2.  Bring the program you want to freeze to the foreground and press the default shortcut **`Ctrl + ~`**.
3.  The app appears in the list. As soon as the preview covers the foreground window, WinTombstone tries to release the mouse if the app has locked it. The app keeps running until the opening effect ends, or for at least 0.5 seconds without animation. WinTombstone then hides the original window and suspends the app. Click the preview body during preparation to cancel.
4.  Click the snowflake or its label in the lower-right corner to turn on auto-freeze. The default background timeout is 30 seconds.
5.  When you need to use it, **single-click** the Tombstone Window, and the program instantly revives.

### Main Interface Features
* **List management**: Add one or more executables, filter by status, drag the left handle to reorder, or open the row menu to move or remove an app. Auto-freeze accepts 1–86400 seconds.
* **Settings**: Changes take effect immediately and the tray process saves them automatically. You still need to confirm additions and edits to list entries.
    * **Shortcut Key**: The default shortcut is **`Ctrl + ~`** and can be customized.
    * **Blacklist**: Set programs that are forbidden to freeze. Important Windows system processes cannot be frozen.
    * **Include child processes**: On by default. Explicitly linked programs are independent of this switch.
    * **Linked apps**: Programs are matched by executable name. A shared process resumes when its final owner releases it. Editing the rules does not change an existing freeze session.
    * **Appearance → Frozen window preview**: Clear (default) keeps text and details at the original resolution. Blurred reduces each dimension to about one quarter, applies a Gaussian blur once and releases the original screenshot. The blurred preview fades in over the still-visible window during the opening animation, or appears immediately if animations are off. This retains about 1/16 of the screenshot pixels, not 1/16 of total app memory or peak capture memory. Changes apply on the next freeze.
    * **Appearance → Theme**: Choose the system, light, or dark theme. Changes take effect immediately.
    * **Appearance → Freeze effect**: Light Realm Force (default) gently unfolds a silver-blue rim that refracts the preview along all four edges. The rim stays still without continuous redraws while the app is frozen. On resume, the static rim dissolves. Ice Blue highlights sweep from the corners to the middle of each edge, leaving a blue outline. Off shows only the plain blue outline. The app resumes before the preview fades, and clicks pass through during the fade. Minimized windows skip animations.
    * **Appearance → Playback**: Choose “Follow Windows” (default) or “Always play”. Follow Windows skips animations when Windows animations are off or during Remote Desktop sessions. Light Realm Force still shows the static refractive rim.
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

On Windows x64 with the .NET 10 SDK, run `dotnet run --project tests/WinTombstone.Checks.csproj -c Release -p:Platform=x64`. Append `-- --native --shell --render` to exercise the dedicated test process, check UI shutdown/reopening, and export WinUI and overlay previews to the temporary folder printed at startup. Run `-- --bench` separately for a 10-second idle sample after unloading the UI. To test a published UI, set `WINTOMBSTONE_TEST_SHELL` to its full executable path.

## Build

```powershell
dotnet build WinTombstone.csproj -c Release -p:Platform=x64
dotnet publish WinTombstone.csproj -c Release -r win-x64 --self-contained true -p:Platform=x64 -o .\publish_full
dotnet publish WinTombstone.csproj -c Release -r win-x64 --self-contained false -p:Platform=x64 -o .\publish_standard
```

Use separate empty output folders. Both variants bundle the Windows App SDK. The framework-dependent variant needs the x64 .NET 10 Desktop Runtime.

## 🙌 Acknowledgements

This project gained valuable inspiration and help during development:

* 💡 **Inspiration**: Thanks to the [Suspend-Process-GUI](https://github.com/TomIsFat/Suspend-Process-GUI) project for providing the core idea.
* 🤖 **Assistance**: Thanks to **Gemini 3 Pro** for providing powerful support in architectural design and code optimization.

---
Copyright © 2025 WinTombstone Developers.
