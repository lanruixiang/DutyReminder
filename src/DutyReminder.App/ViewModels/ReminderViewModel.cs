using System.Collections.ObjectModel;
using System.Windows.Input;
using System.Windows.Threading;
using DutyReminder.App.Mvvm;
using DutyReminder.App.Services;
using DutyReminder.Core.Models;
using DutyReminder.Core.Scheduling;
using Microsoft.Extensions.Logging;

namespace DutyReminder.App.ViewModels;

/// <summary>提醒窗口的 ViewModel。每次显示都根据最新数据重建内容。</summary>
public sealed class ReminderViewModel : ObservableObject, IDisposable
{
    private readonly AppState _state;
    private readonly AudioService _audio;
    private readonly ILogger<ReminderViewModel> _logger;
    private readonly DispatcherTimer _clockTimer;
    private readonly HashSet<string> _inFlight = new();
    private IReadOnlyList<PeriodOccurrence> _occurrences;
    private ReminderSnapshot _snapshot = new();
    private DispatcherTimer? _closeTimer;
    private bool _allCompletedRaised;
    private bool _disposed;
    private string _dateText = string.Empty;
    private string _clockText = string.Empty;
    private string _progressText = string.Empty;

    public ReminderViewModel(
        AppState state,
        AudioService audio,
        ILogger<ReminderViewModel> logger,
        IReadOnlyList<PeriodOccurrence> occurrences,
        bool isPreview)
    {
        _state = state;
        _audio = audio;
        _logger = logger;
        _occurrences = occurrences;
        IsPreview = isPreview;

        Display = ResolveDisplay();

        MinimizeCommand = new RelayCommand(() => MinimizeRequested?.Invoke(this, EventArgs.Empty));
        CloseCommand = new RelayCommand(() => CloseRequested?.Invoke(this, EventArgs.Empty));

        _clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _clockTimer.Tick += (_, _) => UpdateClock();
        _clockTimer.Start();
        UpdateClock();

        Rebuild();
    }

    public string Title => "值日提醒";

    public bool IsPreview { get; }

    public ReminderDisplaySettings Display { get; }

    public ObservableCollection<PeriodGroupViewModel> Periods { get; } = new();

    public ICommand MinimizeCommand { get; }

    public ICommand CloseCommand { get; }

    public bool IsAllComplete { get; private set; }

    public bool HasAnyTasks => _snapshot.TotalCount > 0;

    public string DateText
    {
        get => _dateText;
        private set => SetProperty(ref _dateText, value);
    }

    public string ClockText
    {
        get => _clockText;
        private set => SetProperty(ref _clockText, value);
    }

    public string ProgressText
    {
        get => _progressText;
        private set => SetProperty(ref _progressText, value);
    }

    public string ModeText => IsPreview ? "预览模式" : "值日提醒";

    public event EventHandler? MinimizeRequested;

    public event EventHandler? CloseRequested;

    /// <summary>所有任务完成（延迟一小段时间后触发，便于用户看到完成状态）。</summary>
    public event EventHandler? AllCompleted;

    public IReadOnlyList<PeriodOccurrence> Occurrences => _occurrences;

    public bool IsSoundEnabled =>
        _state.Data.Settings.Sound.Enabled && _occurrences.Any(o => o.Period.PlaySound);

    /// <summary>重新读取数据并重建界面。</summary>
    public void Rebuild()
    {
        if (_disposed)
        {
            return;
        }

        var engine = _state.CreateEngine();
        var completions = _state.CreateCompletionService();
        _snapshot = ReminderSnapshotBuilder.Build(_state.Data, engine, completions, _occurrences, DateTime.Now);

        Periods.Clear();
        foreach (var period in _snapshot.Periods)
        {
            var group = new PeriodGroupViewModel
            {
                PeriodId = period.PeriodId,
                PeriodName = period.PeriodName,
                TimeRangeText = period.TimeRangeText,
                DateText = period.Date == DateOnly.FromDateTime(DateTime.Now)
                    ? string.Empty
                    : $"{period.Date:M月d日}（次日）",
                ProgressText = period.ProgressText,
                IsComplete = period.AllComplete,
            };

            foreach (var task in period.Tasks)
            {
                var taskRow = new ReminderTaskRowViewModel
                {
                    TaskId = task.TaskId,
                    TaskName = task.TaskName,
                    Description = task.Description,
                    StatusText = task.StatusText,
                    IsComplete = task.AllComplete,
                };

                foreach (var person in task.People)
                {
                    var row = new ReminderPersonRowViewModel(this, period.Date, period.PeriodId, task.TaskId, task.TaskName,
                        person.PersonId, person.Name, person.IsCompleted, person.CompletedAt);
                    taskRow.People.Add(row);
                }

                if (taskRow.People.Count == 0)
                {
                    taskRow.EmptyHint = "尚未配置值日生（请检查值日规则或人员设置）";
                }

                group.Tasks.Add(taskRow);
            }

            Periods.Add(group);
        }

        IsAllComplete = _snapshot.AllComplete;
        OnPropertyChanged(nameof(IsAllComplete));
        OnPropertyChanged(nameof(HasAnyTasks));
        ProgressText = _snapshot.TotalCount == 0
            ? "本时段没有可显示的值日任务"
            : $"已完成 {_snapshot.CompletedCount} / {_snapshot.TotalCount}";

        if (Periods.Count == 0)
        {
            Periods.Add(new PeriodGroupViewModel
            {
                PeriodName = "当前没有值日任务",
                TimeRangeText = string.Empty,
                ProgressText = "请检查提醒时间段和值日规则设置",
            });
        }

        if (IsAllComplete && !_allCompletedRaised)
        {
            ScheduleAutoClose();
        }
    }

    /// <summary>更新当前显示的时间段（配置变化或时段切换时调用）。</summary>
    public void UpdateOccurrences(IReadOnlyList<PeriodOccurrence> occurrences, bool isPreview)
    {
        _occurrences = occurrences;
        Rebuild();
    }

    private ReminderDisplaySettings ResolveDisplay()
    {
        foreach (var occurrence in _occurrences)
        {
            if (occurrence.Period.DisplayOverride is { } display)
            {
                return display;
            }
        }

        return _state.Data.Settings.Display;
    }

    private void UpdateClock()
    {
        var now = DateTime.Now;
        var date = _occurrences.Count > 0 ? _occurrences[0].Date : DateOnly.FromDateTime(now);
        DateText = $"{date:yyyy年M月d日} 星期{DaySchedule.WeekdayText(date.DayOfWeek)}";
        ClockText = now.ToString("HH:mm:ss");
    }

    internal async Task CompleteAsync(ReminderPersonRowViewModel row)
    {
        if (_disposed || row.IsCompleted)
        {
            return;
        }

        var key = $"{row.Date:yyyyMMdd}|{row.PeriodId}|{row.TaskId}|{row.PersonId}";
        if (!_inFlight.Add(key))
        {
            return;
        }

        try
        {
            // 防重复：CompletionService 使用稳定主键，重复点击不会产生重复记录
            var completion = _state.CreateCompletionService();
            var added = completion.Complete(row.Date, row.PeriodId, row.TaskId, row.PersonId, DateTime.Now,
                row.TaskName, row.PersonName);
            if (added)
            {
                _logger.LogInformation("任务完成：{Date} {Period} {Task} {Person}", row.Date, row.PeriodId, row.TaskName,
                    row.PersonName);
                _state.MarkDirty();
            }

            await _state.SaveNowAsync();
            Rebuild();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "标记任务完成失败");
        }
        finally
        {
            _inFlight.Remove(key);
        }
    }

    private void ScheduleAutoClose()
    {
        _closeTimer?.Stop();
        _closeTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1400) };
        _closeTimer.Tick += (_, _) =>
        {
            _closeTimer?.Stop();
            if (_allCompletedRaised || _disposed)
            {
                return;
            }

            // 再次确认全部完成（避免期间数据变化）
            var engine = _state.CreateEngine();
            var snapshot = ReminderSnapshotBuilder.Build(_state.Data, engine, _state.CreateCompletionService(),
                _occurrences, DateTime.Now);
            if (!snapshot.AllComplete && snapshot.TotalCount > 0)
            {
                return;
            }

            _allCompletedRaised = true;
            AllCompleted?.Invoke(this, EventArgs.Empty);
        };
        _closeTimer.Start();
    }

    public void StopSound() => _audio.Stop();

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _clockTimer.Stop();
        _closeTimer?.Stop();
        _audio.Stop();
        foreach (var task in Periods.SelectMany(p => p.Tasks))
        {
            foreach (var person in task.People)
            {
                person.Dispose();
            }
        }
    }
}

public sealed class PeriodGroupViewModel
{
    public string PeriodId { get; init; } = string.Empty;

    public string PeriodName { get; init; } = string.Empty;

    public string TimeRangeText { get; init; } = string.Empty;

    public string DateText { get; init; } = string.Empty;

    public string ProgressText { get; set; } = string.Empty;

    public bool IsComplete { get; init; }

    public ObservableCollection<ReminderTaskRowViewModel> Tasks { get; } = new();

    public bool HasTasks => Tasks.Count > 0;
}

public sealed class ReminderTaskRowViewModel
{
    public string TaskId { get; init; } = string.Empty;

    public string TaskName { get; init; } = string.Empty;

    public string? Description { get; init; }

    public string StatusText { get; init; } = string.Empty;

    public bool IsComplete { get; init; }

    public string? EmptyHint { get; set; }

    public ObservableCollection<ReminderPersonRowViewModel> People { get; } = new();
}

public sealed class ReminderPersonRowViewModel : ObservableObject, IDisposable
{
    private readonly ReminderViewModel _owner;
    private readonly AsyncRelayCommand _completeCommand;
    private bool _isCompleted;
    private DateTime? _completedAt;

    public ReminderPersonRowViewModel(ReminderViewModel owner, DateOnly date, string periodId, string taskId, string taskName,
        string personId, string personName, bool isCompleted, DateTime? completedAt)
    {
        _owner = owner;
        Date = date;
        PeriodId = periodId;
        TaskId = taskId;
        TaskName = taskName;
        PersonId = personId;
        PersonName = personName;
        _isCompleted = isCompleted;
        _completedAt = completedAt;
        _completeCommand = new AsyncRelayCommand(() => owner.CompleteAsync(this), () => !IsCompleted);
    }

    public DateOnly Date { get; }

    public string PeriodId { get; }

    public string TaskId { get; }

    public string TaskName { get; }

    public string PersonId { get; }

    public string PersonName { get; }

    public ICommand CompleteCommand => _completeCommand;

    public bool IsCompleted
    {
        get => _isCompleted;
        private set
        {
            if (SetProperty(ref _isCompleted, value))
            {
                OnPropertyChanged(nameof(DisplayName));
                OnPropertyChanged(nameof(StatusText));
                _completeCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public DateTime? CompletedAt
    {
        get => _completedAt;
        private set => SetProperty(ref _completedAt, value);
    }

    public string DisplayName => IsCompleted ? "✓ " + PersonName : PersonName;

    public string StatusText => IsCompleted
        ? CompletedAt is { } at ? "已完成 " + at.ToString("HH:mm") : "已完成"
        : "点击完成";

    public void Dispose()
    {
    }
}
