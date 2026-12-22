# 编译 BatteryWatch
#
# 不需要安装 .NET SDK / Visual Studio —— 直接用 Windows 自带的 .NET Framework 4.x 编译器。
# 用法：
#   powershell -ExecutionPolicy Bypass -File build.ps1
#   powershell -ExecutionPolicy Bypass -File build.ps1 -OutDir D:\portable\BatteryWatch
#
# 产物：<OutDir>\BatteryWatch.exe（单文件，复制走即可运行）

param(
    [string]$OutDir = (Join-Path $PSScriptRoot 'bin')
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot

$cscCandidates = @(
    (Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'),
    (Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe')
)
$csc = $cscCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $csc) {
    throw '找不到 csc.exe，请确认已安装 .NET Framework 4.x。'
}

New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

$sources = Get-ChildItem (Join-Path $root 'src') -Filter *.cs | ForEach-Object { $_.FullName }
$icon = Join-Path $root 'assets\app.ico'
$exe = Join-Path $OutDir 'BatteryWatch.exe'

$cscArgs = @(
    '/nologo',
    '/target:winexe',
    '/platform:anycpu',
    '/optimize+',
    '/warn:4',
    "/out:$exe",
    "/win32icon:$icon",
    '/r:System.dll',
    '/r:System.Drawing.dll',
    '/r:System.Windows.Forms.dll',
    '/r:System.Management.dll'
) + $sources

Write-Host "编译 $($sources.Count) 个源文件 -> $exe"
& $csc $cscArgs
if ($LASTEXITCODE -ne 0) { throw "编译失败，退出码 $LASTEXITCODE" }

$info = Get-Item $exe
Write-Host ("完成：{0}  ({1:N1} KB)" -f $info.FullName, ($info.Length / 1KB))
Write-Host '提示：exe 与 settings.ini、Data 目录同级即为便携模式；放到不可写目录（如 Program Files）时会自动改用 %LOCALAPPDATA%\BatteryWatch。'
