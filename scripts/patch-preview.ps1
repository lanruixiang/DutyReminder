$ErrorActionPreference = "Stop"

# 1) HomeViewModel：补一个空行
$p1 = "src\DutyReminder.App\ViewModels\HomeViewModel.cs"
$t1 = [System.IO.File]::ReadAllText($p1, [System.Text.UTF8Encoding]::new($false))
$t1 = $t1.Replace("    }`r`n    private void TogglePause()", "    }`r`n`r`n    private void TogglePause()")
[System.IO.File]::WriteAllText($p1, $t1, [System.Text.UTF8Encoding]::new($true))

# 2) MainViewModel：预览改为使用统一的预览日期选择逻辑
$p2 = "src\DutyReminder.App\ViewModels\MainViewModel.cs"
$t2 = [System.IO.File]::ReadAllText($p2, [System.Text.UTF8Encoding]::new($false))
$s = $t2.IndexOf("    private void PreviewReminder()")
$e = $t2.IndexOf("    private void OnStateChanged(")
if ($s -lt 0 -or $e -le $s) { throw "MainViewModel markers not found" }

$replacement = @"
    private void PreviewReminder()
    {
        var occurrences = PreviewOccurrenceBuilder.Build(_state, DateTime.Now);
        if (occurrences.Count == 0)
        {
            _dialogs.Alert("暂时无法预览", "还没有启用的提醒时间段。请先到「时间设置」中添加时间段。");
            return;
        }

        _manager.ShowReminder(occurrences, isPreview: true);
    }

"@

$t2 = $t2.Substring(0, $s) + $replacement + $t2.Substring($e)
[System.IO.File]::WriteAllText($p2, $t2, [System.Text.UTF8Encoding]::new($true))

# 3) App.xaml.cs：托盘「打开今日提醒」使用同一逻辑
$p3 = "src\DutyReminder.App\App.xaml.cs"
$t3 = [System.IO.File]::ReadAllText($p3, [System.Text.UTF8Encoding]::new($false))
$s3 = $t3.IndexOf("    private void ShowTodayReminder()")
$e3 = $t3.IndexOf("    private void TogglePause()")
if ($s3 -lt 0 -or $e3 -le $s3) { throw "App markers not found" }

$replacement3 = @"
    private void ShowTodayReminder()
    {
        if (_manager is null || _state is null)
        {
            return;
        }

        var occurrences = PreviewOccurrenceBuilder.Build(_state, DateTime.Now);
        if (occurrences.Count == 0)
        {
            _dialogs?.Alert("暂时无法显示", "还没有启用的提醒时间段。请先到「时间设置」中添加时间段。");
            return;
        }

        _manager.ShowReminder(occurrences, isPreview: true);
    }

"@

$t3 = $t3.Substring(0, $s3) + $replacement3 + $t3.Substring($e3)
[System.IO.File]::WriteAllText($p3, $t3, [System.Text.UTF8Encoding]::new($true))

Write-Host "patched preview builders"
