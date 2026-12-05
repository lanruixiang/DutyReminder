using System.Collections.ObjectModel;
using System.Windows.Input;
using System.Windows.Threading;
using DutyReminder.App.Mvvm;
using DutyReminder.App.Services;
using DutyReminder.Core.Scheduling;

namespace DutyReminder.App.ViewModels;

public sealed class HomeTaskRow
{
    public string TaskName { get; init; } = string.Empty;

    public string PeopleText { get; init; } = string.Empty;

    public string StatusText { get; init; } = string.Empty;

    public bool IsComplete { get; init; }

    public bool HasPeople { get; init; }
}

public sealed class HomePeriodCard
{
    public string Name { get; init; } = string.Empty;

    public string TimeRange { get; init; } = string.Empty;

    public string StateText { get; init; } = string.Empty;

    public string ProgressText { get; init; } = string.Empty;

    public string? SkipReason { get; init; }

    public string? WarningText { get; init; }

    public bool IsActive { get; init; }

    public bool IsSkipped { get; init; }

    public bool HasDuty { get; init; }

    public ObservableCollection<HomeTaskRow> Tasks { get; } = new();
}

public sealed class ChecklistItemViewModel
{
    public string Text { get; init; } = string.Empty;

    public bool IsDone { get; init; }

    public string ActionText { get; init; } = string.Empty;

    public string NavigationKey { get; init; } = string.Empty;
}

/// <summary>首页：当前状态、今日值日安排、设置检查。</summary>
public sealed class HomeViewModel : PageViewModelBase
{
    private readonly ReminderSchedulerService _scheduler;
    private readonly DispatcherTimer _clockTimer;
    private string _clockText = string.Empty;
    private string _dateText = string.Empty;
    private string _statusText = string.Empty;
    private string _statusDetail = string.Empty;
    private string _nextReminderText = string.Empty;
    private string _progressText = string.Empty;
    private string _setupProgressText = string.Empty;
    private bool _hasWarnings;

    public HomeViewModel(AppState state, IDialogService dialogs, ReminderSchedulerService scheduler)
        : base(state, dialogs)
    {
        _scheduler = scheduler;

        PreviewCommand = new RelayCommand(Preview);
        TogglePauseCommand = new RelayCommand(TogglePause);
        OpenScheduleCommand = new RelayCommand(() => NavigationRequested?.Invoke(this, "schedule"));
        OpenSystemCommand = new RelayCommand(() => NavigationRequested?.Invoke(this, "system"));
        NavigateCommand = new RelayCommand(p =>
        {
            if (p is string key && !string.IsNullOrWhiteSpace(key))
            {
                NavigationRequested?.Invoke(this, key);
            }
        });
        ResetTodayCompletionsCommand = new RelayCommand(ResetTodayCompletions);

        _clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _clockTimer.Tick += (_, _) =>
        {
            UpdateClock();
            if (DateTime.Now.Second % 15 == 0)
            {
                UpdateStatus();
            }
        };
        _clockTimer.Start();

        Refresh();
    }

    public event EventHandler<string>? NavigationRequested;

    public ObservableCollection<HomePeriodCard> Periods { get; } = new();

    public ObservableCollection<ChecklistItemViewModel> Checklist { get; } = new();

    public string ClockText
    {
        get => _clockText;
        private set => SetProperty(ref _clockText, value);
    }

    public string DateText
    {
        get => _dateText;
        private set => SetProperty(ref _dateText, value);
    }

    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    public string StatusDetail
    {
        get => _statusDetail;
        private set => SetProperty(ref _statusDetail, value);
    }

    public string NextReminderText
    {
        get => _nextReminderText;
        private set => SetProperty(ref _nextReminderText, value);
    }

    public string ProgressText
    {
        get => _progressText;
        private set => SetProperty(ref _progressText, value);
    }

    public string SetupProgressText
    {
        get => _setupProgressText;
        private set => SetProperty(ref _setupProgressText, value);
    }

    public bool HasWarnings
    {
        get => _hasWarnings;
        private set => SetProperty(ref _hasWarnings, value);
    }

    public bool IsPaused => State.IsPaused;

    public string PauseButtonText => State.IsPaused ? "恢复提醒" : "暂停提醒";

    public ICommand PreviewCommand { get; }

    public ICommand TogglePauseCommand { get; }

    public ICommand OpenScheduleCommand { get; }

    public ICommand OpenSystemCommand { get; }

    public ICommand ResetTodayCompletionsCommand { get; }

    public ICommand NavigateCommand { get; }

    public override void Refresh()
    {
        UpdateClock();
        UpdateStatus();

        var today = DateOnly.FromDateTime(DateTime.Now);
        var engine = State.CreateEngine();
        var day = engine.ComputeDay(today);
        var completions = State.CreateCompletionService();

        Periods.Clear();
        var total = 0;
        var completed = 0;
        var hasWarnings = false;

        foreach (var schedule in day.Periods)
        {
            var period = Data.FindPeriod(schedule.PeriodId);
            var card = new HomePeriodCard
            {
                Name = schedule.PeriodName,
                TimeRange = period?.TimeRangeText ?? string.Empty,
                IsSkipped = schedule.IsSkipped,
                SkipReason = schedule.SkipReason,
                IsActive = _scheduler.IsReminderActive &&
                           _scheduler.ActiveOccurrences.Any(o => o.Period.Id == schedule.PeriodId),
                HasDuty = !schedule.IsSkipped && schedule.Tasks.Count > 0,
            };

            var warnings = schedule.Warnings.ToList();
            if (warnings.Count > 0)
            {
                hasWarnings = true;
            }

            if (schedule.IsSkipped)
            {
                card = Clone(card, "无需值日", schedule.SkipReason ?? string.Empty);
                Periods.Add(card);
                continue;
            }

            var periodTotal = 0;
            var periodDone = 0;

            foreach (var task in schedule.Tasks)
            {
                var personNames = task.PersonIds
                    .Select(id => Data.FindPerson(id)?.Name)
                    .Where(n => !string.IsNullOrWhiteSpace(n))
                    .ToList();

                var doneCount = 0;
                foreach (var pid in task.PersonIds)
                {
                    if (completions.IsCompleted(today, schedule.PeriodId, task.TaskId, pid))
                    {
                        doneCount++;
                    }
                }

                periodTotal += task.PersonIds.Count;
                periodDone += doneCount;

                var row = new HomeTaskRow
                {
                    TaskName = task.TaskName,
                    PeopleText = personNames.Count > 0 ? string.Join("、", personNames) : "未配置值日生",
                    HasPeople = personNames.Count > 0,
                    IsComplete = task.PersonIds.Count > 0 && doneCount == task.PersonIds.Count,
                    StatusText = task.PersonIds.Count == 0
                        ? "无值日生"
                        : doneCount == task.PersonIds.Count
                            ? "已完成"
                            : $"已完成 {doneCount}/{task.PersonIds.Count}",
                };

                card.Tasks.Add(row);
            }

            total += periodTotal;
            completed += periodDone;

            card = Clone(card,
                periodTotal == 0 ? "无值日生" : periodDone == periodTotal ? "已完成" : "进行中",
                periodTotal == 0 ? "未配置值日生" : $"已完成 {periodDone} / {periodTotal}",
                warnings.Count > 0 ? string.Join("\n", warnings) : null,
                card.Tasks);

            Periods.Add(card);
        }

        if (Periods.Count == 0)
        {
            Periods.Add(new HomePeriodCard
            {
                Name = "还没有提醒时间段",
                TimeRange = string.Empty,
                StateText = "未设置",
                ProgressText = "请到「时间设置」中添加",
                HasDuty = false,
                IsSkipped = true,
            });
        }

        HasWarnings = hasWarnings;
        ProgressText = total == 0 ? "今日暂无值日任务" : $"已完成 {completed} / {total}";
        BuildChecklist();
    }

    private static HomePeriodCard Clone(HomePeriodCard source, string stateText, string progressText,
        string? warningText = null, ObservableCollection<HomeTaskRow>? tasks = null)
    {
        var card = new HomePeriodCard
        {
            Name = source.Name,
            TimeRange = source.TimeRange,
            StateText = stateText,
            ProgressText = progressText,
            SkipReason = source.SkipReason,
            IsActive = source.IsActive,
            IsSkipped = source.IsSkipped,
            HasDuty = source.HasDuty,
            WarningText = warningText,
        };

        if (tasks is not null)
        {
            foreach (var task in tasks)
            {
                card.Tasks.Add(task);
            }
        }

        return card;
    }

    private void BuildChecklist()
    {
        Checklist.Clear();
        var hasPeople = Data.People.Count > 0;
        var hasPeriods = Data.Periods.Count > 0;
        var hasTasks = Data.Tasks.Count > 0;
        var hasRules = Data.Rules.Count > 0;

        Checklist.Add(new ChecklistItemViewModel
        {
            Text = "添加值日生",
            IsDone = hasPeople,
            ActionText = hasPeople ? $"{Data.People.Count} 人" : "去添加",
            NavigationKey = "people",
        });
        Checklist.Add(new ChecklistItemViewModel
        {
            Text = "设置提醒时间段",
            IsDone = hasPeriods,
            ActionText = hasPeriods ? $"{Data.Periods.Count} 个时段" : "去设置",
            NavigationKey = "periods",
        });
        Checklist.Add(new ChecklistItemViewModel
        {
            Text = "创建卫生任务",
            IsDone = hasTasks,
            ActionText = hasTasks ? $"{Data.Tasks.Count} 项任务" : "去创建",
            NavigationKey = "tasks",
        });
        Checklist.Add(new ChecklistItemViewModel
        {
            Text = "设置值日规则",
            IsDone = hasRules,
            ActionText = hasRules ? $"{Data.Rules.Count} 条规则" : "去设置",
            NavigationKey = "schedule",
        });

        var done = Checklist.Count(c => c.IsDone);
        SetupProgressText = $"{done} / {Checklist.Count} 项已完成";
    }

    private void UpdateClock()
    {
        var now = DateTime.Now;
        ClockText = now.ToString("HH:mm:ss");
        DateText = now.ToString("yyyy年M月d日") + " 星期" + DaySchedule.WeekdayText(now.DayOfWeek);
        OnPropertyChanged(nameof(IsPaused));
        OnPropertyChanged(nameof(PauseButtonText));
    }

    private void UpdateStatus()
    {
        if (State.IsPaused)
        {
            StatusText = "提醒已暂停";
            StatusDetail = "程序仍在后台运行，但不会弹出提醒窗口";
        }
        else if (_scheduler.IsReminderActive && _scheduler.ActiveOccurrences.Count > 0)
        {
            StatusText = "正在提醒";
            StatusDetail = "当前时段：" + string.Join("、", _scheduler.ActiveOccurrences.Select(o => o.Period.Name));
        }
        else
        {
            StatusText = "提醒正常";
            StatusDetail = "程序正在后台运行";
        }

        var next = ReminderTime.GetNextBoundary(Data, DateTime.Now);
        NextReminderText = next is { } value
            ? value.Date == DateTime.Today
                ? value.ToString("HH:mm")
                : value.ToString("M月d日 HH:mm")
            : "今日暂无";
    }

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
    private void TogglePause()
    {
        State.SetPaused(!State.IsPaused);
        OnPropertyChanged(nameof(IsPaused));
        OnPropertyChanged(nameof(PauseButtonText));
        _scheduler.Recheck("首页暂停/恢复");
        UpdateStatus();
    }

    private void ResetTodayCompletions()
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        var count = State.Data.Completions.Count(c => c.Date == today);
        if (count == 0)
        {
            Dialogs.Alert("无需重置", "今天还没有任何完成记录。");
            return;
        }

        if (!Dialogs.Confirm("重置今日完成状态",
                $"今天共有 {count} 条完成记录，确定全部清除吗？\n清除后可以重新标记完成。", "清除", "取消", danger: true))
        {
            return;
        }

        State.CreateCompletionService().ClearDate(today);
        Save();
        Dialogs.Alert("已重置", "今天的任务完成状态已清除。");
    }

    public override void Dispose()
    {
        _clockTimer.Stop();
        base.Dispose();
    }
}
