param(
    [Parameter(Mandatory = $true)][string]$NameFilter,
    [int]$Index = 0,
    [string]$OutFile,
    [string]$ProcessName = "DutyReminder"
)

$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Windows.Forms, System.Drawing
Add-Type -Namespace Win32 -Name Dpi -MemberDefinition '[DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr value);'
[void][Win32.Dpi]::SetProcessDpiAwarenessContext([IntPtr]::new(-4))

$proc = Get-Process -Name $ProcessName | Select-Object -First 1
$root = [System.Windows.Automation.AutomationElement]::RootElement
$pidCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ProcessIdProperty, $proc.Id)
$win = $root.FindFirst([System.Windows.Automation.TreeScope]::Children, $pidCond)
if ($null -eq $win) { throw "window not found" }

$listItemCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem)
$items = $win.FindAll([System.Windows.Automation.TreeScope]::Descendants, $listItemCond)
$matches = @()
foreach ($item in $items) {
    if ($item.Current.Name -like ("*" + $NameFilter + "*")) { $matches += $item }
}

Write-Host ("matched: " + $matches.Count)
if ($matches.Count -le $Index) { exit 2 }

$pattern = $matches[$Index].GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern)
$pattern.Select()
Write-Host ("selected index {0}" -f $Index)
Start-Sleep -Milliseconds 1400

if ($OutFile) {
    $screen = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
    $bmp = New-Object System.Drawing.Bitmap $screen.Width, $screen.Height
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.CopyFromScreen($screen.Location, [System.Drawing.Point]::Empty, $screen.Size)
    $bmp.Save($OutFile, [System.Drawing.Imaging.ImageFormat]::Png)
    $g.Dispose(); $bmp.Dispose()
    Write-Host "saved $OutFile"
}
