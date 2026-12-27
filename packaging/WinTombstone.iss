[Setup]
AppId=enterhalf.WinTombstone
AppName=WinTombstone
AppVersion={#AppVersion}
AppVerName=WinTombstone {#AppVersion} ({#Flavor})
AppPublisher=enterhalf
AppPublisherURL=https://github.com/enterhalf/WinTombstone
VersionInfoVersion={#AppVersion}
SetupIconFile=..\app.ico
DefaultDirName={autopf}\WinTombstone
UninstallDisplayIcon={app}\WinTombstone.exe
PrivilegesRequired=admin
ArchitecturesAllowed=x64os
ArchitecturesInstallIn64BitMode=x64os
MinVersion=10.0.19041
WizardStyle=modern
Compression=lzma2
SolidCompression=yes
; 必须由托盘正常恢复冻结的窗口，不能让安装器代为关闭或重启宿主。
AppMutex=Local\WinTombstone.Main
CloseApplications=no
RestartApplications=no

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "zh"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"

[Messages]
en.SetupAppRunningError=In the %1 tray menu, select Unfreeze All, then Exit. Click OK to continue.
zh.SetupAppRunningError=请在 %1 托盘菜单中选择“全部解冻”，确认恢复后选择“退出”，再单击“确定”继续。
en.UninstallAppRunningError=In the %1 tray menu, select Unfreeze All, then Exit. Click OK to continue.
zh.UninstallAppRunningError=请在 %1 托盘菜单中选择“全部解冻”，确认恢复后选择“退出”，再单击“确定”继续。

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked

[Files]
Source: "{#Payload}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs

[Icons]
Name: "{autoprograms}\WinTombstone"; Filename: "{app}\WinTombstone.exe"
Name: "{autodesktop}\WinTombstone"; Filename: "{app}\WinTombstone.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\WinTombstone.exe"; Description: "{cm:LaunchProgram,WinTombstone}"; Flags: postinstall nowait skipifsilent shellexec

#if Flavor == "Lite"
[CustomMessages]
en.Runtime=WinTombstone Lite requires .NET 10 Desktop Runtime (x64). Setup could not find it. Download the installer from Microsoft now?%n%nRun the downloaded installer before starting WinTombstone. Choose No to install the runtime later.
zh.Runtime=未检测到 WinTombstone Lite 所需的 .NET 10 桌面运行时 (x64)。现在从微软下载安装程序吗？%n%n请在启动 WinTombstone 前运行下载的安装程序。选择“否”可稍后自行安装。
en.Mixed=This folder contains a bundled runtime. Uninstall Full first or choose a clean folder. Your settings.json will be preserved on uninstall.
zh.Mixed=此目录已包含独立运行时。请先卸载 Full 版或选择其他空目录。卸载时会保留 settings.json。

[Code]
function HasDesktopRuntime: Boolean;
var
  Versions: TArrayOfString;
  I: Integer;
begin
  { x64 运行时的注册信息也在 32 位注册表视图中。 }
  Result := False;
  if RegGetValueNames(HKLM32, 'SOFTWARE\dotnet\Setup\InstalledVersions\x64\sharedfx\Microsoft.WindowsDesktop.App', Versions) then
    for I := 0 to GetArrayLength(Versions) - 1 do
      if (Pos('10.0.', Versions[I]) = 1) and (Pos('-', Versions[I]) = 0) then begin
        Result := True;
        Exit;
      end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Code: Integer;
begin
  if FileExists(ExpandConstant('{app}\hostfxr.dll')) or FileExists(ExpandConstant('{app}\Shell\hostfxr.dll')) then begin
    Result := CustomMessage('Mixed');
    Exit;
  end;
  if not WizardSilent and not HasDesktopRuntime then
    if MsgBox(CustomMessage('Runtime'), mbConfirmation, MB_YESNO) = IDYES then
      ShellExecAsOriginalUser('open', 'https://aka.ms/dotnet/10.0/windowsdesktop-runtime-win-x64.exe', '', '', SW_SHOWNORMAL, ewNoWait, Code);
end;
#endif
