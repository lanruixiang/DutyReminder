$path = "src\DutyReminder.App\ViewModels\HomeViewModel.cs"
$text = [System.IO.File]::ReadAllText($path, [System.Text.UTF8Encoding]::new($false))

$startMarker = "    private void Preview()"
$endMarker = "    private void TogglePause()"

$start = $text.IndexOf($startMarker)
$end = $text.IndexOf($endMarker)
if ($start -lt 0 -or $end -lt 0 -or $end -le $start) {
    throw "markers not found"
}

$replacement = @"
    private void Preview()
    {
        var occurrences = PreviewOccurrenceBuilder.Build(State, DateTime.Now);
        if (occurrences.Count == 0)
        {
            Dialogs.Alert("暂时无法预览", "还没有启用的提醒时间段，请先到「时间设置」中添加。");
            return;
        }

        ((App)System.Windows.Application.Current).ShowReminderPreview(occurrences);
    }

"@

$newText = $text.Substring(0, $start) + $replacement + $text.Substring($end)
[System.IO.File]::WriteAllText($path, $newText, [System.Text.UTF8Encoding]::new($true))
Write-Host "patched HomeViewModel.Preview"
