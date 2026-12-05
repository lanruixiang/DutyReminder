using System.Collections.ObjectModel;
using System.Windows.Input;
using DutyReminder.App.Mvvm;
using DutyReminder.App.Services;
using DutyReminder.Core.Models;

namespace DutyReminder.App.ViewModels.Schedule;

/// <summary>临时调整中一条任务（临时增加或完全覆盖）。</summary>
public sealed class OverrideTaskRowViewModel
{
    public OverrideTaskRowViewModel(OverrideTask task, AppData data, ICommand removeCommand)
    {
        Task = task;
        RemoveCommand = removeCommand;

        var names = task.PersonIds
            .Select(id => data.FindPerson(id)?.Name)
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .ToList();

        PeopleText = names.Count == 0 ? "未指定值日生" : string.Join("、", names);
        SourceText = task.TaskId is null ? "临时任务" : "引用任务";
    }

    public OverrideTask Task { get; }

    public string Name => Task.Name;

    public string PeopleText { get; }

    public string SourceText { get; }

    public ICommand RemoveCommand { get; }
}

/// <summary>可被临时取消的常规任务。</summary>
public sealed class TaskToggleItemViewModel : ObservableObject
{
    private bool _isDisabled;

    public TaskToggleItemViewModel(DutyTask task, bool isDisabled)
    {
        Task = task;
        _isDisabled = isDisabled;
    }

    public DutyTask Task { get; }

    public string Name => Task.Name;

    public bool IsDisabled
    {
        get => _isDisabled;
        set => SetProperty(ref _isDisabled, value);
    }
}

/// <summary>临时调整列表项。</summary>
public sealed class OverrideRowViewModel
{
    public OverrideRowViewModel(DateOverride entry, AppData data)
    {
        Entry = entry;

        DateText = entry.Date.ToString("yyyy年M月d日") + " 周" +
                   DutyReminder.Core.Scheduling.DaySchedule.WeekdayText(entry.Date.DayOfWeek);
        KindText = entry.Kind == DateOverrideKind.FullOverride ? "完全覆盖" : "临时调整";
        ScopeText = string.IsNullOrEmpty(entry.PeriodId)
            ? "全部时间段"
            : data.FindPeriod(entry.PeriodId!)?.Name ?? "（时间段已删除）";

        var parts = new List<string>();
        if (entry.AddPersonIds.Count > 0)
        {
            parts.Add("增加：" + JoinNames(data, entry.AddPersonIds));
        }

        if (entry.RemovePersonIds.Count > 0)
        {
            parts.Add("移除：" + JoinNames(data, entry.RemovePersonIds));
        }

        if (entry.DisabledTaskIds.Count > 0)
        {
            parts.Add("取消任务：" + string.Join("、", entry.DisabledTaskIds
                .Select(id => data.FindTask(id)?.Name)
                .Where(n => !string.IsNullOrWhiteSpace(n))));
        }

        if (entry.Kind == DateOverrideKind.FullOverride)
        {
            parts.Add("覆盖任务：" + (entry.FullTasks.Count == 0
                ? "无"
                : string.Join("、", entry.FullTasks.Select(t => t.Name))));
        }
        else if (entry.ExtraTasks.Count > 0)
        {
            parts.Add("增加任务：" + string.Join("、", entry.ExtraTasks.Select(t => t.Name)));
        }

        SummaryText = parts.Count == 0 ? "未设置具体调整内容" : string.Join("；", parts);
        IsDisabled = !entry.IsEnabled;
    }

    public DateOverride Entry { get; }

    public string DateText { get; }

    public string KindText { get; }

    public string ScopeText { get; }

    public string SummaryText { get; }

    public bool IsDisabled { get; }

    public string StatusText => IsDisabled ? "已停用" : "生效中";

    private static string JoinNames(AppData data, IEnumerable<string> ids)
        => string.Join("、", ids
            .Select(id => data.FindPerson(id)?.Name)
            .Where(n => !string.IsNullOrWhiteSpace(n)));
}

/// <summary>指定日期的临时调整：临时加减值日生、取消任务、临时任务或完全覆盖。</summary>
public sealed class OverridesViewModel : ObservableObject
{
    private readonly AppState _state;
    private readonly IDialogService _dialogs;

    // 编辑器始终基于一个草稿对象工作：新建时草稿尚未加入数据集合。
    private DateOverride _draft = new();
    private bool _isNew = true;
    private OverrideRowViewModel? _selected;
    private DateTime? _editDate = DateTime.Today;
    private DateOverrideKind _editKind = DateOverrideKind.Adjust;
    private OptionItem? _selectedScope;
    private string _editNote = string.Empty;
    private string _newExtraTaskName = string.Empty;
    private string _newFullTaskName = string.Empty;
    private string _validationText = string.Empty;

    public OverridesViewModel(AppState state, IDialogService dialogs)
    {
        _state = state;
        _dialogs = dialogs;

        NewCommand = new RelayCommand(StartNew);
        SaveCommand = new RelayCommand(SaveEntry);
        DeleteCommand = new RelayCommand(DeleteEntry);
        AddExtraTaskCommand = new RelayCommand(AddExtraTask);
        AddFullTaskCommand = new RelayCommand(AddFullTask);

        Rebuild();
        StartNew();
    }

    /// <summary>保存后通知值日表预览刷新对应日期。</summary>
    public event EventHandler<DateOnly>? PreviewRequested;

    public ObservableCollection<OverrideRowViewModel> Items { get; } = new();

    public ObservableCollection<OptionItem> KindOptions { get; } = new()
    {
        new OptionItem("临时调整（在原安排上加减）", DateOverrideKind.Adjust),
        new OptionItem("完全覆盖（整段重新安排）", DateOverrideKind.FullOverride),
    };

    public ObservableCollection<OptionItem> ScopeOptions { get; } = new();

    public ObservableCollection<PersonChipViewModel> AddChips { get; } = new();

    public ObservableCollection<PersonChipViewModel> RemoveChips { get; } = new();

    public ObservableCollection<TaskToggleItemViewModel> TaskToggles { get; } = new();

    public ObservableCollection<PersonChipViewModel> ExtraTaskChips { get; } = new();

    public ObservableCollection<PersonChipViewModel> FullTaskChips { get; } = new();

    public ObservableCollection<OverrideTaskRowViewModel> ExtraTasks { get; } = new();

    public ObservableCollection<OverrideTaskRowViewModel> FullTasks { get; } = new();

    public OverrideRowViewModel? SelectedItem
    {
        get => _selected;
        set
        {
            if (!SetProperty(ref _selected, value))
            {
                return;
            }

            if (value is null)
            {
                StartNew();
                return;
            }

            _draft = value.Entry;
            _isNew = false;
            BindDraft();
        }
    }

    public bool HasSelection => !_isNew;

    public string EditorTitle => _isNew ? "新增临时调整" : "编辑临时调整";

    public DateTime? EditDate
    {
        get => _editDate;
        set
        {
            if (SetProperty(ref _editDate, value))
            {
                UpdateValidation();
            }
        }
    }

    public DateOverrideKind EditKind
    {
        get => _editKind;
        set
        {
            if (SetProperty(ref _editKind, value))
            {
                OnPropertyChanged(nameof(IsAdjust));
                OnPropertyChanged(nameof(IsFullOverride));
                UpdateValidation();
            }
        }
    }

    public bool IsAdjust => _editKind == DateOverrideKind.Adjust;

    public bool IsFullOverride => _editKind == DateOverrideKind.FullOverride;

    public OptionItem? SelectedScope
    {
        get => _selectedScope;
        set => SetProperty(ref _selectedScope, value);
    }

    public string EditNote
    {
        get => _editNote;
        set => SetProperty(ref _editNote, value);
    }

    public string NewExtraTaskName
    {
        get => _newExtraTaskName;
        set => SetProperty(ref _newExtraTaskName, value);
    }

    public string NewFullTaskName
    {
        get => _newFullTaskName;
        set => SetProperty(ref _newFullTaskName, value);
    }

    public string ValidationText
    {
        get => _validationText;
        private set => SetProperty(ref _validationText, value);
    }

    public ICommand NewCommand { get; }

    public ICommand SaveCommand { get; }

    public ICommand DeleteCommand { get; }

    public ICommand AddExtraTaskCommand { get; }

    public ICommand AddFullTaskCommand { get; }

    public void Rebuild()
    {
        var selectedId = _selected?.Entry.Id;

        Items.Clear();
        foreach (var entry in _state.Data.DateOverrides
                     .OrderByDescending(e => e.Date)
                     .ThenBy(e => e.Kind))
        {
            Items.Add(new OverrideRowViewModel(entry, _state.Data));
        }

        _selected = selectedId is null
            ? null
            : Items.FirstOrDefault(i => i.Entry.Id == selectedId);
        OnPropertyChanged(nameof(SelectedItem));
        OnPropertyChanged(nameof(HasSelection));
    }

    /// <summary>从值日表预览跳转过来：以该日期新建临时调整。</summary>
    public void StartForDate(DateOnly date)
    {
        StartNew();
        EditDate = date.ToDateTime(TimeOnly.MinValue);
    }

    private void StartNew()
    {
        _draft = new DateOverride();
        _isNew = true;
        _selected = null;
        OnPropertyChanged(nameof(SelectedItem));
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(EditorTitle));
        BindDraft();
    }

    private void BuildScopeOptions(string? currentId)
    {
        ScopeOptions.Clear();
        ScopeOptions.Add(new OptionItem("全部时间段", string.Empty));
        foreach (var period in _state.Data.Periods.OrderBy(p => p.Start))
        {
            ScopeOptions.Add(new OptionItem(period.Name, period.Id));
        }

        _selectedScope = ScopeOptions.FirstOrDefault(o => (string)o.Value == (currentId ?? string.Empty))
                         ?? ScopeOptions[0];
        OnPropertyChanged(nameof(SelectedScope));
    }

    private void BindDraft()
    {
        BuildScopeOptions(_draft.PeriodId);

        TaskToggles.Clear();
        var disabled = new HashSet<string>(_draft.DisabledTaskIds, StringComparer.Ordinal);
        foreach (var task in _state.Data.Tasks.Where(t => t.IsEnabled).OrderBy(t => t.SortOrder))
        {
            TaskToggles.Add(new TaskToggleItemViewModel(task, disabled.Contains(task.Id)));
        }

        FillChips(AddChips, _draft.AddPersonIds);
        FillChips(RemoveChips, _draft.RemovePersonIds);
        FillChips(ExtraTaskChips, null);
        FillChips(FullTaskChips, null);

        _editDate = _draft.Date.ToDateTime(TimeOnly.MinValue);
        _editKind = _draft.Kind;
        _editNote = _draft.Note ?? string.Empty;
        _newExtraTaskName = string.Empty;
        _newFullTaskName = string.Empty;

        OnPropertyChanged(nameof(EditDate));
        OnPropertyChanged(nameof(EditKind));
        OnPropertyChanged(nameof(IsAdjust));
        OnPropertyChanged(nameof(IsFullOverride));
        OnPropertyChanged(nameof(EditNote));
        OnPropertyChanged(nameof(NewExtraTaskName));
        OnPropertyChanged(nameof(NewFullTaskName));

        BuildTaskRows();
        UpdateValidation();
    }

    private void FillChips(ObservableCollection<PersonChipViewModel> target, IEnumerable<string>? selected)
    {
        target.Clear();
        foreach (var chip in PersonChipHelper.Create(_state.Data, selected))
        {
            target.Add(chip);
        }
    }

    private void BuildTaskRows()
    {
        ExtraTasks.Clear();
        FullTasks.Clear();

        var removeCommand = new RelayCommand(RemoveTaskRow);
        foreach (var task in _draft.ExtraTasks)
        {
            ExtraTasks.Add(new OverrideTaskRowViewModel(task, _state.Data, removeCommand));
        }

        foreach (var task in _draft.FullTasks)
        {
            FullTasks.Add(new OverrideTaskRowViewModel(task, _state.Data, removeCommand));
        }
    }

    private void UpdateValidation()
    {
        ValidationText = EditDate is null ? "请选择调整日期。" : string.Empty;
    }

    private void AddExtraTask()
    {
        var name = string.IsNullOrWhiteSpace(NewExtraTaskName) ? "临时任务" : NewExtraTaskName.Trim();
        var people = PersonChipHelper.Selected(ExtraTaskChips);
        if (people.Count == 0)
        {
            ValidationText = "临时增加的任务需要至少指定一名值日生。";
            return;
        }

        var task = new OverrideTask { Name = name };
        foreach (var id in people)
        {
            task.PersonIds.Add(id);
        }

        _draft.ExtraTasks.Add(task);
        NewExtraTaskName = string.Empty;
        PersonChipHelper.Apply(ExtraTaskChips, Array.Empty<string>());
        BuildTaskRows();
        ValidationText = string.Empty;
    }

    private void AddFullTask()
    {
        var name = string.IsNullOrWhiteSpace(NewFullTaskName) ? "值日任务" : NewFullTaskName.Trim();
        var people = PersonChipHelper.Selected(FullTaskChips);
        if (people.Count == 0)
        {
            ValidationText = "覆盖任务需要至少指定一名值日生。";
            return;
        }

        var task = new OverrideTask { Name = name };
        foreach (var id in people)
        {
            task.PersonIds.Add(id);
        }

        _draft.FullTasks.Add(task);
        NewFullTaskName = string.Empty;
        PersonChipHelper.Apply(FullTaskChips, Array.Empty<string>());
        BuildTaskRows();
        ValidationText = string.Empty;
    }

    private void RemoveTaskRow(object? parameter)
    {
        if (parameter is not OverrideTaskRowViewModel row)
        {
            return;
        }

        _draft.ExtraTasks.Remove(row.Task);
        _draft.FullTasks.Remove(row.Task);
        BuildTaskRows();
    }

    private void SaveEntry()
    {
        if (EditDate is null)
        {
            ValidationText = "请选择调整日期。";
            return;
        }

        var date = DateOnly.FromDateTime(EditDate.Value);
        var scopeId = SelectedScope?.Value as string;
        if (string.IsNullOrEmpty(scopeId))
        {
            scopeId = null;
        }

        var duplicate = _state.Data.DateOverrides.FirstOrDefault(o =>
            !ReferenceEquals(o, _draft) &&
            o.Date == date &&
            o.Kind == EditKind &&
            string.Equals(o.PeriodId, scopeId, StringComparison.Ordinal));

        if (duplicate is not null)
        {
            ValidationText = "同一天、同一时间段已经存在相同类型的临时调整，请先编辑或删除原有记录。";
            return;
        }

        if (EditKind == DateOverrideKind.FullOverride && _draft.FullTasks.Count == 0)
        {
            ValidationText = "完全覆盖需要至少添加一条任务。";
            return;
        }

        if (EditKind == DateOverrideKind.Adjust &&
            PersonChipHelper.Selected(AddChips).Count == 0 &&
            _draft.ExtraTasks.Count == 0)
        {
            // 仅取消任务也是合法调整，这里只在完全没有内容时提示
            var hasRemoval = PersonChipHelper.Selected(RemoveChips).Count > 0 || TaskToggles.Any(t => t.IsDisabled);
            if (!hasRemoval)
            {
                ValidationText = "临时调整至少需要增加/移除值日生、取消任务或增加临时任务中的一项。";
                return;
            }
        }

        if (_isNew)
        {
            _state.Data.DateOverrides.Add(_draft);
            _isNew = false;
        }

        _draft.Date = date;
        _draft.Kind = EditKind;
        _draft.PeriodId = scopeId;
        _draft.Note = string.IsNullOrWhiteSpace(EditNote) ? null : EditNote.Trim();
        _draft.IsEnabled = true;

        if (EditKind == DateOverrideKind.Adjust)
        {
            Replace(_draft.AddPersonIds, PersonChipHelper.Selected(AddChips));
            Replace(_draft.RemovePersonIds, PersonChipHelper.Selected(RemoveChips));
            Replace(_draft.DisabledTaskIds, TaskToggles.Where(t => t.IsDisabled).Select(t => t.Task.Id).ToList());
        }
        else
        {
            _draft.AddPersonIds.Clear();
            _draft.RemovePersonIds.Clear();
            _draft.DisabledTaskIds.Clear();
        }

        _state.MarkDirty();
        Rebuild();

        var row = Items.FirstOrDefault(i => i.Entry.Id == _draft.Id);
        if (row is not null)
        {
            _selected = row;
            OnPropertyChanged(nameof(SelectedItem));
            OnPropertyChanged(nameof(HasSelection));
            OnPropertyChanged(nameof(EditorTitle));
        }

        BindDraft();
        ValidationText = string.Empty;
        PreviewRequested?.Invoke(this, date);
    }

    private void DeleteEntry()
    {
        if (_isNew)
        {
            _dialogs.Alert("未选择临时调整", "请先在列表中选择要删除的临时调整。");
            return;
        }

        if (!_dialogs.Confirm("删除临时调整",
                $"确定要删除 {_draft.Date:yyyy年M月d日} 的临时调整吗？删除后将恢复按值日规则计算。",
                "删除", "取消", danger: true))
        {
            return;
        }

        _state.Data.DateOverrides.Remove(_draft);
        _state.MarkDirty();
        Rebuild();
        StartNew();
    }

    private static void Replace(ObservableCollection<string> target, IEnumerable<string> values)
    {
        target.Clear();
        foreach (var value in values)
        {
            target.Add(value);
        }
    }
}
