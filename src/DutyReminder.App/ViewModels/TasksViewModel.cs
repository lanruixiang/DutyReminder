using System.Collections.ObjectModel;
using System.Windows.Input;
using DutyReminder.App.Mvvm;
using DutyReminder.App.Services;
using DutyReminder.Core.Models;

namespace DutyReminder.App.ViewModels;

public sealed class TaskRowViewModel
{
    public TaskRowViewModel(DutyTask task, AppData data)
    {
        Task = task;
        var period = data.FindPeriod(task.PeriodId);
        PeriodName = period?.Name ?? "（时间段已删除）";
        var names = task.AssigneeIds
            .Select(id => data.FindPerson(id)?.Name)
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .ToList();
        AssigneeText = task.Assignment == TaskAssignmentMode.FromRule
            ? "由值日规则自动分配"
            : names.Count == 0
                ? "固定值日生（未选择）"
                : "固定：" + string.Join("、", names);
    }

    public DutyTask Task { get; }

    public string Id => Task.Id;

    public string Name => Task.Name;

    public string PeriodName { get; }

    public string Description => string.IsNullOrWhiteSpace(Task.Description) ? "—" : Task.Description;

    public string AssigneeText { get; }

    public bool IsEnabled => Task.IsEnabled;

    public string StatusText => Task.IsEnabled ? "启用" : "停用";
}

/// <summary>任务管理页面。</summary>
public sealed class TasksViewModel : PageViewModelBase
{
    private TaskRowViewModel? _selectedTask;
    private string _editName = string.Empty;
    private string _editDescription = string.Empty;
    private ReminderPeriod? _editPeriod;
    private bool _editEnabled = true;
    private bool _useRuleAssignment = true;
    private bool _isCreating;
    private bool _hasSelection;
    private string _hintText = string.Empty;

    public TasksViewModel(AppState state, IDialogService dialogs) : base(state, dialogs)
    {
        NewCommand = new RelayCommand(StartNew);
        SaveCommand = new RelayCommand(SaveTask);
        DeleteCommand = new RelayCommand(DeleteTask);
        ToggleEnabledCommand = new RelayCommand(ToggleEnabled);
        MoveUpCommand = new RelayCommand(() => Move(-1));
        MoveDownCommand = new RelayCommand(() => Move(1));
        AddPersonCommand = new RelayCommand(() => Dialogs.Alert("人员管理", "请到「人员管理」页面添加值日生。"));

        Refresh();
        StartNew();
    }

    public ObservableCollection<TaskRowViewModel> Tasks { get; } = new();

    public ObservableCollection<ReminderPeriod> Periods { get; } = new();

    public ObservableCollection<PersonChipViewModel> AssigneeChips { get; } = new();

    public TaskRowViewModel? SelectedTask
    {
        get => _selectedTask;
        set
        {
            if (!SetProperty(ref _selectedTask, value) || value is null)
            {
                return;
            }

            IsCreating = false;
            HasSelection = true;
            EditName = value.Task.Name;
            EditDescription = value.Task.Description ?? string.Empty;
            EditPeriod = Data.FindPeriod(value.Task.PeriodId);
            EditEnabled = value.Task.IsEnabled;
            UseRuleAssignment = value.Task.Assignment == TaskAssignmentMode.FromRule;
            LoadChips(value.Task.AssigneeIds);
            OnPropertyChanged(nameof(IsEditing));
        }
    }

    public string EditName
    {
        get => _editName;
        set => SetProperty(ref _editName, value);
    }

    public string EditDescription
    {
        get => _editDescription;
        set => SetProperty(ref _editDescription, value);
    }

    public ReminderPeriod? EditPeriod
    {
        get => _editPeriod;
        set => SetProperty(ref _editPeriod, value);
    }

    public bool EditEnabled
    {
        get => _editEnabled;
        set => SetProperty(ref _editEnabled, value);
    }

    public bool UseRuleAssignment
    {
        get => _useRuleAssignment;
        set
        {
            if (SetProperty(ref _useRuleAssignment, value))
            {
                OnPropertyChanged(nameof(UseExplicitAssignment));
                OnPropertyChanged(nameof(ShowAssigneePicker));
            }
        }
    }

    public bool UseExplicitAssignment
    {
        get => !_useRuleAssignment;
        set => UseRuleAssignment = !value;
    }

    public bool ShowAssigneePicker => !UseRuleAssignment;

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

    public string EditorTitle => IsCreating ? "新建卫生任务" : "编辑卫生任务";

    public string HintText
    {
        get => _hintText;
        private set => SetProperty(ref _hintText, value);
    }

    public string SummaryText =>
        $"共 {Data.Tasks.Count} 项任务，已启用 {Data.Tasks.Count(t => t.IsEnabled)} 项";

    public ICommand NewCommand { get; }

    public ICommand SaveCommand { get; }

    public ICommand DeleteCommand { get; }

    public ICommand ToggleEnabledCommand { get; }

    public ICommand MoveUpCommand { get; }

    public ICommand MoveDownCommand { get; }

    public ICommand AddPersonCommand { get; }

    public override void Refresh()
    {
        var selectedId = _selectedTask?.Id;

        Periods.Clear();
        foreach (var period in Data.Periods.OrderBy(p => p.SortOrder))
        {
            Periods.Add(period);
        }

        Tasks.Clear();
        foreach (var task in Data.Tasks.OrderBy(t => t.SortOrder).ThenBy(t => t.Name))
        {
            Tasks.Add(new TaskRowViewModel(task, Data));
        }

        if (selectedId is not null)
        {
            var same = Tasks.FirstOrDefault(t => t.Id == selectedId);
            if (same is not null)
            {
                _selectedTask = same;
                OnPropertyChanged(nameof(SelectedTask));
            }
        }

        OnPropertyChanged(nameof(SummaryText));
        HintText = Data.Periods.Count == 0
            ? "请先在「时间设置」中创建提醒时间段，任务需要归属于某个时间段。"
            : string.Empty;
    }

    private void StartNew()
    {
        IsCreating = true;
        HasSelection = false;
        _selectedTask = null;
        OnPropertyChanged(nameof(SelectedTask));
        EditName = string.Empty;
        EditDescription = string.Empty;
        EditPeriod = Data.Periods.OrderBy(p => p.SortOrder).FirstOrDefault();
        EditEnabled = true;
        UseRuleAssignment = true;
        LoadChips(null);
        OnPropertyChanged(nameof(IsEditing));
    }

    private void LoadChips(IEnumerable<string>? selected)
    {
        AssigneeChips.Clear();
        foreach (var chip in PersonChipHelper.Create(Data, selected))
        {
            AssigneeChips.Add(chip);
        }
    }

    private void SaveTask()
    {
        var name = EditName.Trim();
        if (name.Length == 0)
        {
            Dialogs.Alert("请填写任务名称", "例如：扫地、擦黑板、倒垃圾。");
            return;
        }

        if (EditPeriod is null)
        {
            Dialogs.Alert("请选择时间段", "任务需要归属于一个提醒时间段。请先在「时间设置」中创建时间段。");
            return;
        }

        var selectedIds = PersonChipHelper.Selected(AssigneeChips);
        if (!UseRuleAssignment && selectedIds.Count == 0)
        {
            if (!Dialogs.Confirm("没有选择值日生",
                    "当前选择了「固定值日生」但没有选择任何人，任务将改为使用当天规则计算的值日生。是否继续？",
                    "继续", "返回选择"))
            {
                return;
            }

            UseRuleAssignment = true;
        }

        if (IsCreating || _selectedTask is null)
        {
            var task = new DutyTask
            {
                Name = name,
                Description = EditDescription.Trim(),
                PeriodId = EditPeriod.Id,
                IsEnabled = EditEnabled,
                SortOrder = Data.Tasks.Count,
                Assignment = UseRuleAssignment ? TaskAssignmentMode.FromRule : TaskAssignmentMode.Explicit,
            };
            foreach (var id in selectedIds)
            {
                task.AssigneeIds.Add(id);
            }

            Data.Tasks.Add(task);
            Save();
            IsCreating = false;
            _selectedTask = new TaskRowViewModel(task, Data);
            HasSelection = true;
            OnPropertyChanged(nameof(SelectedTask));
        }
        else
        {
            var task = _selectedTask.Task;
            task.Name = name;
            task.Description = EditDescription.Trim();
            task.PeriodId = EditPeriod.Id;
            task.IsEnabled = EditEnabled;
            task.Assignment = UseRuleAssignment ? TaskAssignmentMode.FromRule : TaskAssignmentMode.Explicit;
            task.AssigneeIds.Clear();
            foreach (var id in selectedIds)
            {
                task.AssigneeIds.Add(id);
            }

            Save();
        }

        Refresh();
        HintText = "已保存任务。";
    }

    private void DeleteTask()
    {
        if (_selectedTask is null)
        {
            return;
        }

        var task = _selectedTask.Task;
        if (!Dialogs.Confirm("删除任务",
                $"确定要删除任务「{task.Name}」吗？\n该任务的完成记录会保留，临时调整中的引用会被清理。", "删除", "取消", true))
        {
            return;
        }

        foreach (var over in Data.DateOverrides)
        {
            over.DisabledTaskIds.Remove(task.Id);
            foreach (var entry in over.FullTasks.Concat(over.ExtraTasks).Where(t => t.TaskId == task.Id))
            {
                // 保留任务名称，任务删除后临时调整仍能显示名称
                if (string.IsNullOrWhiteSpace(entry.Name))
                {
                    entry.Name = task.Name;
                }
            }
        }

        Data.Tasks.Remove(task);
        _selectedTask = null;
        OnPropertyChanged(nameof(SelectedTask));
        HasSelection = false;
        Save();
        Refresh();
        StartNew();
        HintText = $"已删除任务「{task.Name}」。";
    }

    private void ToggleEnabled()
    {
        if (_selectedTask is null)
        {
            return;
        }

        _selectedTask.Task.IsEnabled = !_selectedTask.Task.IsEnabled;
        EditEnabled = _selectedTask.Task.IsEnabled;
        Save();
        Refresh();
    }

    private void Move(int direction)
    {
        if (_selectedTask is null)
        {
            return;
        }

        var ordered = Data.Tasks.OrderBy(t => t.SortOrder).ThenBy(t => t.Name).ToList();
        var index = ordered.IndexOf(_selectedTask.Task);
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

        Save();
        Refresh();
    }
}
