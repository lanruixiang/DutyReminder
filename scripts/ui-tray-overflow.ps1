param([string]$OutFile, [string]$IconName = "值日提醒助手", [int]$ChevronX = 1600, [int]$ChevronY = 1170)

$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Windows.Forms, System.Drawing
Add-Type -Namespace Win32 -Name Mouse3 -MemberDefinition @'
[DllImport("user32.dll")] public static extern bool SetCursorPos(int X, int Y);
[DllImport("user32.dll")] public static extern void mouse_event(uint dwFlags, uint dx, uint dy, uint dwData, int dwExtraInfo);
[DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr value);
'@
[void][Win32.Mouse3]::SetProcessDpiAwarenessContext([IntPtr]::new(-4))

function Click([int]$x, [int]$y, [bool]$right) {
    [void][Win32.Mouse3]::SetCursorPos($x, $y)
    Start-Sleep -Milliseconds 350
    if ($right) {
        [Win32.Mouse3]::mouse_event(0x0008, 0, 0, 0, 0)
        Start-Sleep -Milliseconds 120
        [Win32.Mouse3]::mouse_event(0x0010, 0, 0, 0, 0)
    }
    else {
        [Win32.Mouse3]::mouse_event(0x0002, 0, 0, 0, 0)
        Start-Sleep -Milliseconds 120
        [Win32.Mouse3]::mouse_event(0x0004, 0, 0, 0, 0)
    }
}

# 1) 展开隐藏图标
Click $ChevronX $ChevronY $false
Start-Sleep -Milliseconds 900

$root = [System.Windows.Automation.AutomationElement]::RootElement
$cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $IconName)
$el = $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
if ($null -eq $el) {
    Write-Host "icon not found after opening overflow"
    exit 3
}

$rect = $el.Current.BoundingRectangle
$x = [int]($rect.Left + $rect.Width / 2)
$y = [int]($rect.Top + $rect.Height / 2)
Write-Host ("icon at {0},{1} ({2}x{3})" -f $x, $y, $rect.Width, $rect.Height)

# 2) 右键打开托盘菜单
Click $x $y $true
Start-Sleep -Milliseconds 1000

if ($OutFile) {
    $screen = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
    $bmp = New-Object System.Drawing.Bitmap $screen.Width, $screen.Height
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.CopyFromScreen($screen.Location, [System.Drawing.Point]::Empty, $screen.Size)
    $bmp.Save($OutFile, [System.Drawing.Imaging.ImageFormat]::Png)
    $g.Dispose(); $bmp.Dispose()
    Write-Host "saved $OutFile"
}
