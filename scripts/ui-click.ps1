param(
    [Parameter(Mandatory = $true)][string]$Name,
    [string]$OutFile,
    [switch]$Select,
    [switch]$Toggle,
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
$nameCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $Name)

$wins = $root.FindAll([System.Windows.Automation.TreeScope]::Children, $pidCond)
$target = $null
foreach ($w in $wins) {
    $found = $w.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $nameCond)
    if ($null -ne $found) { $target = $found; break }
}

if ($null -eq $target) {
    Write-Host "not found: $Name"
    exit 2
}

$walker = [System.Windows.Automation.TreeWalker]::ControlViewWalker
$current = $target
$ok = $false

for ($i = 0; $i -lt 8 -and $null -ne $current; $i++) {
    if ($Toggle) {
        try {
            $p = $current.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern)
            $p.Toggle()
            $ok = $true
            break
        } catch { }
    }
    elseif ($Select) {
        try {
            $p = $current.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern)
            $p.Select()
            $ok = $true
            break
        } catch { }
    }
    else {
        try {
            $p = $current.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern)
            $p.Invoke()
            $ok = $true
            break
        } catch { }
    }

    $current = $walker.GetParent($current)
}

if (-not $ok) {
    Write-Host "no usable pattern for: $Name"
    exit 3
}

Write-Host ("done: {0}" -f $Name)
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
