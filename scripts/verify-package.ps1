# 最终发布包验证脚本
# 1) 解压 dist\DutyReminder.zip 到干净的临时目录
# 2) 直接运行解压后的 DutyReminder.exe（使用隔离的数据目录）
# 3) 检查进程、主窗口、数据文件、日志
# 4) 通过主界面「退出程序」+ 确认对话框正常退出
# 5) 检查退出后数据文件与日志是否完整

param(
    [string]$Zip = "dist\DutyReminder.zip",
    [string]$Root = "$env:TEMP\DR-finalverify"
)

$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Windows.Forms, System.Drawing
Add-Type -Namespace Win32 -Name VerPkg -MemberDefinition @'
[DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr value);
'@
[void][Win32.VerPkg]::SetProcessDpiAwarenessContext([IntPtr]::new(-4))

function Save-Screen([string]$path) {
    $screen = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
    $bmp = New-Object System.Drawing.Bitmap $screen.Width, $screen.Height
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.CopyFromScreen($screen.Location, [System.Drawing.Point]::Empty, $screen.Size)
    $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    $g.Dispose(); $bmp.Dispose()
}

function Invoke-ByName([System.Windows.Automation.AutomationElement]$scope, [string]$name, [int]$timeoutMs = 8000) {
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $name)
    $walker = [System.Windows.Automation.TreeWalker]::ControlViewWalker
    $deadline = (Get-Date).AddMilliseconds($timeoutMs)
    while ((Get-Date) -lt $deadline) {
        $el = $scope.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
        if ($null -ne $el) {
            $current = $el
            for ($i = 0; $i -lt 8 -and $null -ne $current; $i++) {
                try {
                    $current.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
                    return $true
                } catch { }
                try {
                    $current.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
                    return $true
                } catch { }
                $current = $walker.GetParent($current)
            }
            return $false
        }
        Start-Sleep -Milliseconds 250
    }
    return $false
}

# 0) 准备干净目录
if (Test-Path $Root) { Remove-Item $Root -Recurse -Force }
New-Item -ItemType Directory -Path $Root | Out-Null
Expand-Archive -Path $Zip -DestinationPath $Root -Force
$appDir = Join-Path $Root "DutyReminder"
$exe = Join-Path $appDir "DutyReminder.exe"
Write-Host ("解压完成：{0}" -f $appDir)
Write-Host ("可执行文件大小：{0}" -f (Get-Item $exe).Length)

$dataDir = Join-Path $Root "data"
$env:DUTYREMINDER_DATA_DIR = $dataDir

# 1) 启动
$proc = Start-Process -FilePath $exe -WorkingDirectory $appDir -PassThru
Write-Host ("已启动，PID {0}" -f $proc.Id)
Start-Sleep -Seconds 14
$proc.Refresh()
Write-Host ("运行中：{0}" -f (-not $proc.HasExited))
if ($proc.HasExited) {
    $dump = Join-Path $env:TEMP "DutyReminder-startup-error.txt"
    if (Test-Path $dump) { Write-Host "启动错误："; Write-Host (Get-Content $dump -Raw) }
    exit 2
}
Write-Host ("主窗口标题：{0}" -f $proc.MainWindowTitle)

# 2) 数据文件
$dataFile = Join-Path $dataDir "data.json"
Write-Host ("data.json 存在：{0}" -f (Test-Path $dataFile))
if (Test-Path $dataFile) {
    # 数据文件为 UTF-8（无 BOM），必须以 UTF-8 读取，否则中文会被按 ANSI 解码而解析失败
    $raw = [System.IO.File]::ReadAllText($dataFile, [System.Text.Encoding]::UTF8)
    try {
        $json = $raw | ConvertFrom-Json
        Write-Host ("schemaVersion：{0}  人员：{1}  任务：{2}  时间段：{3}" -f $json.schemaVersion, $json.people.Count, $json.tasks.Count, $json.periods.Count)
        Write-Host ("第一个任务名称：{0}" -f $json.tasks[0].name)
    } catch {
        Write-Host ("data.json 解析失败：{0}" -f $_.Exception.Message)
    }
}

Save-Screen (Join-Path $Root "run.png")
Write-Host "已截图 run.png"

# 3) 资源文件与启动日志
Write-Host ("Assets\default.wav 存在：{0}" -f (Test-Path (Join-Path $appDir "Assets\default.wav")))
Write-Host ("Assets\app.ico 存在：{0}" -f (Test-Path (Join-Path $appDir "Assets\app.ico")))
Write-Host ("README.txt 存在：{0}" -f (Test-Path (Join-Path $appDir "README.txt")))

# 4) 主界面「退出程序」→ 确认对话框
$desktop = [System.Windows.Automation.AutomationElement]::RootElement
Write-Host ("点击主界面「退出程序」：{0}" -f (Invoke-ByName $desktop "退出程序"))
Start-Sleep -Milliseconds 1200
Save-Screen (Join-Path $Root "exit-dialog.png")

$clicked = Invoke-ByName $desktop "退出"
Write-Host ("确认对话框「退出」按钮：{0}" -f $clicked)

$deadline = (Get-Date).AddSeconds(15)
while ((Get-Date) -lt $deadline) {
    $proc.Refresh()
    if ($proc.HasExited) { break }
    Start-Sleep -Milliseconds 300
}
$proc.Refresh()
Write-Host ("退出后进程已结束：{0}" -f $proc.HasExited)

# 5) 退出后的数据与日志
Write-Host ("data.bak.json 存在：{0}" -f (Test-Path (Join-Path $dataDir "data.bak.json")))
$logDir = Join-Path $dataDir "logs"
if (Test-Path $logDir) {
    $log = Get-ChildItem $logDir -Filter *.log | Sort-Object LastWriteTime -Descending | Select-Object -First 1
    if ($log) {
        $lines = [System.IO.File]::ReadAllLines($log.FullName, [System.Text.Encoding]::UTF8)
        Write-Host ("日志文件：{0}（{1} 行）" -f $log.Name, $lines.Count)
        $lines | Select-Object -Last 8 | ForEach-Object { Write-Host ("  " + $_) }
    }
}

if (-not $proc.HasExited) { Stop-Process -Id $proc.Id -Force; Write-Host "进程未退出，已强制结束" }
