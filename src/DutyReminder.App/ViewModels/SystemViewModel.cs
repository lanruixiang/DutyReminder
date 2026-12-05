using System.Windows.Input;
using DutyReminder.App.Mvvm;
using DutyReminder.App.Services;
using DutyReminder.Core.Services;
using DutyReminder.Core.Scheduling;
using DutyReminder.Infrastructure.Storage;
using DutyReminder.Infrastructure.Windows;

namespace DutyReminder.App.ViewModels;

/// <summary>系统设置：开机自启动、暂停、数据备份与恢复、日志。</summary>
public sealed class SystemViewModel : PageViewModelBase
{
    private readonly IAutoStartService _autoStart;
    private readonly JsonDataStore _store;
    private readonly ReminderSchedulerService _scheduler;
    private bool _autoStartEnabled;
    private string _autoStartStatus = string.Empty;
    private string _pauseStatus = string.Empty;
    private string _message = string.Empty;

    public SystemViewModel(AppState state, IDialogService dialogs, IAutoStartService autoStart, JsonDataStore store,
        ReminderSchedulerService scheduler) : base(state, dialogs)
    {
        _autoStart = autoStart;
        _store = store;
        _scheduler = scheduler;

        TogglePauseCommand = new RelayCommand(TogglePause);
        PauseOneHourCommand = new RelayCommand(() => PauseUntil(DateTimeOffset.Now.AddHours(1), "1 小时"));
        PauseTodayCommand = new RelayCommand(() => PauseUntil(
            new DateTimeOffset(DateTime.Today.AddDays(1).AddSeconds(-1)), "今天结束"));
        ResumeCommand = new RelayCommand(Resume);
        BackupCommand = new AsyncRelayCommand(BackupAsync);
        RestoreCommand = new AsyncRelayCommand(RestoreAsync);
        OpenDataFolderCommand = new RelayCommand(() => OpenFolder(State.Paths.RootDirectory));
        OpenLogFolderCommand = new RelayCommand(() => OpenFolder(State.Paths.LogDirectory));
        OpenBackupFolderCommand = new RelayCommand(() => OpenFolder(State.Paths.BackupDirectory));
        ValidateCommand = new RelayCommand(ValidateData);
        RefreshCommand = new RelayCommand(() => { Refresh(); OnPropertyChanged(string.Empty); });

        Refresh();
    }

    public bool AutoStartEnabled
    {
        get => _autoStartEnabled;
        set
        {
            if (!SetProperty(ref _autoStartEnabled, value))
            {
                return;
            }

            var ok = _autoStart.SetEnabled(value, out var error);
            if (!ok)
            {
                _autoStartEnabled = _autoStart.IsEnabled();
                OnPropertyChanged();
                Dialogs.Alert("设置失败", error ?? "无法修改开机启动项。");
                return;
            }

            State.Data.Settings.AutoStartEnabled = value;
            Save();
            UpdateAutoStartStatus();
            Message = value ? "已开启开机自启动。" : "已关闭开机自启动。";
        }
    }

    public string AutoStartStatus
    {
        get => _autoStartStatus;
        private set => SetProperty(ref _autoStartStatus, value);
    }

    public string PauseStatus
    {
        get => _pauseStatus;
        private set => SetProperty(ref _pauseStatus, value);
    }

    public string Message
    {
        get => _message;
        private set => SetProperty(ref _message, value);
    }

    public bool IsPaused => State.IsPaused;

    public string PauseButtonText => State.IsPaused ? "恢复提醒" : "立即暂停";

    public string DataDirectory => State.Paths.RootDirectory;

    public string DataFilePath => State.DataFilePath;

    public string LogDirectory => State.Paths.LogDirectory;

    public string BackupDirectory => State.Paths.BackupDirectory;

    public string VersionText => "值日提醒助手 " +
                                 (System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ??
                                  "1.0.0");

    public string RuntimeText => $".NET {Environment.Version} · {Environment.OSVersion.VersionString} · {Environment.MachineName}";

    public string LastModifiedText =>
        Data.LastModifiedUtc == default
            ? string.Empty
            : "数据最后修改：" + Data.LastModifiedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");

    public string PeopleSummary =>
        $"{Data.People.Count} 名值日生 · {Data.Tasks.Count} 项任务 · {Data.Periods.Count} 个时间段 · {Data.Rules.Count} 条规则 · {Data.Completions.Count} 条完成记录";

    public ICommand TogglePauseCommand { get; }

    public ICommand PauseOneHourCommand { get; }

    public ICommand PauseTodayCommand { get; }

    public ICommand ResumeCommand { get; }

    public ICommand BackupCommand { get; }

    public ICommand RestoreCommand { get; }

    public ICommand OpenDataFolderCommand { get; }

    public ICommand OpenLogFolderCommand { get; }

    public ICommand OpenBackupFolderCommand { get; }

    public ICommand ValidateCommand { get; }

    public ICommand RefreshCommand { get; }

    public override void Refresh()
    {
        _autoStartEnabled = _autoStart.IsEnabled();
        OnPropertyChanged(nameof(AutoStartEnabled));
        UpdateAutoStartStatus();
        OnPropertyChanged(nameof(IsPaused));
        OnPropertyChanged(nameof(PauseButtonText));
        OnPropertyChanged(nameof(PeopleSummary));
        OnPropertyChanged(nameof(LastModifiedText));
        OnPropertyChanged(nameof(PauseStatus));
        PauseStatus = ReminderTime.DescribePause(Data, DateTimeOffset.Now);
    }

    public override void OnNavigatedTo() => Refresh();

    private void UpdateAutoStartStatus()
    {
        AutoStartStatus = _autoStart.IsEnabled()
            ? "已开启：登录 Windows 后程序会自动在后台启动。\n启动路径：" + _autoStart.ExecutablePath
            : "未开启：需要手动双击 DutyReminder.exe 启动。";
    }

    private void TogglePause()
    {
        if (State.IsPaused)
        {
            Resume();
        }
        else
        {
            PauseUntil(null, "手动恢复");
        }
    }

    private void PauseUntil(DateTimeOffset? until, string description)
    {
        State.SetPaused(true, until);
        _scheduler.Recheck("暂停提醒");
        Refresh();
        Message = until is null
            ? "提醒已暂停，需要手动恢复。"
            : $"提醒已暂停，将于 {until.Value.LocalDateTime:MM-dd HH:mm} 自动恢复（{description}）。";
        OnPropertyChanged(string.Empty);
    }

    private void Resume()
    {
        State.SetPaused(false);
        _scheduler.Recheck("恢复提醒");
        Refresh();
        Message = "提醒已恢复。";
        OnPropertyChanged(string.Empty);
    }

    private async Task BackupAsync()
    {
        try
        {
            await State.SaveNowAsync();
            var path = await _store.BackupNowAsync();
            Message = path is null
                ? "还没有可备份的数据文件。"
                : "备份完成：" + path;
            Dialogs.Alert("备份完成", path is null
                ? "还没有可备份的数据文件。"
                : "数据已备份到：\n" + path + "\n\n可以把该文件复制到 U 盘或网盘保存。");
        }
        catch (Exception ex)
        {
            Dialogs.Alert("备份失败", ex.Message);
        }
    }

    private async Task RestoreAsync()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "选择要恢复的数据文件",
            InitialDirectory = Directory.Exists(State.Paths.BackupDirectory) ? State.Paths.BackupDirectory : null,
            Filter = "备份文件 (*.json)|*.json|所有文件 (*.*)|*.*",
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        if (!Dialogs.Confirm("恢复数据",
                "恢复会用备份文件替换当前所有配置和完成记录。\n\n建议先点击「立即备份」保存当前数据。\n确定继续吗？",
                "恢复", "取消", danger: true))
        {
            return;
        }

        try
        {
            var data = _store.ReadFromFile(dialog.FileName);
            if (data is null)
            {
                Dialogs.Alert("恢复失败", "文件内容不是有效的数据文件。");
                return;
            }

            State.ReplaceData(data);
            await State.SaveNowAsync();
            _scheduler.Recheck("恢复数据");
            Refresh();
            OnPropertyChanged(string.Empty);
            Dialogs.Alert("恢复完成", "数据已恢复。\n\n如果恢复到的是较早的数据，请检查值日规则和提醒时间段是否正确。");
        }
        catch (Exception ex)
        {
            Dialogs.Alert("恢复失败", "无法读取该文件：" + ex.Message);
        }
    }

    private void ValidateData()
    {
        var issues = DataValidator.Validate(Data);
        var lines = issues.Select(i => (i.Severity switch
        {
            ValidationSeverity.Error => "❌ ",
            ValidationSeverity.Warning => "⚠ ",
            _ => "ℹ ",
        }) + i.Message).ToList();

        if (lines.Count == 0)
        {
            Dialogs.Alert("配置检查通过", "没有发现配置问题。");
            return;
        }

        var text = string.Join("\n\n", lines.Take(12));
        if (lines.Count > 12)
        {
            text += $"\n\n…… 还有 {lines.Count - 12} 条提示";
        }

        Dialogs.Alert("配置检查", text);
    }

    private static void OpenFolder(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = path,
                UseShellExecute = true,
            });
        }
        catch (Exception)
        {
        }
    }
}
