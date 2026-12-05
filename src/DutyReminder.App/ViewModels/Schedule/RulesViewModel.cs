using System.Collections.ObjectModel;
using System.Windows.Input;
using DutyReminder.App.Mvvm;
using DutyReminder.App.Services;
using DutyReminder.Core.Models;
using DutyReminder.Core.Scheduling;
using DutyReminder.Core.Services;

namespace DutyReminder.App.ViewModels.Schedule;

public sealed class RuleRowViewModel
{
    public RuleRowViewModel(DutyRule rule, AppData data, SchoolCalendar calendar)
    {
        Rule = rule;
        var scope = string.IsNullOrEmpty(rule.PeriodId)
            ? "全部时间段"
            : data.FindPeriod(rule.PeriodId)?.Name ?? "（时间段已删除）";
        ScopeText = scope;
        TypeText = rule.Type switch
        {
            DutyRuleType.Weekly => "固定星期",
            DutyRuleType.Rotation => "循环轮换",
            _ => "按日期",
        };
        SummaryText = RuleSummaryBuilder.Build(rule, data, calendar);
    }

    public DutyRule Rule { get; }

    public string Id => Rule.Id;

    public string Name => Rule.Name;

    public string TypeText { get; }

    public string ScopeText { get; }

    public string SummaryText { get; }

    public bool IsEnabled => Rule.IsEnabled;

    public string StatusText => Rule.IsEnabled ? "启用" : "停用";
}

public sealed class WeeklyDayEditViewModel
{
    public WeeklyDayEditViewModel(DayOfWeek day, IEnumerable<PersonChipViewModel> chips)
    {
        Day = day;
        Label = "周" + DaySchedule.WeekdayText(day);
        Chips = new ObservableCollection<PersonChipViewModel>(chips);
    }

    public DayOfWeek Day { get; }

    public string Label { get; }

    public ObservableCollection<PersonChipViewModel> Chips { get; }

    public bool HasPeople => Chips.Any(c => c.IsSelected);

    public string SelectedText
    {
        get
        {
            var names = Chips.Where(c => c.IsSelected).Select(c => c.Name).ToList();
            return names.Count == 0 ? "未设置" : string.Join("、", names);
        }
    }
}

public sealed class RotationGroupEditViewModel : ObservableObject
{
    private string _label;

    public RotationGroupEditViewModel(int number, IEnumerable<PersonChipViewModel> chips, string id)
    {
        Id = id;
        _label = $"第 {number} 组";
        Chips = new ObservableCollection<PersonChipViewModel>(chips);
    }

    public string Id { get; }

    public string Label
    {
        get => _label;
        set => SetProperty(ref _label, value);
    }

    public ObservableCollection<PersonChipViewModel> Chips { get; }

    public string PeopleText
    {
        get
        {
            var names = Chips.Where(c => c.IsSelected).Select(c => c.Name).ToList();
            return names.Count == 0 ? "（空分组）" : string.Join("、", names);
        }
    }

    public List<string> SelectedIds => Chips.Where(c => c.IsSelected).Select(c => c.Id).ToList();
}

public sealed class FixedDateEditViewModel
{
    public FixedDateEditViewModel(FixedDateAssignment entry, AppData data, ICommand removeCommand)
    {
        Entry = entry;
        RemoveCommand = removeCommand;
        var names = entry.PersonIds
            .Select(id => data.FindPerson(id)?.Name)
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .ToList();
        PeopleText = names.Count == 0 ? "未设置值日生" : string.Join("、", names);
    }

    public FixedDateAssignment Entry { get; }

    public string Text => Entry.Date.ToString("yyyy年M月d日") + " 周" +
                          DaySchedule.WeekdayText(Entry.Date.DayOfWeek);

    public string PeopleText { get; }

    public ICommand RemoveCommand { get; }
}

/// <summary>值日规则编辑页面。</summary>
public sealed class RulesViewModel : ObservableObject
{
    private readonly AppState _state;
    private readonly IDialogService _dialogs;
    private RuleRowViewModel? _selectedRule;
    private string _editName = string.Empty;
    private DutyRuleType _editType = DutyRuleType.Weekly;
    private OptionItem? _selectedScope;
    private bool _editEnabled = true;
    private bool _isCreating;
    private bool _hasSelection;
    private string _hintText = string.Empty;
    private DateTime? _anchorDate = DateTime.Today;
    private RotationCycleMode _cycleMode = RotationCycleMode.SchoolDays;
    private int _intervalDays = 1;
    private RotationGroupEditViewModel? _selectedGroup;
    private int _autoGroupSize = 2;
    private DateTime? _newFixedDate = DateTime.Today;
    private string _newFixedDateHint = string.Empty;

    public RulesViewModel(AppState state, IDialogService dialogs)
    {
        _state = state;
        _dialogs = dialogs;

        NewCommand = new RelayCommand(StartNew);
        SaveCommand = new RelayCommand(SaveRule);
        DeleteCommand = new RelayCommand(DeleteRule);
        ToggleEnabledCommand = new RelayCommand(ToggleEnabled);
        AddGroupCommand = new RelayCommand(AddGroup);
        DeleteGroupCommand = new RelayCommand(DeleteGroup);
        AutoGroupCommand = new RelayCommand(AutoGroup);
        AddFixedDateCommand = new RelayCommand(AddFixedDate);
        MoveUpCommand = new RelayCommand(() => Move(-1));
        MoveDownCommand = new RelayCommand(() => Move(1));
        ClearWeeklyCommand = new RelayCommand(ClearWeekly);

        Refresh();
        StartNew();
    }

    public ObservableCollection<RuleRowViewModel> Rules { get; } = new();

    public ObservableCollection<OptionItem> TypeOptions { get; } = new()
    {
        new OptionItem("固定星期规则", DutyRuleType.Weekly),
        new OptionItem("循环轮换 / 周期规则", DutyRuleType.Rotation),
        new OptionItem("按日期规则", DutyRuleType.FixedDate),
    };

    public ObservableCollection<OptionItem> CycleOptions { get; } = new()
    {
        new OptionItem("按上课日轮换（自动跳过周末和节假日）", RotationCycleMode.SchoolDays),
        new OptionItem("按自然日轮换（周末和节假日也占用轮换位置）", RotationCycleMode.CalendarDays),
    };

    public ObservableCollection<OptionItem> ScopeOptions { get; } = new();

    public ObservableCollection<WeeklyDayEditViewModel> WeeklyDays { get; } = new();

    public ObservableCollection<RotationGroupEditViewModel> RotationGroups { get; } = new();

    public ObservableCollection<FixedDateEditViewModel> FixedDates { get; } = new();

    public ObservableCollection<PersonChipViewModel> FixedDateChips { get; } = new();

    public RuleRowViewModel? SelectedRule
    {
        get => _selectedRule;
        set
        {
            if (!SetProperty(ref _selectedRule, value) || value is null)
            {
                return;
            }

            IsCreating = false;
            HasSelection = true;
            LoadDraft(value.Rule);
            OnPropertyChanged(nameof(IsEditing));
        }
    }

    public string EditName
    {
        get => _editName;
        set => SetProperty(ref _editName, value);
    }

    public DutyRuleType EditType
    {
        get => _editType;
        set
        {
            if (SetProperty(ref _editType, value))
            {
                OnPropertyChanged(nameof(ShowWeekly));
                OnPropertyChanged(nameof(ShowRotation));
                OnPropertyChanged(nameof(ShowFixedDates));
            }
        }
    }

    public OptionItem? SelectedScope
    {
        get => _selectedScope;
        set => SetProperty(ref _selectedScope, value);
    }

    public bool EditEnabled
    {
        get => _editEnabled;
        set => SetProperty(ref _editEnabled, value);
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

    public bool IsEditing => IsCreating || HasSelection;

    public bool CanDelete => HasSelection && !IsCreating;

    public string EditorTitle => IsCreating ? "新建值日规则" : "编辑值日规则";

    public bool ShowWeekly => EditType == DutyRuleType.Weekly;

    public bool ShowRotation => EditType == DutyRuleType.Rotation;

    public bool ShowFixedDates => EditType == DutyRuleType.FixedDate;

    public DateTime? AnchorDate
    {
        get => _anchorDate;
        set
        {
            if (SetProperty(ref _anchorDate, value))
            {
                OnPropertyChanged(nameof(AnchorHint));
            }
        }
    }

    public string AnchorHint
    {
        get
        {
            if (AnchorDate is null)
            {
                return "未设置起始日期时，轮换位置会随日期变化，不建议这样使用。";
            }

            var date = DateOnly.FromDateTime(AnchorDate.Value);
            return $"轮换从现在开始按顺序进行：{date:M月d日}（周{DaySchedule.WeekdayText(date.DayOfWeek)}）为第 1 组值日。修改起始日期会改变后续所有轮换。";
        }
    }

    public RotationCycleMode CycleMode
    {
        get => _cycleMode;
        set
        {
            if (SetProperty(ref _cycleMode, value))
            {
                OnPropertyChanged(nameof(SelectedCycleOption));
            }
        }
    }

    public OptionItem? SelectedCycleOption
    {
        get => CycleOptions.FirstOrDefault(o => o.Value is RotationCycleMode m && m == CycleMode);
        set
        {
            if (value?.Value is RotationCycleMode mode)
            {
                CycleMode = mode;
            }
        }
    }

    public int IntervalDays
    {
        get => _intervalDays;
        set
        {
            if (SetProperty(ref _intervalDays, Math.Clamp(value, 1, 30)))
            {
                OnPropertyChanged(nameof(IntervalText));
            }
        }
    }

    public string IntervalText => CycleMode == RotationCycleMode.SchoolDays
        ? (_intervalDays <= 1 ? "每个上课日轮换一次" : $"每 {_intervalDays} 个上课日轮换一次")
        : (_intervalDays <= 1 ? "每天轮换一次" : $"每 {_intervalDays} 天轮换一次");

    public RotationGroupEditViewModel? SelectedGroup
    {
        get => _selectedGroup;
        set
        {
            if (SetProperty(ref _selectedGroup, value))
            {
                OnPropertyChanged(nameof(CanDeleteGroup));
                OnPropertyChanged(nameof(SelectedGroupPeople));
            }
        }
    }

    public bool CanDeleteGroup => SelectedGroup is not null;

    public string SelectedGroupPeople => SelectedGroup is null ? string.Empty : SelectedGroup.PeopleText;

    public int AutoGroupSize
    {
        get => _autoGroupSize;
        set => SetProperty(ref _autoGroupSize, Math.Clamp(value, 1, 10));
    }

    public DateTime? NewFixedDate
    {
        get => _newFixedDate;
        set => SetProperty(ref _newFixedDate, value);
    }

    public string NewFixedDateHint
    {
        get => _newFixedDateHint;
        private set => SetProperty(ref _newFixedDateHint, value);
    }

    public string HintText
    {
        get => _hintText;
        private set => SetProperty(ref _hintText, value);
    }

    public string SummaryText => $"共 {_state.Data.Rules.Count} 条规则，已启用 {_state.Data.Rules.Count(r => r.IsEnabled)} 条";

    public ICommand NewCommand { get; }

    public ICommand SaveCommand { get; }

    public ICommand DeleteCommand { get; }

    public ICommand ToggleEnabledCommand { get; }

    public ICommand AddGroupCommand { get; }

    public ICommand DeleteGroupCommand { get; }

    public ICommand AutoGroupCommand { get; }

    public ICommand AddFixedDateCommand { get; }

    public ICommand MoveUpCommand { get; }

    public ICommand MoveDownCommand { get; }

    public ICommand ClearWeeklyCommand { get; }

    public void Refresh()
    {
        var selectedId = _selectedRule?.Id;
        var calendar = _state.CreateCalendar();

        Rules.Clear();
        foreach (var rule in _state.Data.Rules.OrderBy(r => r.SortOrder).ThenBy(r => r.Name))
        {
            Rules.Add(new RuleRowViewModel(rule, _state.Data, calendar));
        }

        ScopeOptions.Clear();
        ScopeOptions.Add(new OptionItem("适用于全部时间段", string.Empty));
        foreach (var period in _state.Data.Periods.OrderBy(p => p.SortOrder))
        {
            ScopeOptions.Add(new OptionItem("只适用于：" + period.Name, period.Id));
        }

        var scopeId = _selectedScope?.Value as string;
        _selectedScope = ScopeOptions.FirstOrDefault(o =>
                            string.Equals((string)o.Value, scopeId ?? string.Empty, StringComparison.Ordinal))
                        ?? ScopeOptions.FirstOrDefault();
        OnPropertyChanged(nameof(SelectedScope));

        if (selectedId is not null)
        {
            var same = Rules.FirstOrDefault(r => r.Id == selectedId);
            if (same is not null)
            {
                _selectedRule = same;
                OnPropertyChanged(nameof(SelectedRule));
            }
        }

        OnPropertyChanged(nameof(SummaryText));
        HintText = _state.Data.Rules.Count == 0
            ? "还没有值日规则。点击「新建规则」选择一种规则类型，程序会自动计算每天的值日生。"
            : string.Empty;
        RefreshFixedDateHint();
    }

    private void StartNew()
    {
        IsCreating = true;
        HasSelection = false;
        _selectedRule = null;
        OnPropertyChanged(nameof(SelectedRule));
        EditName = "新值日规则";
        EditType = DutyRuleType.Weekly;
        EditEnabled = true;
        SelectedScope = ScopeOptions.FirstOrDefault();
        AnchorDate = DateTime.Today;
        CycleMode = RotationCycleMode.SchoolDays;
        IntervalDays = 1;
        AutoGroupSize = 2;
        NewFixedDate = DateTime.Today;

        BuildWeeklyDays();
        BuildRotationGroups(null);
        BuildFixedDates(null);
        BuildFixedDateChips(null);
        OnPropertyChanged(nameof(IsEditing));
    }

    private void LoadDraft(DutyRule rule)
    {
        EditName = rule.Name;
        EditType = rule.Type;
        EditEnabled = rule.IsEnabled;
        SelectedScope = ScopeOptions.FirstOrDefault(o =>
                            string.Equals(o.Value as string, rule.PeriodId ?? string.Empty, StringComparison.Ordinal))
                        ?? ScopeOptions.FirstOrDefault();

        AnchorDate = rule.AnchorDate?.ToDateTime(TimeOnly.MinValue) ?? DateTime.Today;
        CycleMode = rule.CycleMode;
        IntervalDays = rule.IntervalDays;

        BuildWeeklyDays(rule);
        BuildRotationGroups(rule);
        BuildFixedDates(rule);
        BuildFixedDateChips(null);
        OnPropertyChanged(nameof(ShowWeekly));
        OnPropertyChanged(nameof(ShowRotation));
        OnPropertyChanged(nameof(ShowFixedDates));
    }

    private void BuildWeeklyDays(DutyRule? rule = null)
    {
        WeeklyDays.Clear();
        foreach (var day in Enum.GetValues<DayOfWeek>())
        {
            var existing = rule?.Weekly.FirstOrDefault(w => w.DayOfWeek == day);
            var chips = PersonChipHelper.Create(_state.Data, existing?.PersonIds);
            WeeklyDays.Add(new WeeklyDayEditViewModel(day, chips));
        }
    }

    private void BuildRotationGroups(DutyRule? rule)
    {
        RotationGroups.Clear();
        var groups = rule?.RotationGroups ?? new ObservableCollection<RotationGroup>();
        var number = 1;
        foreach (var group in groups)
        {
            RotationGroups.Add(new RotationGroupEditViewModel(number++,
                PersonChipHelper.Create(_state.Data, group.PersonIds), group.Id));
        }

        SelectedGroup = RotationGroups.FirstOrDefault();
        OnPropertyChanged(nameof(SelectedGroup));
    }

    private void BuildFixedDates(DutyRule? rule)
    {
        FixedDates.Clear();
        if (rule is null)
        {
            return;
        }

        foreach (var entry in rule.FixedDates.OrderBy(f => f.Date))
        {
            FixedDates.Add(new FixedDateEditViewModel(entry, _state.Data,
                new RelayCommand(() => RemoveFixedDate(entry))));
        }
    }

    private void BuildFixedDateChips(IEnumerable<string>? selected)
    {
        FixedDateChips.Clear();
        foreach (var chip in PersonChipHelper.Create(_state.Data, selected))
        {
            FixedDateChips.Add(chip);
        }
    }

    private void SaveRule()
    {
        var name = EditName.Trim();
        if (name.Length == 0)
        {
            _dialogs.Alert("请填写规则名称", "例如：按星期值日、两人轮换。");
            return;
        }

        var periodId = SelectedScope?.Value as string;
        if (!string.IsNullOrEmpty(periodId) && _state.Data.FindPeriod(periodId) is null)
        {
            _dialogs.Alert("时间段无效", "所选的时间段已被删除，请重新选择。");
            return;
        }

        if (EditType == DutyRuleType.Weekly && WeeklyDays.All(d => !d.HasPeople))
        {
            _dialogs.Alert("请设置值日生", "固定星期规则至少需要为某一天选择值日生。");
            return;
        }

        if (EditType == DutyRuleType.Rotation && RotationGroups.Count == 0)
        {
            _dialogs.Alert("请添加轮换分组", "循环轮换规则至少需要一个分组。可以使用「按人数自动分组」。");
            return;
        }

        if (EditType == DutyRuleType.Rotation && RotationGroups.Any(g => g.SelectedIds.Count == 0))
        {
            if (!_dialogs.Confirm("存在空分组", "有分组没有选择任何值日生，这些天将没有值日生。是否继续保存？", "继续", "返回修改"))
            {
                return;
            }
        }

        if (EditType == DutyRuleType.FixedDate && FixedDates.Count == 0)
        {
            _dialogs.Alert("请添加日期", "按日期规则需要至少添加一个指定日期。");
            return;
        }

        if (EditType == DutyRuleType.Rotation && AnchorDate is null)
        {
            _dialogs.Alert("请设置起始日期", "循环轮换必须指定起始日期，否则轮换位置会不稳定。");
            return;
        }

        DutyRule rule;
        if (IsCreating || _selectedRule is null)
        {
            rule = new DutyRule { SortOrder = _state.Data.Rules.Count };
            _state.Data.Rules.Add(rule);
            IsCreating = false;
            HasSelection = true;
        }
        else
        {
            rule = _selectedRule.Rule;
        }

        rule.Name = name;
        rule.Type = EditType;
        rule.PeriodId = string.IsNullOrEmpty(periodId) ? null : periodId;
        rule.IsEnabled = EditEnabled;
        rule.AnchorDate = AnchorDate is null ? null : DateOnly.FromDateTime(AnchorDate.Value);
        rule.CycleMode = CycleMode;
        rule.IntervalDays = IntervalDays;

        rule.Weekly.Clear();
        foreach (var day in WeeklyDays)
        {
            var ids = day.Chips.Where(c => c.IsSelected).Select(c => c.Id).ToList();
            if (ids.Count == 0)
            {
                continue;
            }

            var entry = new WeeklyAssignment { DayOfWeek = day.Day };
            foreach (var id in ids)
            {
                entry.PersonIds.Add(id);
            }

            rule.Weekly.Add(entry);
        }

        rule.RotationGroups.Clear();
        foreach (var group in RotationGroups)
        {
            var entry = new RotationGroup { Id = group.Id };
            foreach (var id in group.SelectedIds)
            {
                entry.PersonIds.Add(id);
            }

            rule.RotationGroups.Add(entry);
        }

        rule.FixedDates.Clear();
        foreach (var entry in FixedDates)
        {
            var target = new FixedDateAssignment { Date = entry.Entry.Date, Note = entry.Entry.Note };
            foreach (var id in entry.Entry.PersonIds)
            {
                target.PersonIds.Add(id);
            }

            rule.FixedDates.Add(target);
        }

        _state.MarkDirty();
        Refresh();
        _selectedRule = Rules.FirstOrDefault(r => r.Id == rule.Id);
        OnPropertyChanged(nameof(SelectedRule));
        HintText = "规则已保存。请到「预览」检查最近几天的值日安排是否符合预期。";
    }

    private void DeleteRule()
    {
        if (_selectedRule is null)
        {
            return;
        }

        if (!_dialogs.Confirm("删除规则", $"确定要删除规则「{_selectedRule.Name}」吗？删除后值日安排会立即按剩余规则重新计算。",
                "删除", "取消", true))
        {
            return;
        }

        var rule = _selectedRule.Rule;
        _state.Data.Rules.Remove(rule);
        _selectedRule = null;
        OnPropertyChanged(nameof(SelectedRule));
        HasSelection = false;
        _state.MarkDirty();
        Refresh();
        StartNew();
    }

    private void ToggleEnabled()
    {
        if (_selectedRule is null)
        {
            return;
        }

        _selectedRule.Rule.IsEnabled = !_selectedRule.Rule.IsEnabled;
        EditEnabled = _selectedRule.Rule.IsEnabled;
        _state.MarkDirty();
        Refresh();
    }

    private void Move(int direction)
    {
        if (_selectedRule is null)
        {
            return;
        }

        var ordered = _state.Data.Rules.OrderBy(r => r.SortOrder).ThenBy(r => r.Name).ToList();
        var index = ordered.IndexOf(_selectedRule.Rule);
        var target = index + direction;
        if (index < 0 || target < 0 || target >= ordered.Count)
        {
            return;
        }

        (ordered[index], ordered[target]) = (ordered[target], ordered[index]);
        for (var i = 0; i < ordered.Count; i++)
        {
            ordered[i].SortOrder = i;
        }

        _state.MarkDirty();
        Refresh();
    }

    private void AddGroup()
    {
        var number = RotationGroups.Count + 1;
        var group = new RotationGroupEditViewModel(number, PersonChipHelper.Create(_state.Data, null),
            Guid.NewGuid().ToString("N"));
        RotationGroups.Add(group);
        SelectedGroup = group;
        OnPropertyChanged(nameof(SelectedGroup));
    }

    private void DeleteGroup()
    {
        if (SelectedGroup is null)
        {
            return;
        }

        var index = RotationGroups.IndexOf(SelectedGroup);
        RotationGroups.Remove(SelectedGroup);
        RenumberGroups();
        SelectedGroup = RotationGroups.Count == 0 ? null : RotationGroups[Math.Min(index, RotationGroups.Count - 1)];
        OnPropertyChanged(nameof(SelectedGroup));
    }

    private void RenumberGroups()
    {
        for (var i = 0; i < RotationGroups.Count; i++)
        {
            RotationGroups[i].Label = $"第 {i + 1} 组";
        }
    }

    private void AutoGroup()
    {
        var people = _state.Data.ActivePeople.ToList();
        if (people.Count == 0)
        {
            _dialogs.Alert("没有可分组的值日生", "请先到「人员管理」添加值日生。");
            return;
        }

        if (RotationGroups.Count > 0)
        {
            if (!_dialogs.Confirm("重新分组", "自动分组会替换当前所有分组，确定继续吗？", "重新分组", "取消"))
            {
                return;
            }
        }

        var size = Math.Max(1, AutoGroupSize);
        RotationGroups.Clear();
        var number = 1;
        for (var i = 0; i < people.Count; i += size)
        {
            var members = people.Skip(i).Take(size).Select(p => p.Id).ToList();
            RotationGroups.Add(new RotationGroupEditViewModel(number++,
                PersonChipHelper.Create(_state.Data, members), Guid.NewGuid().ToString("N")));
        }

        SelectedGroup = RotationGroups.FirstOrDefault();
        OnPropertyChanged(nameof(SelectedGroup));
        HintText = $"已按每组 {size} 人分为 {RotationGroups.Count} 组。请设置起始日期后保存规则。";
    }

    private void AddFixedDate()
    {
        if (NewFixedDate is null)
        {
            _dialogs.Alert("请选择日期", "请先选择要指定的日期。");
            return;
        }

        var ids = FixedDateChips.Where(c => c.IsSelected).Select(c => c.Id).ToList();
        if (ids.Count == 0)
        {
            _dialogs.Alert("请选择值日生", "请选择这一天由谁值日。");
            return;
        }

        var date = DateOnly.FromDateTime(NewFixedDate.Value);
        var existing = FixedDates.FirstOrDefault(f => f.Entry.Date == date);
        if (existing is not null)
        {
            FixedDates.Remove(existing);
        }

        var entry = new FixedDateAssignment { Date = date };
        foreach (var id in ids)
        {
            entry.PersonIds.Add(id);
        }

        FixedDates.Add(new FixedDateEditViewModel(entry, _state.Data,
            new RelayCommand(() => RemoveFixedDate(entry))));
        BuildFixedDateChips(null);
        RefreshFixedDateHint();
        HintText = "已添加到指定日期列表，记得点击「保存规则」。";
    }

    private void RemoveFixedDate(FixedDateAssignment entry)
    {
        var item = FixedDates.FirstOrDefault(f => f.Entry == entry);
        if (item is not null)
        {
            FixedDates.Remove(item);
            RefreshFixedDateHint();
        }
    }

    private void RefreshFixedDateHint()
    {
        NewFixedDateHint = FixedDates.Count == 0
            ? "尚未添加任何指定日期。"
            : $"已添加 {FixedDates.Count} 个指定日期。";
    }

    private void ClearWeekly()
    {
        foreach (var day in WeeklyDays)
        {
            foreach (var chip in day.Chips)
            {
                chip.IsSelected = false;
            }
        }

        HintText = "已清空所有星期的选择，记得点击「保存规则」。";
    }
}
