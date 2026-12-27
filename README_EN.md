<h1 align="center">WinTombstone</h1>

<p align="center"><strong>Pause a game with a shortcut. Click its window to pick up where you left off.</strong></p>
<p align="center">
  <a href="https://github.com/enterhalf/WinTombstone/releases/latest">Latest release</a> ·
  <a href="#choose-a-download">Choose a download</a> ·
  <a href="https://github.com/enterhalf/WinTombstone/issues">Report an issue</a> ·
  <a href="README.md">简体中文</a>
</p>

![Press Ctrl + ~ to freeze a window. A silver-blue rim appears, then dissolves when you click to resume.](docs/images/en-demo.webp)

WinTombstone is a Windows tray utility that pauses background apps to cut unnecessary CPU and GPU activity. It leaves the last frame on your desktop as a movable preview. Click it to resume the app without opening a process manager.

Some games are difficult to pause with conventional suspend tools. The project maintainer has successfully frozen and resumed **Genshin Impact** on PC with WinTombstone. Compatibility can vary by game version and system configuration.

> Only the local process pauses. Online games may need to reconnect. Freezing does not save your progress or free all the app’s memory.

## Choose a download

Requires **64-bit Windows 10 version 2004 (build 19041) or later, including Windows 11**, and administrator privileges.

| Format | Full · .NET included | Lite · Shared .NET runtime |
| :--- | :--- | :--- |
| **Portable** · Extract and run | [Download ZIP](https://github.com/enterhalf/WinTombstone/releases/latest/download/WinTombstone-win-x64-Portable-Full.zip) | [Download ZIP](https://github.com/enterhalf/WinTombstone/releases/latest/download/WinTombstone-win-x64-Portable-Lite.zip) |
| **Installer** · Start menu entry and uninstaller | [Download setup](https://github.com/enterhalf/WinTombstone/releases/latest/download/WinTombstone-win-x64-Setup-Full.exe) | [Download setup](https://github.com/enterhalf/WinTombstone/releases/latest/download/WinTombstone-win-x64-Setup-Lite.exe) |

If in doubt, choose **Portable Full**. Extract the entire archive to its own folder, keep the `Shell` subfolder intact, and run `WinTombstone.exe` from the top level.

All four downloads include WinUI. Lite is smaller and requires the [.NET 10 Desktop Runtime (x64)](https://aka.ms/dotnet/10.0/windowsdesktop-runtime-win-x64.exe). If it’s missing, Lite Setup prompts you during installation. Portable Lite normally shows the .NET download prompt on launch. Run the downloaded runtime installer, then reopen WinTombstone.

## Freeze and resume

1. **Press <kbd>Ctrl</kbd> + <kbd>~</kbd>** with the app in front. On a US keyboard, use the key below Esc without Shift. WinTombstone adds the app to your list and tries to release the mouse if the game has confined it to the window.
2. **Leave the window where it is, or move it aside.** The default Light Realm Force effect spreads along the edges and settles into a still rim. Once frozen, drag the preview to move the window. If you picked the wrong app, click during the opening effect to cancel.
3. **Click the body of the preview.** The app resumes before the preview fades. Further clicks pass straight through to the original window during the fade.

To pause an app whenever you switch away, click the **snowflake or its label** in the lower-right corner. Auto-freeze waits until the app has spent **30 seconds** in the background by default. Set a separate delay of 1–86,400 seconds for each app.

## Manage your apps

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/en-dark.webp">
  <img src="docs/images/en-light.webp" alt="App list with filters, per-app delays, freeze controls and Unfreeze All" width="100%">
</picture>

- **Tray and app list.** Click the tray icon to add multiple apps, filter by state, or drag to reorder. Closing or minimizing the window unloads the interface without interrupting shortcuts or frozen sessions. To switch languages, open **设置 → 常规 → 语言 / Language** and select English.
- **Appearance.** Previews are sharp by default. Blurred previews retain about 1/16 of the original screenshot pixels, useful for large displays or many windows. Switch from Light Realm Force to Ice Blue or turn effects off.
- **Process groups.** Child processes are included by default. Link other executables by name to pause separate components, such as an emulator’s background process. Shared processes resume when the last app releases them. Add apps you never want to freeze to the blocklist.

## Exit, upgrade and recover

**Before upgrading, select Unfreeze All in the tray menu, check that your windows have returned, then select Exit.** For a portable upgrade, extract to a fresh folder and copy only `settings.json` from beside the old `WinTombstone.exe`. When switching from the Full installer to Lite, uninstall Full first to avoid mixing runtimes. Settings do not contain live sessions.

<details>
<summary>What if the preview is blank or the app doesn’t resume?</summary>

Minimized windows, slow captures and very large windows may show a placeholder. You can still click it to resume. If the app stays frozen, choose **Retry** in the app list or **Unfreeze All** in the tray menu. Don’t force-quit WinTombstone.

When reporting an issue, include your Windows and app versions, whether the freeze was manual or automatic, and steps to reproduce. The error log is at `%LOCALAPPDATA%\WinTombstone\errors.log`. Redact personal paths and other private details before sharing it.

</details>

<details>
<summary>Build and test from source</summary>

Install the .NET 10 SDK on Windows x64. Unfreeze all apps and exit from the tray, then run these commands from the repository root:

```powershell
.\Build-Local.ps1
dotnet run --project tests/WinTombstone.Checks.csproj -c Release -p:Platform=x64 -- --native --shell --render
```

Use `publish_rim\WinTombstone.exe` for local testing. Native tests freeze only their own probe process. The tray host owns freeze sessions through Windows Job Objects and starts the WinUI 3 interface on demand.

The [release workflow](.github/workflows/release.yml) builds both portable archives, both installers and SHA-256 checksums on tag pushes. To package locally without publishing to GitHub, run `./packaging/Build-Release.ps1 -Tag 3.0.0` in PowerShell 7. It uses a separate staging directory.

</details>
