# AGENTS.md

## Project Overview

**WinTombstone (Win墓碑)** is a Windows performance optimization tool built with .NET 10 / Windows Forms. It suspends (freezes) background processes to save system resources and replaces their windows with "tombstone" overlay windows that can be clicked to instantly restore.

## Tech Stack

- **Language**: C# (.NET 10)
- **UI Framework**: Windows Forms
- **Target**: `net10.0-windows`, x64 only
- **Dependencies**: `System.Management` (NuGet)
- **Native Interop**: Heavy use of Win32 P/Invoke (`kernel32.dll`, `user32.dll`, `ntdll.dll`, `advapi32.dll`)
- **Privileges**: Requires administrator rights (`SeDebugPrivilege`)

## Project Structure

```
WinTombstone/
├── Program.cs                  # Entry point, global error handling
├── MainForm.cs / .Designer.cs  # Main UI with DataGridView, system tray, hotkey registration
├── CoreManager.cs              # Core business logic: freeze/unfreeze, settings I/O, overlay management
├── Models.cs                   # Data models: AppSettings, TargetApp (INotifyPropertyChanged)
├── NativeHelper.cs             # All Win32 P/Invoke declarations and native helper methods
├── OverlayForm.cs / .Designer.cs # Tombstone overlay window (screenshot + snowflake icon)
├── SettingsForm.cs / .Designer.cs # Settings dialog (hotkey, blacklist, linked apps, language)
├── Localization.cs             # i18n (CN/EN) string resources
├── WinTombstone.csproj         # Project file
├── app.manifest                # UAC admin manifest
├── app.ico                     # Application icon
└── settings.json               # Runtime user settings (gitignored)
```

## Key Architecture

### Process Freezing Mechanism
- Uses **Windows Job Objects** (`CreateJobObjectW` + `SetInformationJobObject` with `JobObjectFreezeInformation`) to freeze processes — NOT `NtSuspendProcess`/`NtResumeProcess` (those are declared but unused).
- Job handles are tracked in `CoreManager._frozenJobs` (PID → handle map).
- Child processes are automatically discovered via `CreateToolhelp32Snapshot` process tree traversal.

### Overlay System
- When a process is frozen, its visible windows are hidden (`SW_HIDE`) and replaced with `OverlayForm` instances.
- Overlays display a screenshot of the original window (via `PrintWindow`), a semi-transparent blue tint, and a snowflake icon for auto-freeze toggle.
- Overlays support drag-to-move and click-to-unfreeze.

### Auto-Freeze Timer
- `MainForm.timerCheck_Tick` runs on a timer, checking if background apps exceed their timeout.
- Foreground window is detected via `GetForegroundWindow` + `GetRealProcessPath`.
- A cooldown mechanism (`_ignoreTimerUntil`) prevents immediate re-freeze after manual operations.

### Settings Persistence
- `settings.json` in the app directory, serialized via `System.Text.Json`.
- Debounced saves (500ms delay) with atomic write (temp file + rename).
- `TargetApp` implements `INotifyPropertyChanged` for data-binding to `DataGridView`.

## Build Commands

```powershell
# Debug build
dotnet build WinTombstone.csproj -c Debug -p:Platform=x64

# Release build
dotnet build WinTombstone.csproj -c Release -p:Platform=x64

# Publish self-contained (no .NET runtime needed) (Recommend)
dotnet publish WinTombstone.csproj -c Release -r win-x64 --self-contained true -p:Platform=x64 -o .\publish_full

# Publish framework-dependent (requires .NET 10 runtime)
dotnet publish WinTombstone.csproj -c Release -r win-x64 --self-contained false -p:Platform=x64 -o .\publish_standard
```

Build output: `bin\Release\net10.0-windows\win-x64\`

## Coding Conventions

- Namespace: `WinTombstone` (all files)
- No external UI libraries — pure Windows Forms
- Win32 interop centralized in `NativeHelper.cs`
- Chinese comments throughout codebase (primary language is Chinese)
- UI strings go through `Localization.cs` dictionary (CN/EN)
- Settings model uses `[JsonIgnore]` for runtime-only properties with separate serialized properties (e.g., `Whitelist` vs `WhitelistSerialized`)
- Thread safety: UI updates marshaled via `SynchronizationContext.Send`; `BeginInvoke` for event callbacks

## System Blacklist (hardcoded)

These processes cannot be frozen: `explorer.exe`, `taskmgr.exe`, `wintombstone.exe`, `searchui.exe`, `searchapp.exe`, `shellexperiencehost.exe`, `lockapp.exe`
