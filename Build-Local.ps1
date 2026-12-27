# 日常测试只更新这一个目录。分发包使用独立的发布命令。
$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'WinTombstone.csproj'
$output = Join-Path $PSScriptRoot 'publish_rim'

if (Get-Process -Name WinTombstone, WinTombstone.Shell -ErrorAction SilentlyContinue) {
    throw '请先全部解冻并从托盘退出 WinTombstone，再重新运行本脚本。'
}
foreach ($runtime in 'hostfxr.dll', 'Shell\hostfxr.dll') {
    if (Test-Path -LiteralPath (Join-Path $output $runtime)) {
        throw '测试目录中存在自包含运行时，请检查目录，不能混用两种发布方式。'
    }
}

# 增量发布，不清空目录，保留用户的 settings.json。
dotnet publish $project -c Release -r win-x64 --self-contained false -p:Platform=x64 -o $output --nologo
if ($LASTEXITCODE -ne 0) { throw "发布失败（退出码 $LASTEXITCODE）。" }

foreach ($file in 'WinTombstone.exe', 'Shell\WinTombstone.Shell.exe', 'Shell\WinTombstone.Shell.pri', 'Shell\MainWindow.xbf', 'Shell\AppCard.xbf') {
    if (-not (Test-Path -LiteralPath (Join-Path $output $file) -PathType Leaf)) {
        throw "发布不完整，缺少 $file。"
    }
}
Write-Host "测试入口：$(Join-Path $output 'WinTombstone.exe')"
