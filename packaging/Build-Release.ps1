#requires -Version 7.0
param([Parameter(Mandatory)][string]$Tag)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
# 标签可以包含斜杠等字符。仅把合法的数字版本传给 MSBuild 和安装器，不用标签拼接路径。
$version = '0.0.0'
if ($Tag -match '^v?([0-9]{1,4})\.([0-9]{1,4})(?:\.([0-9]{1,4}))?(?:[-+].+)?$') {
    $version = '{0}.{1}.{2}' -f [int]$Matches[1], [int]$Matches[2], [int]$Matches[3]
}
$work = Join-Path $root "obj\packages\$([guid]::NewGuid().ToString('N'))"
$assets = (New-Item -ItemType Directory -Path "$work\assets").FullName

# 固定编译器和中英文语言文件，不向开发机安装工具，也不依赖托管镜像的预装版本。
$compiler = "$work\iscc.zip"
Invoke-WebRequest 'https://api.nuget.org/v3-flatcontainer/tools.innosetup/7.1.1/tools.innosetup.7.1.1.nupkg' -OutFile $compiler
if ((Get-FileHash $compiler).Hash -ne '116CC1548C861F2F9BB9AEF9B3017ED834E49804B6435853A8B6BA2E8F76BA67') {
    throw 'Inno Setup compiler checksum mismatch.'
}
Expand-Archive -LiteralPath $compiler -DestinationPath "$work\inno"

foreach ($flavor in 'Lite', 'Full') {
    $full = $flavor -eq 'Full'
    $stage = Join-Path $work $flavor
    dotnet publish "$root\WinTombstone.csproj" -c Release -r win-x64 -p:Platform=x64 `
        --self-contained $full.ToString().ToLowerInvariant() "-p:Version=$version" -p:DebugType=None -o $stage --nologo
    if ($LASTEXITCODE) { throw "Publish failed: $flavor" }

    # 只从本次发布的干净目录制作两种包。不能把用户配置或上个版本的运行时一起带进来。
    if (Get-ChildItem -LiteralPath $stage -Recurse -File -Filter 'settings.json*') { throw 'Unexpected user settings.' }
    foreach ($file in 'WinTombstone.exe', 'WinTombstone.dll', 'WinTombstone.runtimeconfig.json',
        'Shell\WinTombstone.Shell.exe', 'Shell\WinTombstone.Shell.dll', 'Shell\WinTombstone.Shell.pri',
        'Shell\App.xbf', 'Shell\MainWindow.xbf', 'Shell\AppCard.xbf', 'Shell\Assets\Peak.svg',
        'Shell\app.ico', 'Shell\Microsoft.ui.xaml.dll', 'Shell\Microsoft.WindowsAppRuntime.dll') {
        if (!(Test-Path -LiteralPath "$stage\$file" -PathType Leaf)) { throw "Missing $flavor file: $file" }
    }
    foreach ($runtime in 'hostfxr.dll', 'coreclr.dll', 'System.Windows.Forms.dll', 'Shell\hostfxr.dll', 'Shell\coreclr.dll') {
        if ((Test-Path -LiteralPath "$stage\$runtime") -ne $full) { throw "Wrong $flavor runtime: $runtime" }
    }

    $prefix = 'WinTombstone-win-x64'
    $zip = "$assets\$prefix-Portable-$flavor.zip"
    [IO.Compression.ZipFile]::CreateFromDirectory($stage, $zip)
    $setup = "$prefix-Setup-$flavor"
    & "$work\inno\tools\ISCC.exe" --quiet "--output-dir=$assets" "--output-filename=$setup" `
        "--define=Payload=$stage" "--define=Flavor=$flavor" "--define=AppVersion=$version" "$PSScriptRoot\WinTombstone.iss"
    if ($LASTEXITCODE -or !(Test-Path -LiteralPath "$assets\$setup.exe")) { throw "Installer failed: $flavor" }
}

Get-ChildItem -LiteralPath $assets -File | Sort-Object Name | ForEach-Object {
    '{0}  {1}' -f (Get-FileHash -LiteralPath $_.FullName).Hash.ToLowerInvariant(), $_.Name
} | Set-Content -LiteralPath "$assets\SHA256SUMS.txt" -Encoding ascii
Write-Host "Release assets: $assets"
if ($env:GITHUB_OUTPUT) { "assets=$assets" >> $env:GITHUB_OUTPUT }
