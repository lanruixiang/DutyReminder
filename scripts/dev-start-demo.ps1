# 启动带演示数据的应用，并逐页截图，用于检查 UI 配色
$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

Get-Process DutyReminder -ErrorAction SilentlyContinue | Stop-Process -Force
$dataDir = Join-Path $env:TEMP 'DR-ui'
if (Test-Path $dataDir) { Remove-Item $dataDir -Recurse -Force }
$env:DUTYREMINDER_DATA_DIR = $dataDir

Push-Location C:\Users\lanru\Desktop\DutyBell
& dotnet run --project tools\DutyReminder.SeedDemo -c Debug -- (Join-Path $dataDir 'data.json') 2>&1 | Select-Object -Last 3
Pop-Location

$exe = "C:\Users\lanru\Desktop\DutyBell\src\DutyReminder.App\bin\Debug\net10.0-windows\DutyReminder.exe"
if (-not (Test-Path $exe)) { throw "找不到 exe：$exe" }
$proc = Start-Process -FilePath $exe -WorkingDirectory (Split-Path $exe) -PassThru
Write-Host ("已启动 PID {0}，数据目录 {1}" -f $proc.Id, $env:DUTYREMINDER_DATA_DIR)
Start-Sleep -Seconds 12
