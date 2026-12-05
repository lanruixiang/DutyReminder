param([string]$OutFile, [string]$IconName = "值日提醒助手")

$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Windows.Forms, System.Drawing
Add-Type -Namespace Win32 -Name Mouse2 -MemberDefinition @'
[DllImport("user32.dll")] public static extern bool SetCursorPos(int X, int Y);
[DllImport("user32.dll")] public static extern void mouse_event(uint dwFlags, uint dx, uint dy, uint dwData, int dwExtraInfo);
[DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr value);
'@
[void][Win32.Mouse2]::SetProcessDpiAwarenessContext([IntPtr]::new(-4))

$root = [System.Windows.Automation.AutomationElement]::RootElement
$clsCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ClassNameProperty, "Shell_TrayWnd")
$taskbar = $root.FindFirst([System.Windows.Automation.TreeScope]::Children, $clsCond)
if ($null -eq $taskbar) { Write-Host "taskbar not found"; exit 2 }

$nameCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $IconName)
$el = $taskbar.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $nameCond)
if ($null -eq $el) {
    Write-Host "tray icon not found in taskbar"
    exit 3
}

$rect = $el.Current.BoundingRectangle
$x = [int]($rect.Left + $rect.Width / 2)
$y = [int]($rect.Top + $rect.Height / 2)
Write-Host ("tray icon at {0},{1} size {2}x{3}" -f $x, $y, $rect.Width, $rect.Height)

[void][Win32.Mouse2]::SetCursorPos($x, $y)
Start-Sleep -Milliseconds 400
[Win32.Mouse2]::mouse_event(0x0008, 0, 0, 0, 0)
Start-Sleep -Milliseconds 150
[Win32.Mouse2]::mouse_event(0x0010, 0, 0, 0, 0)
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
