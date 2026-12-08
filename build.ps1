# 构建 QCE 一键启动器
# 用法: powershell -ExecutionPolicy Bypass -File build.ps1 -FrameworkZip <NapCat-Framework-QCE-vX.zip>
# 依赖: Windows 自带的 .NET Framework 4.x csc.exe，无需安装其他东西
param(
    [Parameter(Mandatory = $true)][string]$FrameworkZip,
    [string]$Version = "6.4.3"
)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$build = Join-Path $root 'build'
$out = Join-Path $root 'release'
New-Item -ItemType Directory -Force $build, $out | Out-Null

# 1. 从官方 Framework 包生成干净的 runtime.zip（重新压缩，确保不含任何本机配置/日志）
$stage = Join-Path $build 'runtime'
if (Test-Path $stage) { Remove-Item -Recurse -Force $stage }
Expand-Archive -LiteralPath $FrameworkZip -DestinationPath $stage
foreach ($junk in 'logs', 'config\qq_path.txt', 'config\webui.json') {
    $p = Join-Path $stage $junk
    if (Test-Path $p) { Remove-Item -Recurse -Force $p }
}
Get-ChildItem (Join-Path $stage 'config') -Filter '*_[0-9]*.json' -ErrorAction SilentlyContinue | Remove-Item -Force
$runtimeZip = Join-Path $build 'runtime.zip'
if (Test-Path $runtimeZip) { Remove-Item -Force $runtimeZip }
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
# 手动写入，保证条目路径使用标准的 '/' 分隔符
$zip = [System.IO.Compression.ZipFile]::Open($runtimeZip, [System.IO.Compression.ZipArchiveMode]::Create)
try {
    $base = (Resolve-Path $stage).Path.TrimEnd('\') + '\'
    Get-ChildItem -LiteralPath $stage -Recurse -File | ForEach-Object {
        $name = $_.FullName.Substring($base.Length).Replace('\', '/')
        [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $_.FullName, $name, [System.IO.Compression.CompressionLevel]::Optimal)
    }
} finally { $zip.Dispose() }

# 2. 编译
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$fx = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$exe = Join-Path $out "QCE-Launcher-v$Version.exe"
$cscArgs = @(
    '/nologo', '/target:winexe', '/optimize+', '/platform:anycpu', '/codepage:65001',
    "/out:$exe",
    "/win32manifest:$(Join-Path $root 'src\app.manifest')",
    "/resource:$runtimeZip,runtime.zip",
    "/r:$fx\System.IO.Compression.dll",
    "/r:$fx\System.IO.Compression.FileSystem.dll",
    "/r:$fx\System.Web.Extensions.dll",
    '/r:System.Windows.Forms.dll', '/r:System.Drawing.dll'
)
$icon = Join-Path $root 'src\app.ico'
if (Test-Path $icon) { $cscArgs += "/win32icon:$icon" }
$cscArgs += (Join-Path $root 'src\Launcher.cs')
& $csc @cscArgs
if ($LASTEXITCODE -ne 0) { throw "csc failed ($LASTEXITCODE)" }
Get-Item $exe | Select-Object Name, @{n = 'SizeMB'; e = { [math]::Round($_.Length / 1MB, 1) } }
