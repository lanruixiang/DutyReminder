param(
    [string]$ProcessName = "DutyReminder",
    [string]$OutDir = "C:\Users\lanru\Desktop\DutyBell\shots"
)

$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Windows.Forms, System.Drawing
Add-Type -Namespace Win32 -Name Dpi -MemberDefinition '[DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr value);'
[void][Win32.Dpi]::SetProcessDpiAwarenessContext([IntPtr]::new(-4))

New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

$proc = Get-Process -Name $ProcessName | Select-Object -First 1
$root = [System.Windows.Automation.AutomationElement]::RootElement
$cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ProcessIdProperty, $proc.Id)
$win = $root.FindFirst([System.Windows.Automation.TreeScope]::Children, $cond)
if ($null -eq $win) { throw "window not found" }

$listCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::List)
$lists = $win.FindAll([System.Windows.Automation.TreeScope]::Descendants, $listCond)
Write-Host ("lists: " + $lists.Count)

$nav = $null
foreach ($list in $lists) {
    $kids = $list.FindAll([System.Windows.Automation.TreeScope]::Children, [System.Windows.Automation.Condition]::TrueCondition)
    if ($kids.Count -ge 6) { $nav = $list; break }
}
if ($null -eq $nav) { throw "nav list not found" }

$items = $nav.FindAll([System.Windows.Automation.TreeScope]::Children, [System.Windows.Automation.Condition]::TrueCondition)
Write-Host ("nav items: " + $items.Count)

$screen = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds

for ($i = 0; $i -lt $items.Count; $i++) {
    $item = $items[$i]
    $name = $item.Current.Name
    Write-Host ("selecting [{0}] {1}" -f $i, $name)
    $pattern = $item.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern)
    $pattern.Select()
    Start-Sleep -Milliseconds 900

    $bmp = New-Object System.Drawing.Bitmap $screen.Width, $screen.Height
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.CopyFromScreen($screen.Location, [System.Drawing.Point]::Empty, $screen.Size)
    $path = Join-Path $OutDir ("page{0}.png" -f $i)
    $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    $g.Dispose(); $bmp.Dispose()
    Write-Host ("saved {0} ({1})" -f $path, $name)
}
