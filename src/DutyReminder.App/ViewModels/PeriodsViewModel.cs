using System.Collections.ObjectModel;
using System.Windows.Input;
using DutyReminder.App.Mvvm;
using DutyReminder.App.Services;
using DutyReminder.Core.Models;
using DutyReminder.Core.Services;
using DutyReminder.Core.Scheduling;

namespace DutyReminder.App.ViewModels;

public sealed class PeriodRowViewModel
{
    public PeriodRowViewModel(ReminderPeriod period, AppData data)
    {
        Period = period;
        TaskCount = data.Tasks.Count(t => t.PeriodId == period.Id);
        var days = period.EveryDay
            ? "每天"
            : period.Days.Count == 0
                ? "未选择星期"
                : string.Join("、", period.Days.OrderBy(d => ((int)d + 6) % 7)
                    .Select(d => "周" + DaySchedule.WeekdayText(d)));
        DaysText = days + (period.ExtraDates.Count > 0 ? $"，另有 {period.ExtraDates.Count} 个指定日期" : string.Empty);
    }

    public ReminderPeriod Period { get; }

    public string Id => Period.Id;

    public string Name => Period.Name;

    public string TimeRange => Period.TimeRangeText;

    public string DaysText { get; }

    public int TaskCount { get; }

    public string TaskCountText => TaskCount == 0 ? "无任务" : $"{TaskCount} 项任务";

    public bool IsEnabled => Period.IsEnabled;
}

public sealed class DayChipViewModel : ObservableObject
{
    private bool _isSelected;

    public DayChipViewModel(DayOfWeek day, string label, bool selected)
    {
        Day = day;
        Label = label;
        _isSelected = selected;
    }

    public DayOfWeek Day { get; }

    public string Label { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}

public sealed class ExtraDateItemViewModel
{
    public ExtraDateItemViewModel(DateOnly date, ICommand removeCommand)
    {
        Date = date;
        RemoveCommand = removeCommand;
    }

    public DateOnly Date { get; }

    public string Text => Date.ToString("yyyy年M月d日");

    public ICommand RemoveCommand { get; }
}

/// <summary>提醒时间段设置页面。</summary>
public sealed class PeriodsViewModel : PageViewModelBase
{
    private readonly List<int> _minutes = new() { 0, 5, 10, 15, 20, 25, 30, 35, 40, 45, 50, 55 };
    private PeriodRowViewModel? _selectedPeriod;
    private string _editName = string.Empty;
    private int _startHour;
    private int _startMinute;
    private int _endHour;
    private int _endMinute;
    private bool _everyDay = true;
    private bool _editEnabled = true;
    private bool _playSound = true;
    private bool _isCreating;
    private bool _hasSelection;
    private string _hintText = string.Empty;
    private DateOnly? _newExtraDate;
    private string _validationText = string.Empty;

    public PeriodsViewModel(AppState state, IDialogService dialogs) : base(state, dialogs)
    {
        NewCommand = new RelayCommand(StartNew);
        SaveCommand = new RelayCommand(SavePeriod);
        DeleteCommand = new RelayCommand(DeletePeriod);
        ToggleEnabledCommand = new RelayCommand(ToggleEnabled);
        AddExtraDateCommand = new RelayCommand(AddExtraDate);
        SetEveryDayCommand = new RelayCommand(() => EveryDay = true);
        SetWeekdaysCommand = new RelayCommand(() => EveryDay = false);

        Refresh();
        StartNew();
    }

    public ObservableCollection<PeriodRowViewModel> Periods { get; } = new();

    public ObservableCollection<DayChipViewModel> DayChips { get; } = new();

    public ObservableCollection<ExtraDateItemViewModel> ExtraDates { get; } = new();

    public IReadOnlyList<int> Hours { get; } = Enumerable.Range(0, 24).ToList();

    public IReadOnlyList<int> Minutes => _minutes;

    public PeriodRowViewModel? SelectedPeriod
    {
        get => _selectedPeriod;
        set
        {
            if (!SetProperty(ref _selectedPeriod, value) || value is null)
            {
                return;
            }

            IsCreating = false;
            HasSelection = true;
            LoadDraft(value.Period);
            OnPropertyChanged(nameof(IsEditing));
        }
    }

    public string EditName
    {
        get => _editName;
        set => SetProperty(ref _editName, value);
    }

    public int StartHour
    {
        get => _startHour;
        set
        {
            if (SetProperty(ref _startHour, value))
            {
                UpdateValidation();
            }
        }
    }

    public int StartMinute
    {
        get => _startMinute;
        set
        {
            if (SetProperty(ref _startMinute, value))
            {
                UpdateValidation();
            }
        }
    }

    public int EndHour
    {
        get => _endHour;
        set
        {
            if (SetProperty(ref _endHour, value))
            {
                UpdateValidation();
            }
        }
    }

    public int EndMinute
    {
        get => _endMinute;
        set
        {
            if (SetProperty(ref _endMinute, value))
            {
                UpdateValidation();
            }
        }
    }

    public bool EveryDay
    {
        get => _everyDay;
        set
        {
            if (SetProperty(ref _everyDay, value))
            {
                OnPropertyChanged(nameof(ShowDayChips));
                UpdateValidation();
            }
        }
    }

    public bool ShowDayChips => !EveryDay;

    public bool EditEnabled
    {
        get => _editEnabled;
        set => SetProperty(ref _editEnabled, value);
    }

    public bool PlaySound
    {
        get => _playSound;
        set => SetProperty(ref _playSound, value);
    }

    public bool IsCreating
    {
        get => _isCreating;
        private set
        {
            if (SetProperty(ref _isCreating, value))
            {
                OnPropertyChanged(nameof(EditorTitle));
                OnPropertyChanged(nameof(CanDelete));
                OnPropertyChanged(nameof(IsEditing));
            }
        }
    }

    public bool HasSelection
    {
        get => _hasSelection;
        private set
        {
            if (SetProperty(ref _hasSelection, value))
            {
                OnPropertyChanged(nameof(CanDelete));
            }
        }
    }

    public bool IsEditing => HasSelection || IsCreating;

    public bool CanDelete => HasSelection && !IsCreating;

    public string EditorTitle => IsCreating ? "新建提醒时间段" : "编辑提醒时间段";

    public string HintText
    {
        get => _hintText;
        private set => SetProperty(ref _hintText, value);
    }

    public string ValidationText
    {
        get => _validationText;
        private set => SetProperty(ref _validationText, value);
    }

    public DateOnly? NewExtraDate
    {
        get => _newExtraDate;
        set => SetProperty(ref _newExtraDate, value);
    }

    public string SummaryText => $"共 {Data.Periods.Count} 个时间段，已启用 {Data.EnabledPeriods.Count()} 个";

    public ICommand NewCommand { get; }

    public ICommand SaveCommand { get; }

    public ICommand DeleteCommand { get; }

    public ICommand ToggleEnabledCommand { get; }

    public ICommand AddExtraDateCommand { get; }

    public ICommand SetEveryDayCommand { get; }

    public ICommand SetWeekdaysCommand { get; }

    public override void Refresh()
    {
        var selectedId = _selectedPeriod?.Id;

        Periods.Clear();
        foreach (var period in Data.Periods.OrderBy(p => p.SortOrder).ThenBy(p => p.Start))
        {
            Periods.Add(new PeriodRowViewModel(period, Data));
        }

        if (selectedId is not null)
        {
            var same = Periods.FirstOrDefault(p => p.Id == selectedId);
            if (same is not null)
            {
                _selectedPeriod = same;
                OnPropertyChanged(nameof(SelectedPeriod));
            }
        }

        OnPropertyChanged(nameof(SummaryText));
        HintText = Data.Periods.Count == 0
            ? "还没有提醒时间段。请至少添加一个，例如「早晨 07:00 - 07:40」。"
            : string.Empty;
        UpdateValidation();
    }

    private void LoadDraft(ReminderPeriod period)
    {
        EditName = period.Name;
        StartHour = period.Start.Hour;
        EnsureMinute(period.Start.Minute);
        StartMinute = period.Start.Minute;
        EndHour = period.End.Hour;
        EnsureMinute(period.End.Minute);
        EndMinute = period.End.Minute;
        EveryDay = period.EveryDay;
        EditEnabled = period.IsEnabled;
        PlaySound = period.PlaySound;

        DayChips.Clear();
        foreach (var day in Enum.GetValues<DayOfWeek>())
        {
            DayChips.Add(new DayChipViewModel(day, "周" + DaySchedule.WeekdayText(day),
                period.Days.Contains(day)));
        }

        RebuildExtraDates(period);
        UpdateValidation();
    }

    private void RebuildExtraDates(ReminderPeriod? period)
    {
        ExtraDates.Clear();
        if (period is null)
        {
            return;
        }

        foreach (var date in period.ExtraDates.OrderBy(d => d))
        {
            ExtraDates.Add(new ExtraDateItemViewModel(date,
                new RelayCommand(() => RemoveExtraDate(period, date))));
        }
    }

    private void EnsureMinute(int minute)
    {
        if (!_minutes.Contains(minute))
        {
            _minutes.Add(minute);
            _minutes.Sort();
        }
    }

    private void StartNew()
    {
        IsCreating = true;
        HasSelection = false;
        _selectedPeriod = null;
        OnPropertyChanged(nameof(SelectedPeriod));
        EditName = "新时间段";
        StartHour = 7;
        StartMinute = 0;
        EndHour = 7;
        EndMinute = 40;
        EveryDay = true;
        EditEnabled = true;
        PlaySound = true;

        DayChips.Clear();
        foreach (var day in Enum.GetValues<DayOfWeek>())
        {
            DayChips.Add(new DayChipViewModel(day, "周" + DaySchedule.WeekdayText(day), false));
        }

        RebuildExtraDates(null);
        OnPropertyChanged(nameof(IsEditing));
        UpdateValidation();
    }

    private void SavePeriod()
    {
        var name = EditName.Trim();
        if (name.Length == 0)
        {
            Dialogs.Alert("请填写时间段名称", "例如：早晨、中午、下午。");
            return;
        }

        var start = new TimeOnly(StartHour, StartMinute);
        var end = new TimeOnly(EndHour, EndMinute);
        if (start == end)
        {
            Dialogs.Alert("时间设置有误", "开始时间和结束时间不能相同。\n\n如果要设置到次日，请让结束时间早于开始时间，例如 23:00 - 01:00。");
            return;
        }

        if (!EveryDay && DayChips.All(d => !d.IsSelected) && (ExtraDates.Count == 0))
        {
            Dialogs.Alert("请选择生效的星期", "当前设置为「指定星期生效」，但没有选择任何一天，该时间段将不会触发提醒。");
            return;
        }

        if (IsCreating || _selectedPeriod is null)
        {
            var period = new ReminderPeriod
            {
                Name = name,
                Start = start,
                End = end,
                EveryDay = EveryDay,
                IsEnabled = EditEnabled,
                PlaySound = PlaySound,
                SortOrder = Data.Periods.Count,
            };
            ApplyDays(period);
            Data.Periods.Add(period);
            Save();
            IsCreating = false;
            _selectedPeriod = new PeriodRowViewModel(period, Data);
            HasSelection = true;
            OnPropertyChanged(nameof(SelectedPeriod));
            RebuildExtraDates(period);
        }
        else
        {
            var period = _selectedPeriod.Period;
            period.Name = name;
            period.Start = start;
            period.End = end;
            period.EveryDay = EveryDay;
            period.IsEnabled = EditEnabled;
            period.PlaySound = PlaySound;
            ApplyDays(period);
            Save();
            RebuildExtraDates(period);
        }

        Refresh();
        HintText = "已保存时间段。";
        OnPropertyChanged(nameof(IsEditing));
    }

    private void ApplyDays(ReminderPeriod period)
    {
        period.Days.Clear();
        if (EveryDay)
        {
            return;
        }

        foreach (var chip in DayChips.Where(c => c.IsSelected))
        {
            period.Days.Add(chip.Day);
        }
    }

    private void DeletePeriod()
    {
        if (_selectedPeriod is null)
        {
            return;
        }

        var period = _selectedPeriod.Period;
        var taskCount = Data.Tasks.Count(t => t.PeriodId == period.Id);
        var message = $"确定要删除时间段「{period.Name}」吗？";
        if (taskCount > 0)
        {
            message += $"\n\n该时间段下有 {taskCount} 项任务，删除时间段时这些任务也会一并删除。";
        }

        message += "\n\n引用该时间段的规则会改为「适用于全部时间段」，临时调整和特殊日期中的相关引用会被清除。";
        if (!Dialogs.Confirm("删除时间段", message, "删除", "取消", true))
        {
            return;
        }

        foreach (var task in Data.Tasks.Where(t => t.PeriodId == period.Id).ToList())
        {
            Data.Tasks.Remove(task);
        }

        foreach (var rule in Data.Rules.Where(r => r.PeriodId == period.Id))
        {
            rule.PeriodId = null;
        }

        foreach (var special in Data.SpecialDates.Where(s => s.PeriodId == period.Id))
        {
            special.PeriodId = null;
        }

        foreach (var over in Data.DateOverrides.Where(o => o.PeriodId == period.Id))
        {
            over.PeriodId = null;
        }

        Data.Periods.Remove(period);
        _selectedPeriod = null;
        OnPropertyChanged(nameof(SelectedPeriod));
        HasSelection = false;
        Save();
        Refresh();
        StartNew();
        HintText = $"已删除时间段「{period.Name}」。";
    }

    private void ToggleEnabled()
    {
        if (_selectedPeriod is null)
        {
            return;
        }

        _selectedPeriod.Period.IsEnabled = !_selectedPeriod.Period.IsEnabled;
        EditEnabled = _selectedPeriod.Period.IsEnabled;
        Save();
        Refresh();
    }

    private void AddExtraDate()
    {
        if (_selectedPeriod is null)
        {
            Dialogs.Alert("请先保存时间段", "请先选择或保存一个时间段，再添加指定日期。");
            return;
        }

        if (NewExtraDate is null)
        {
            Dialogs.Alert("请选择日期", "请先选择要添加的日期。");
            return;
        }

        var date = NewExtraDate.Value;
        if (_selectedPeriod.Period.ExtraDates.Contains(date))
        {
            Dialogs.Alert("日期已存在", "这个日期已经在列表中。");
            return;
        }

        _selectedPeriod.Period.ExtraDates.Add(date);
        Save();
        RebuildExtraDates(_selectedPeriod.Period);
        NewExtraDate = null;
        Refresh();
    }

    private void RemoveExtraDate(ReminderPeriod period, DateOnly date)
    {
        period.ExtraDates.Remove(date);
        Save();
        RebuildExtraDates(period);
        Refresh();
    }

    private void UpdateValidation()
    {
        var start = new TimeOnly(StartHour, StartMinute);
        var end = new TimeOnly(EndHour, EndMinute);

        if (start == end)
        {
            ValidationText = "开始时间和结束时间相同，该时间段不会生效。";
            return;
        }

        if (end < start)
        {
            ValidationText = $"该时间段跨越午夜：{start.ToString("HH:mm")} 到次日 {end.ToString("HH:mm")}。";
            return;
        }

        ValidationText = $"该时间段每天生效时长：{(end - start).TotalMinutes:0} 分钟。";
    }
}
