param([string]$ProcessName = "DutyReminder", [int]$Max = 200)

$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes

$proc = Get-Process -Name $ProcessName | Select-Object -First 1
$root = [System.Windows.Automation.AutomationElement]::RootElement
$pidCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ProcessIdProperty, $proc.Id)
$wins = $root.FindAll([System.Windows.Automation.TreeScope]::Children, $pidCond)
Write-Host ("windows: " + $wins.Count)

foreach ($w in $wins) {
    Write-Host ("WINDOW: " + $w.Current.Name + " | " + $w.Current.ControlType.ProgrammaticName)
    $all = $w.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
    $n = 0
    foreach ($e in $all) {
        if ($n -ge $Max) { break }
        $n++
        $name = $e.Current.Name
        if ([string]::IsNullOrWhiteSpace($name)) { continue }
        Write-Host ("  [{0}] {1} :: {2}" -f $e.Current.ControlType.ProgrammaticName, $name, $e.Current.AutomationId)
    }
}
