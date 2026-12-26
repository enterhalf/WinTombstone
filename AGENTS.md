# AGENTS.md

## Project Overview

**WinTombstone (Win墓碑)** is a Windows performance optimization tool built with .NET 10, a Windows Forms tray host and an on-demand WinUI 3 interface. It suspends (freezes) background processes to save system resources and replaces their windows with "tombstone" overlay windows that can be clicked to instantly restore.

## Tech Stack

- **Language**: C# (.NET 10)
- **UI Framework**: WinUI 3 for management and settings; Windows Forms for tray and overlays
- **Target**: `net10.0-windows10.0.19041.0`, x64 only
- **Dependencies**: `Microsoft.WindowsAppSDK.WinUI` and `Microsoft.WindowsAppSDK.Runtime` (Shell only)
- **Native Interop**: Heavy use of Win32 P/Invoke (`kernel32.dll`, `user32.dll`, `ntdll.dll`, `advapi32.dll`)
- **Privileges**: Requires administrator rights (`SeDebugPrivilege`)

## Project Structure

```
WinTombstone/
├── Program.cs                  # Entry point, global error handling
├── TrayHost.cs                 # Hidden message loop, tray, hotkeys, commands and timer
├── ShellConnection.cs          # Private stdin/stdout pipes to one UI process
├── ShellProtocol.cs            # Shared preferences, commands and state snapshots
├── Shell/                      # Unpackaged WinUI 3, virtualized app cards and settings
├── CoreManager.cs              # Core business logic: freeze/unfreeze, settings I/O, overlay management
├── Models.cs                   # Data models: AppSettings, TargetApp (INotifyPropertyChanged)
├── NativeHelper.cs             # All Win32 P/Invoke declarations and native helper methods
├── OverlayForm.cs / .Designer.cs # Tombstone overlay window and mouse gestures
├── WindowCover.cs / PreviewImage.cs # Screenshot preparation and restoration
├── OverlayBadges.cs            # App identities and auto-freeze hit testing
├── OverlayMotion.cs / FrostRim.cs # Edge highlights and fade on the existing overlay, no job ownership
├── FreezeRegistry.cs           # Jobs, window ownership and recovery
├── ProcessCatalog.cs           # Process identity, child and linked app discovery
├── SettingsStore.cs            # Validated settings and atomic writes
├── tests/                      # Simulated, probe, shell, rendering and idle checks
├── Localization.cs             # i18n (CN/EN) string resources
├── WinTombstone.csproj         # Project file
├── app.manifest                # UAC admin manifest
├── app.ico                     # Application icon
└── settings.json               # Runtime user settings (gitignored)
```

## Key Architecture

### Process Freezing Mechanism
- Uses **Windows Job Objects** (`CreateJobObjectW` + `SetInformationJobObject` with `JobObjectFreezeInformation`) to freeze processes — NOT `NtSuspendProcess`/`NtResumeProcess`.
- `FreezeRegistry` tracks jobs by PID and creation time, shared across owners. Only the final release resumes a job. Failed resumes retain recovery ownership.
- Child processes are automatically discovered via `CreateToolhelp32Snapshot` process tree traversal.

### Overlay System
- When a process is frozen, its visible windows are hidden (`SW_HIDE`) and replaced with `OverlayForm` instances.
- Overlays display a screenshot of the original window (via `PrintWindow`), a 2 DIP blue border and a single-click snowflake/label for auto-freeze. The bottom right shows the app icon and name beside the toggle. The optional Gaussian preview also shows the identity at the top left and stores roughly 1/16 of the original pixels.
- Overlays support drag-to-move and click-to-unfreeze.

### Host and shell lifecycle
- Only the host owns jobs, hotkeys, settings and timers. Closing or minimizing the shell must release the UI process without releasing any job. The shell consumes snapshots and sends commands by executable path, not row index.
- `TrayHost` calls `CoreManager.TickAsync` every second while monitoring and every 15 seconds when only cached jobs remain. With no work, the timer stops. `BackgroundObservation` and the final foreground check guard automatic freezes.
- `OverlayMotion` paints directly on the cover after commit and fades the same click-through surface only after resume. Never open separate status windows or let a transition gate a freeze or resume. Release timers when idle.

### Settings Persistence
- `settings.json` in the app directory, serialized via `System.Text.Json`.
- Debounced saves (500ms delay) with atomic write (temp file + rename).
- `TargetApp` implements `INotifyPropertyChanged` to notify the host and the overlays. Only preference drafts, never whole sessions, are returned by the shell.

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

Build output: `bin\x64\Release\net10.0-windows10.0.19041.0\`. Keep the `Shell` subdirectory beside the host. Use separate output folders for each publish variant.

```powershell
dotnet run --project tests/WinTombstone.Checks.csproj -c Release -p:Platform=x64 -- --native --shell --render
dotnet run --project tests/WinTombstone.Checks.csproj -c Release -p:Platform=x64 -- --bench
```

## Coding Conventions

- Namespace: `WinTombstone` (all files)
- No third-party UI libraries — Windows Forms host and Microsoft WinUI 3 shell
- Win32 interop centralized in `NativeHelper.cs`
- Chinese comments throughout codebase (primary language is Chinese)
- UI strings go through `Localization.cs` dictionary (CN/EN)
- Settings model uses `[JsonIgnore]` for runtime-only properties with separate serialized properties (e.g., `Whitelist` vs `WhitelistSerialized`)
- Thread safety: marshal commands to the host via `BeginInvoke`; deliver snapshots via the shell dispatcher queue.

## System Blacklist (hardcoded)

See `CoreManager.SystemBlacklist` for the complete list, including `wintombstone.shell.exe`. Protected processes include: `explorer.exe`, `taskmgr.exe`, `wintombstone.exe`, `searchui.exe`, `searchapp.exe`, `shellexperiencehost.exe`, `lockapp.exe`
