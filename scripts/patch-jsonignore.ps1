$ErrorActionPreference = "Stop"

function Patch-File {
    param([string]$Path, [scriptblock]$Mutate)
    $text = [System.IO.File]::ReadAllText($Path, [System.Text.UTF8Encoding]::new($false))
    $new = & $Mutate $text
    if ($new -ne $text) {
        [System.IO.File]::WriteAllText($Path, $new, [System.Text.UTF8Encoding]::new($true))
        Write-Host "patched $Path"
    }
    else {
        Write-Host "unchanged $Path"
    }
}

Patch-File "src\DutyReminder.Core\Models\AppData.cs" {
    param($text)
    $text = $text.Replace(
        "    public IEnumerable<DutyPerson> ActivePeople =>",
        "    [JsonIgnore]`r`n    public IEnumerable<DutyPerson> ActivePeople =>")
    $text = $text.Replace(
        "    public IEnumerable<DutyTask> EnabledTasks =>",
        "    [JsonIgnore]`r`n    public IEnumerable<DutyTask> EnabledTasks =>")
    $text = $text.Replace(
        "    public IEnumerable<ReminderPeriod> EnabledPeriods =>",
        "    [JsonIgnore]`r`n    public IEnumerable<ReminderPeriod> EnabledPeriods =>")
    $text = $text.Replace(
        "    public IEnumerable<DutyRule> EnabledRules => Rules.Where(r => r.IsEnabled);",
        "    [JsonIgnore]`r`n    public IEnumerable<DutyRule> EnabledRules => Rules.Where(r => r.IsEnabled);")
    return $text
}

Patch-File "src\DutyReminder.Core\Models\CalendarModels.cs" {
    param($text)
    $text = $text.Replace(
        "    public DateOnly EffectiveEnd => EndDate ?? StartDate;",
        "    [JsonIgnore]`r`n    public DateOnly EffectiveEnd => EndDate ?? StartDate;")
    return $text
}
