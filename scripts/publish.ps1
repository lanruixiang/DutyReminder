# 发布脚本：生成自包含（self-contained）win-x64 Release 版本，并打包成 ZIP。
# 用法：powershell -ExecutionPolicy Bypass -File scripts\publish.ps1
#       powershell -ExecutionPolicy Bypass -File scripts\publish.ps1 -Version 1.0.1
param(
    [string]$Configuration = "Release",
    [string]$Runtime = "win-x64",
    [string]$Version = "1.0.0",
    [switch]$SkipZip
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root "src\DutyReminder.App\DutyReminder.App.csproj"
$distRoot = Join-Path $root "dist"
$output = Join-Path $distRoot "DutyReminder"
# 正式发布包文件名带版本号，例如 DutyReminder_v1.0.0.zip
$zipPath = Join-Path $distRoot ("DutyReminder_v{0}.zip" -f $Version)

Write-Host "==> 清理旧的发布目录（仅限 dist\DutyReminder）"
if (Test-Path $output) {
    Remove-Item $output -Recurse -Force
}

New-Item -ItemType Directory -Force -Path $distRoot | Out-Null

Write-Host "==> 编译并发布 $Configuration / $Runtime / self-contained"
& dotnet publish $project -c $Configuration -r $Runtime --self-contained true -o $output -p:PublishReadyToRun=false -p:DebugType=none -p:GenerateDocumentationFile=false
if ($LASTEXITCODE -ne 0) { throw "dotnet publish 失败" }

# 清理调试符号，减小体积
Get-ChildItem $output -Filter *.pdb -ErrorAction SilentlyContinue | Remove-Item -Force

Write-Host "==> 检查关键文件"
$exe = Join-Path $output "DutyReminder.exe"
if (-not (Test-Path $exe)) { throw "缺少 DutyReminder.exe" }

$sound = Join-Path $output "Assets\default.wav"
if (-not (Test-Path $sound)) { throw "缺少 Assets\default.wav" }

Write-Host "==> 写入使用说明 README.txt"
$readmeSource = Join-Path $root "docs\README.txt"
if (Test-Path $readmeSource) {
    Copy-Item $readmeSource (Join-Path $output "README.txt") -Force
}
else {
    Write-Warning "未找到 docs\README.txt，跳过使用说明复制"
}

if (-not $SkipZip) {
    Write-Host "==> 生成 ZIP：$zipPath"
    if (Test-Path $zipPath) { Remove-Item $zipPath -Force }
    Compress-Archive -Path $output -DestinationPath $zipPath -CompressionLevel Optimal
    $size = [math]::Round((Get-Item $zipPath).Length / 1MB, 1)
    Write-Host ("==> 完成：{0}（{1} MB）" -f $zipPath, $size)
}

$count = (Get-ChildItem $output -Recurse -File | Measure-Object).Count
$total = [math]::Round(((Get-ChildItem $output -Recurse -File | Measure-Object -Property Length -Sum).Sum) / 1MB, 1)
Write-Host ("==> 发布目录：{0}（{1} 个文件，{2} MB）" -f $output, $count, $total)
