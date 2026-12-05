$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$root = "C:\Users\lanru\Desktop\DutyBell"
$dataDir = Join-Path $env:TEMP "DR-trigger"

# 1) 生成演示数据
& dotnet run --project (Join-Path $root "tools\DutyReminder.SeedDemo") -- (Join-Path $dataDir "data.json") | Out-Null

# 2) 把「早晨」时间段临时改到 90 秒后开始，持续 2 分钟，并关闭周末跳过以便触发
$path = Join-Path $dataDir "data.json"
$text = [System.IO.File]::ReadAllText($path, [System.Text.UTF8Encoding]::new($false))
$json = $text | ConvertFrom-Json

$start = (Get-Date).AddSeconds(90)
$end = $start.AddMinutes(2)
$json.periods[0].start = $start.ToString("HH:mm:00")
$json.periods[0].end = $end.ToString("HH:mm:00")
$json.settings.skipWeekends = $false
$json.periods[1].isEnabled = $false
$json.periods[2].isEnabled = $false
$json.dateOverrides = @()

$out = $json | ConvertTo-Json -Depth 20
[System.IO.File]::WriteAllText($path, $out, [System.Text.UTF8Encoding]::new($false))
Write-Host ("period set: {0} - {1}" -f $start.ToString("HH:mm"), $end.ToString("HH:mm"))

# 3) 启动程序
$env:DUTYREMINDER_DATA_DIR = $dataDir
Start-Process -FilePath (Join-Path $root "src\DutyReminder.App\bin\Debug\net10.0-windows\DutyReminder.exe")

function Count-AppWindows {
    Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
    $proc = Get-Process -Name DutyReminder -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($null -eq $proc) { return -1 }
    $rootEl = [System.Windows.Automation.AutomationElement]::RootElement
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ProcessIdProperty, $proc.Id)
    return ($rootEl.FindAll([System.Windows.Automation.TreeScope]::Children, $cond)).Count
}

function Save-Shot([string]$name) {
    Add-Type -AssemblyName System.Windows.Forms, System.Drawing
    Add-Type -Namespace Win32 -Name Dpi2 -MemberDefinition '[DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr value);'
    [void][Win32.Dpi2]::SetProcessDpiAwarenessContext([IntPtr]::new(-4))
    $screen = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
    $bmp = New-Object System.Drawing.Bitmap $screen.Width, $screen.Height
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.CopyFromScreen($screen.Location, [System.Drawing.Point]::Empty, $screen.Size)
    $file = Join-Path $root ("shots\" + $name + ".png")
    $bmp.Save($file, [System.Drawing.Imaging.ImageFormat]::Png)
    $g.Dispose(); $bmp.Dispose()
    Write-Host "saved $file"
}

Start-Sleep -Seconds 20
Write-Host ("t+20s windows=" + (Count-AppWindows))
Save-Shot "trigger-0-before"

# 等待进入提醒时间段
$wait = [int]([math]::Ceiling(($start - (Get-Date)).TotalSeconds)) + 12
if ($wait -gt 0) { Start-Sleep -Seconds $wait }
Write-Host ("at start windows=" + (Count-AppWindows))
Save-Shot "trigger-1-start"

# 等待时间段结束
$wait2 = [int]([math]::Ceiling(($end - (Get-Date)).TotalSeconds)) + 15
if ($wait2 -gt 0) { Start-Sleep -Seconds $wait2 }
Write-Host ("at end windows=" + (Count-AppWindows))
Save-Shot "trigger-2-end"

Write-Host ("final windows=" + (Count-AppWindows))
