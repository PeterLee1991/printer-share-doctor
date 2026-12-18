<#
.SYNOPSIS
    构建 PrinterShareDoctor 图形版与命令行版。
.DESCRIPTION
    使用 Windows 自带的 .NET Framework 4.x csc.exe 编译，不依赖 NuGet 或联网。
    输出 dist\PrinterShareDoctor.exe、dist\PrinterShareDoctor-cli.exe 以及发布压缩包。
#>
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location -LiteralPath $root

$cscCandidates = @(
    (Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'),
    (Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe')
)
$csc = $cscCandidates | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
if (-not $csc) {
    throw '未找到 .NET Framework 4.x 的 csc.exe。请安装 .NET Framework 4.8 后重试。'
}

$sources = @(
    'src\Models.cs', 'src\Infra.cs', 'src\BackupManager.cs', 'src\Printers.cs', 'src\PrinterListView.cs',
    'src\Checks.cs', 'src\ChecksPrint.cs', 'src\Advanced.cs', 'src\Engine.cs', 'src\Catalog.cs',
    'src\ReportBuilder.cs', 'src\SelfTests.cs', 'src\UiKit.cs',
    'src\MainForm.cs', 'src\MainFormPages.cs', 'src\Program.cs'
)
$references = @(
    'System.dll', 'System.Core.dll', 'System.Drawing.dll',
    'System.Windows.Forms.dll', 'System.ServiceProcess.dll'
)
foreach ($s in $sources) {
    if (-not (Test-Path -LiteralPath $s)) { throw "缺少源文件: $s" }
}

New-Item -ItemType Directory -Force -Path 'dist' | Out-Null
New-Item -ItemType Directory -Force -Path 'build' | Out-Null
$common = @('/nologo', '/langversion:5', '/codepage:65001', '/optimize+', '/win32icon:assets\app.ico', '/win32manifest:src\app.manifest')
$refArgs = $references | ForEach-Object { '/r:' + $_ }

$targets = @(
    @{ Name = 'PrinterShareDoctor.exe'; Target = 'winexe' },
    @{ Name = 'PrinterShareDoctor-cli.exe'; Target = 'exe' }
)
foreach ($t in $targets) {
    $out = Join-Path 'dist' $t.Name
    $args = @($common) + @('/target:' + $t.Target) + @('/out:' + $out) + $refArgs + $sources
    & $csc @args
    if ($LASTEXITCODE -ne 0) { throw "编译失败: $out" }
    Write-Host ("已生成 {0} ({1:N0} bytes)" -f $out, (Get-Item -LiteralPath $out).Length)
}

foreach ($doc in @('README.md', 'REVERSE_ENGINEERING.md')) {
    if (-not (Test-Path -LiteralPath $doc)) { throw "缺少 $doc。" }
    Copy-Item -LiteralPath $doc -Destination (Join-Path 'dist' $doc) -Force
}

# 使用命令行版运行内置自检，避免图形版异步退出。
$env:PRINTER_SHARE_DOCTOR_HOME = (Join-Path $root 'build\selftest-data')
& '.\dist\PrinterShareDoctor-cli.exe' --self-test | Out-Host
if ($LASTEXITCODE -ne 0) { throw '内置自检未通过。' }

# 组装发布目录后压缩，保留 assets 子目录供 README 引用截图。
$stage = Join-Path $root 'build\package'
if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
New-Item -ItemType Directory -Force -Path $stage | Out-Null
New-Item -ItemType Directory -Force -Path (Join-Path $stage 'assets') | Out-Null
Copy-Item -LiteralPath 'dist\PrinterShareDoctor.exe' -Destination $stage -Force
Copy-Item -LiteralPath 'dist\PrinterShareDoctor-cli.exe' -Destination $stage -Force
Copy-Item -LiteralPath 'README.md' -Destination $stage -Force
Copy-Item -LiteralPath 'REVERSE_ENGINEERING.md' -Destination $stage -Force
foreach ($shot in @('screenshot-dashboard.png', 'screenshot-codes.png')) {
    $src = Join-Path 'assets' $shot
    if (Test-Path -LiteralPath $src) { Copy-Item -LiteralPath $src -Destination (Join-Path $stage 'assets') -Force }
}

$zip = Join-Path 'dist' 'PrinterShareDoctor-1.1.0.zip'
if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip -Force }
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip -Force
Write-Host ("已生成发布包 {0} ({1:N0} bytes)" -f $zip, (Get-Item -LiteralPath $zip).Length)