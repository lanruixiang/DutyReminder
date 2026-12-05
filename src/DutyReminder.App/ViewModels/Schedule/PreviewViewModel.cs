using System.Collections.ObjectModel;
using System.Windows.Input;
using DutyReminder.App.Mvvm;
using DutyReminder.App.Services;
using DutyReminder.Core.Models;
using DutyReminder.Core.Scheduling;

namespace DutyReminder.App.ViewModels.Schedule;

public sealed class DayCardViewModel
{
    public DateOnly Date { get; init; }

    public string DayText => Date.Day.ToString();

    public string WeekdayText => "周" + DaySchedule.WeekdayText(Date.DayOfWeek);

    public string DateText => Date.ToString("M月d日");

    public bool IsToday { get; init; }

    public bool IsWeekend => Date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;

    public bool IsHoliday { get; init; }

    public string HolidayText { get; init; } = string.Empty;

    public ObservableCollection<string> Lines { get; } = new();

    public bool HasDuty { get; init; }

    public string SummaryText { get; set; } = string.Empty;
}

public sealed class DetailTaskViewModel
{
    public string TaskName { get; init; } = string.Empty;

    public string PeopleText { get; init; } = string.Empty;

    public bool HasPeople { get; init; }
}

public sealed class DetailPeriodViewModel
{
    public string PeriodName { get; init; } = string.Empty;

    public string TimeRange { get; init; } = string.Empty;

    public bool IsSkipped { get; init; }

    public string? SkipReason { get; init; }

    public string SourceText { get; init; } = string.Empty;

    public string? WarningText { get; init; }

    public ObservableCollection<DetailTaskViewModel> Tasks { get; } = new();

    public string StateText => IsSkipped ? "无需值日" : Tasks.Count == 0 ? "未配置任务" : "值日安排";
}

/// <summary>值日表预览（日历 / 周 / 未来 7 天 / 30 天 / 自定义范围）。</summary>
public sealed class PreviewViewModel : ObservableObject
{
    private readonly AppState _state;
    private readonly IDialogService _dialogs;
    private DateTime? _selectedDate = DateTime.Today;
    private int _rangeDays = 7;
    private DayCardViewModel? _selectedDay;
    private string _detailDateText = string.Empty;
    private string _detailSummary = string.Empty;
    private bool _hasDetail;

    public PreviewViewModel(AppState state, IDialogService dialogs)
    {
        _state = state;
        _dialogs = dialogs;

        TodayCommand = new RelayCommand(() =>
        {
            SelectedDate = DateTime.Today;
            Rebuild();
        });
        PrevCommand = new RelayCommand(() =>
        {
            SelectedDate = (SelectedDate ?? DateTime.Today).AddDays(-RangeDays);
            Rebuild();
        });
        NextCommand = new RelayCommand(() =>
        {
            SelectedDate = (SelectedDate ?? DateTime.Today).AddDays(RangeDays);
            Rebuild();
        });
        Range7Command = new RelayCommand(() => SetRange(7));
        Range30Command = new RelayCommand(() => SetRange(30));
        RefreshCommand = new RelayCommand(Rebuild);
        AddOverrideCommand = new RelayCommand(() =>
        {
            if (SelectedDay is not null)
            {
                OverrideRequested?.Invoke(this, SelectedDay.Date);
            }
        });

        Rebuild();
    }

    /// <summary>请求为该日期添加临时调整。</summary>
    public event EventHandler<DateOnly>? OverrideRequested;

    public ObservableCollection<DayCardViewModel> Days { get; } = new();

    public ObservableCollection<DetailPeriodViewModel> Detail { get; } = new();

    public DateTime? SelectedDate
    {
        get => _selectedDate;
        set
        {
            if (SetProperty(ref _selectedDate, value))
            {
                OnPropertyChanged(nameof(RangeText));
            }
        }
    }

    public int RangeDays
    {
        get => _rangeDays;
        private set
        {
            if (SetProperty(ref _rangeDays, value))
            {
                OnPropertyChanged(nameof(IsRange7));
                OnPropertyChanged(nameof(IsRange30));
                OnPropertyChanged(nameof(RangeText));
            }
        }
    }

    public bool IsRange7 => RangeDays == 7;

    public bool IsRange30 => RangeDays == 30;

    public string RangeText
    {
        get
        {
            var start = DateOnly.FromDateTime(SelectedDate ?? DateTime.Today);
            var end = start.AddDays(RangeDays - 1);
            return $"{start:M月d日} - {end:M月d日}";
        }
    }

    public DayCardViewModel? SelectedDay
    {
        get => _selectedDay;
        set
        {
            if (!SetProperty(ref _selectedDay, value))
            {
                return;
            }

            RebuildDetail();
            OnPropertyChanged(nameof(CanAddOverride));
        }
    }

    public bool CanAddOverride => SelectedDay is not null;

    public string DetailDateText
    {
        get => _detailDateText;
        private set => SetProperty(ref _detailDateText, value);
    }

    public string DetailSummary
    {
        get => _detailSummary;
        private set => SetProperty(ref _detailSummary, value);
    }

    public bool HasDetail
    {
        get => _hasDetail;
        private set => SetProperty(ref _hasDetail, value);
    }

    public ICommand TodayCommand { get; }

    public ICommand PrevCommand { get; }

    public ICommand NextCommand { get; }

    public ICommand Range7Command { get; }

    public ICommand Range30Command { get; }

    public ICommand RefreshCommand { get; }

    public ICommand AddOverrideCommand { get; }

    public void SetDate(DateOnly date)
    {
        SelectedDate = date.ToDateTime(TimeOnly.MinValue);
        Rebuild();
    }

    private void SetRange(int days)
    {
        RangeDays = days;
        Rebuild();
    }

    public void Rebuild()
    {
        var start = DateOnly.FromDateTime(SelectedDate ?? DateTime.Today);
        var engine = _state.CreateEngine();
        var today = DateOnly.FromDateTime(DateTime.Now);

        Days.Clear();
        for (var i = 0; i < RangeDays; i++)
        {
            var date = start.AddDays(i);
            var day = engine.ComputeDay(date);
            var card = new DayCardViewModel
            {
                Date = date,
                IsToday = date == today,
                IsHoliday = day.IsHoliday,
                HasDuty = day.HasDuty,
                HolidayText = day.IsHoliday
                    ? day.Periods.FirstOrDefault(p => p.IsSkipped)?.SkipReason ?? "无需值日"
                    : string.Empty,
            };

            foreach (var period in day.Periods)
            {
                if (period.IsSkipped)
                {
                    continue;
                }

                if (period.Tasks.Count == 0)
                {
                    card.Lines.Add($"{period.PeriodName}：未配置任务");
                    continue;
                }

                foreach (var task in period.Tasks)
                {
                    var names = task.PersonIds
                        .Select(id => _state.Data.FindPerson(id)?.Name)
                        .Where(n => !string.IsNullOrWhiteSpace(n))
                        .ToList();
                    card.Lines.Add($"{period.PeriodName} · {task.TaskName}：" +
                                   (names.Count == 0 ? "未配置值日生" : string.Join("、", names)));
                }
            }

            card.SummaryText = card.Lines.Count == 0 ? "无值日安排" : card.Lines[0];
            Days.Add(card);
        }

        var previous = SelectedDay?.Date;
        var select = Days.FirstOrDefault(d => d.Date == previous)
                     ?? Days.FirstOrDefault(d => d.Date == DateOnly.FromDateTime(DateTime.Today))
                     ?? Days.FirstOrDefault();
        _selectedDay = select;
        OnPropertyChanged(nameof(SelectedDay));
        OnPropertyChanged(nameof(RangeText));
        RebuildDetail();
    }

    private void RebuildDetail()
    {
        Detail.Clear();
        if (SelectedDay is null)
        {
            HasDetail = false;
            return;
        }

        var date = SelectedDay.Date;
        var day = _state.CreateEngine().ComputeDay(date);
        DetailDateText = $"{date:yyyy年M月d日} 周{DaySchedule.WeekdayText(date.DayOfWeek)}";

        var dutyCount = 0;
        foreach (var period in day.Periods)
        {
            var vm = new DetailPeriodViewModel
            {
                PeriodName = period.PeriodName,
                TimeRange = _state.Data.FindPeriod(period.PeriodId)?.TimeRangeText ?? string.Empty,
                IsSkipped = period.IsSkipped,
                SkipReason = period.SkipReason,
                SourceText = period.SourceNotes.Count > 0 ? string.Join("；", period.SourceNotes) : string.Empty,
                WarningText = period.Warnings.Count > 0 ? string.Join("\n", period.Warnings) : null,
            };

            foreach (var task in period.Tasks)
            {
                var names = task.PersonIds
                    .Select(id => _state.Data.FindPerson(id)?.Name)
                    .Where(n => !string.IsNullOrWhiteSpace(n))
                    .ToList();
                vm.Tasks.Add(new DetailTaskViewModel
                {
                    TaskName = task.TaskName,
                    PeopleText = names.Count == 0 ? "未配置值日生" : string.Join("、", names),
                    HasPeople = names.Count > 0,
                });
                dutyCount += names.Count;
            }

            Detail.Add(vm);
        }

        DetailSummary = day.IsHoliday
            ? "当天不需要值日"
            : dutyCount == 0
                ? "当天没有计算到值日生，请检查值日规则"
                : $"当天共安排 {dutyCount} 人次值日";

        HasDetail = true;
    }
}
