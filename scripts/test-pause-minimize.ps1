param([string]$Mode = "pause")

$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$root = "C:\Users\lanru\Desktop\DutyBell"
$dataDir = Join-Path $env:TEMP ("DR-" + $Mode)
$exe = Join-Path $root "src\DutyReminder.App\bin\Debug\net10.0-windows\DutyReminder.exe"

Get-Process DutyReminder -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 500

& dotnet run --project (Join-Path $root "tools\DutyReminder.SeedDemo") -- (Join-Path $dataDir "data.json") | Out-Null

$path = Join-Path $dataDir "data.json"
$json = ([System.IO.File]::ReadAllText($path, [System.Text.UTF8Encoding]::new($false))) | ConvertFrom-Json
$start = (Get-Date).AddSeconds(60)
$end = $start.AddMinutes(3)
$json.periods[0].start = $start.ToString("HH:mm:00")
$json.periods[0].end = $end.ToString("HH:mm:00")
$json.periods[1].isEnabled = $false
$json.periods[2].isEnabled = $false
$json.dateOverrides = @()
if ($Mode -eq "pause") {
    $json.settings.remindersPaused = $true
}
[System.IO.File]::WriteAllText($path, ($json | ConvertTo-Json -Depth 20), [System.Text.UTF8Encoding]::new($false))
Write-Host ("period {0} - {1}, mode={2}, paused={3}" -f $start.ToString("HH:mm"), $end.ToString("HH:mm"), $Mode, $json.settings.remindersPaused)

$env:DUTYREMINDER_DATA_DIR = $dataDir
Start-Process -FilePath $exe

Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Windows.Forms, System.Drawing
Add-Type -Namespace Win32 -Name Dpi3 -MemberDefinition '[DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr value);'
[void][Win32.Dpi3]::SetProcessDpiAwarenessContext([IntPtr]::new(-4))

function Get-AppWindowCount {
    $proc = Get-Process -Name DutyReminder -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($null -eq $proc) { return -1 }
    $rootEl = [System.Windows.Automation.AutomationElement]::RootElement
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ProcessIdProperty, $proc.Id)
    return ($rootEl.FindAll([System.Windows.Automation.TreeScope]::Children, $cond)).Count
}

function Save-Shot([string]$name) {
    $screen = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
    $bmp = New-Object System.Drawing.Bitmap $screen.Width, $screen.Height
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.CopyFromScreen($screen.Location, [System.Drawing.Point]::Empty, $screen.Size)
    $file = Join-Path $root ("shots\" + $name + ".png")
    $bmp.Save($file, [System.Drawing.Imaging.ImageFormat]::Png)
    $g.Dispose(); $bmp.Dispose()
    Write-Host "saved $file"
}

Start-Sleep -Seconds 15
Write-Host ("startup windows=" + (Get-AppWindowCount))

if ($Mode -eq "pause") {
    # 暂停已在数据中设置，等待整个时间段结束
    $wait = [int]([math]::Ceiling(($start - (Get-Date)).TotalSeconds)) + 25
    if ($wait -gt 0) { Start-Sleep -Seconds $wait }
    Write-Host ("during period windows=" + (Get-AppWindowCount))
    Save-Shot "pause-during-period"
    exit 0
}

if ($Mode -eq "minimize") {
    $wait = [int]([math]::Ceiling(($start - (Get-Date)).TotalSeconds)) + 12
    if ($wait -gt 0) { Start-Sleep -Seconds $wait }
    Write-Host ("at start windows=" + (Get-AppWindowCount))

    # 点击提醒窗口的最小化按钮
    $proc = Get-Process -Name DutyReminder | Select-Object -First 1
    $rootEl = [System.Windows.Automation.AutomationElement]::RootElement
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ProcessIdProperty, $proc.Id)
    $wins = $rootEl.FindAll([System.Windows.Automation.TreeScope]::Children, $cond)
    $target = $null
    foreach ($w in $wins) {
        $btnCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button)
        $buttons = $w.FindAll([System.Windows.Automation.TreeScope]::Descendants, $btnCond)
        foreach ($b in $buttons) {
            if ($b.Current.Name -eq "—" -or $b.Current.Name -eq "-" -or $b.Current.Name -like "最小*") { $target = $b; break }
        }
        if ($null -ne $target) { break }
    }

    if ($null -eq $target) {
        Write-Host "minimize button not found"
    }
    else {
        $p = $target.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern)
        $p.Invoke()
        Write-Host "minimize clicked"
    }

    Start-Sleep -Seconds 3
    Write-Host ("after minimize windows=" + (Get-AppWindowCount))
    Save-Shot "minimize-after"

    $wait2 = [int]([math]::Ceiling(($end - (Get-Date)).TotalSeconds)) + 15
    if ($wait2 -gt 0) { Start-Sleep -Seconds $wait2 }
    Write-Host ("after period end windows=" + (Get-AppWindowCount))
    Save-Shot "minimize-period-end"
    exit 0
}

Write-Host "unknown mode"
