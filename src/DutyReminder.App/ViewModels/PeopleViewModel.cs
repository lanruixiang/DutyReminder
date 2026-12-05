using System.Collections.ObjectModel;
using System.Windows.Input;
using DutyReminder.App.Mvvm;
using DutyReminder.App.Services;
using DutyReminder.Core.Models;
using DutyReminder.Infrastructure.Services;
using Microsoft.Win32;

namespace DutyReminder.App.ViewModels;

public sealed class PersonRowViewModel : ObservableObject
{
    public PersonRowViewModel(DutyPerson person)
    {
        Person = person;
    }

    public DutyPerson Person { get; }

    public string Id => Person.Id;

    public string Name => string.IsNullOrWhiteSpace(Person.Name) ? "（未命名）" : Person.Name;

    /// <summary>头像圆圈中显示的首字，避免三字姓名被截断成"张…"。</summary>
    public string Initial
    {
        get
        {
            var name = Name;
            if (string.IsNullOrEmpty(name)) return "?";
            var length = char.IsHighSurrogate(name[0]) && name.Length > 1 ? 2 : 1;
            return name[..length];
        }
    }

    public string Note => string.IsNullOrWhiteSpace(Person.Note) ? "—" : Person.Note;

    public bool IsActive => Person.IsActive;

    public string StatusText => Person.IsActive ? "值日中" : "已停用";

    public int SortOrder => Person.SortOrder;
}

/// <summary>人员管理页面。</summary>
public sealed class PeopleViewModel : PageViewModelBase
{
    private PersonRowViewModel? _selectedPerson;
    private string _editName = string.Empty;
    private string _editNote = string.Empty;
    private bool _editActive = true;
    private bool _isCreating;
    private string _batchText = string.Empty;
    private bool _isBatchMode;
    private string _searchText = string.Empty;
    private string _hintText = string.Empty;
    private bool _hasSelection;

    public PeopleViewModel(AppState state, IDialogService dialogs) : base(state, dialogs)
    {
        NewCommand = new RelayCommand(StartNew);
        SaveCommand = new RelayCommand(SavePerson);
        DeleteCommand = new RelayCommand(DeletePerson);
        ToggleActiveCommand = new RelayCommand(ToggleActive);
        BatchAddCommand = new RelayCommand(BatchAdd);
        ImportCsvCommand = new RelayCommand(ImportCsv);
        CancelEditCommand = new RelayCommand(CancelEdit);
        MoveUpCommand = new RelayCommand(() => Move(-1));
        MoveDownCommand = new RelayCommand(() => Move(1));
        ToggleBatchCommand = new RelayCommand(() => IsBatchMode = !IsBatchMode);

        Refresh();
        StartNew();
    }

    public ObservableCollection<PersonRowViewModel> People { get; } = new();

    public PersonRowViewModel? SelectedPerson
    {
        get => _selectedPerson;
        set
        {
            if (!SetProperty(ref _selectedPerson, value))
            {
                return;
            }

            if (value is not null)
            {
                IsCreating = false;
                EditName = value.Person.Name;
                EditNote = value.Person.Note ?? string.Empty;
                EditActive = value.Person.IsActive;
                HasSelection = true;
            }

            OnPropertyChanged(nameof(IsEditing));
        }
    }

    public string EditName
    {
        get => _editName;
        set => SetProperty(ref _editName, value);
    }

    public string EditNote
    {
        get => _editNote;
        set => SetProperty(ref _editNote, value);
    }

    public bool EditActive
    {
        get => _editActive;
        set => SetProperty(ref _editActive, value);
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

    public bool CanDelete => !IsCreating && HasSelection;

    public string EditorTitle => IsCreating ? "添加值日生" : "编辑值日生";

    public string BatchText
    {
        get => _batchText;
        set => SetProperty(ref _batchText, value);
    }

    public bool IsBatchMode
    {
        get => _isBatchMode;
        set => SetProperty(ref _isBatchMode, value);
    }

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value))
            {
                Refresh();
            }
        }
    }

    public string HintText
    {
        get => _hintText;
        private set => SetProperty(ref _hintText, value);
    }

    public string SummaryText => $"共 {Data.People.Count} 人，值日 {Data.ActivePeople.Count()} 人";

    public ICommand NewCommand { get; }

    public ICommand SaveCommand { get; }

    public ICommand DeleteCommand { get; }

    public ICommand ToggleActiveCommand { get; }

    public ICommand BatchAddCommand { get; }

    public ICommand ImportCsvCommand { get; }

    public ICommand CancelEditCommand { get; }

    public ICommand MoveUpCommand { get; }

    public ICommand MoveDownCommand { get; }

    public ICommand ToggleBatchCommand { get; }

    public override void Refresh()
    {
        var selectedId = _selectedPerson?.Id;
        var keyword = SearchText.Trim();

        People.Clear();
        foreach (var person in Data.People.OrderBy(p => p.SortOrder).ThenBy(p => p.Name))
        {
            if (keyword.Length > 0 && !person.Name.Contains(keyword, StringComparison.CurrentCultureIgnoreCase))
            {
                continue;
            }

            People.Add(new PersonRowViewModel(person));
        }

        if (selectedId is not null)
        {
            var same = People.FirstOrDefault(p => p.Id == selectedId);
            if (same is not null)
            {
                _selectedPerson = same;
                OnPropertyChanged(nameof(SelectedPerson));
            }
        }

        OnPropertyChanged(nameof(SummaryText));
        HintText = Data.People.Count == 0
            ? "还没有值日生。可以逐个添加，也可以在下方「批量添加」中一次输入多个姓名。"
            : string.Empty;
    }

    private void StartNew()
    {
        IsCreating = true;
        HasSelection = false;
        _selectedPerson = null;
        OnPropertyChanged(nameof(SelectedPerson));
        EditName = string.Empty;
        EditNote = string.Empty;
        EditActive = true;
        OnPropertyChanged(nameof(IsEditing));
    }

    private void CancelEdit()
    {
        if (_selectedPerson is not null)
        {
            EditName = _selectedPerson.Person.Name;
            EditNote = _selectedPerson.Person.Note ?? string.Empty;
            EditActive = _selectedPerson.Person.IsActive;
        }
        else
        {
            StartNew();
        }
    }

    private void SavePerson()
    {
        var name = EditName.Trim();
        if (name.Length == 0)
        {
            Dialogs.Alert("请填写姓名", "值日生姓名不能为空。");
            return;
        }

        if (name.Length > 20)
        {
            Dialogs.Alert("姓名过长", "值日生姓名请控制在 20 个字以内。");
            return;
        }

        var duplicate = Data.People.FirstOrDefault(p =>
            p.Id != (_selectedPerson?.Id ?? string.Empty) &&
            string.Equals(p.Name.Trim(), name, StringComparison.CurrentCultureIgnoreCase));
        if (duplicate is not null)
        {
            if (!Dialogs.Confirm("存在同名值日生", $"已经有名为「{name}」的值日生，仍要保存吗？", "仍然保存", "返回修改"))
            {
                return;
            }
        }

        if (IsCreating || _selectedPerson is null)
        {
            var person = new DutyPerson
            {
                Name = name,
                Note = EditNote.Trim(),
                IsActive = EditActive,
                SortOrder = Data.People.Count,
            };
            Data.People.Add(person);
            Save();
            IsCreating = false;
            _selectedPerson = new PersonRowViewModel(person);
            HasSelection = true;
            OnPropertyChanged(nameof(SelectedPerson));
        }
        else
        {
            _selectedPerson.Person.Name = name;
            _selectedPerson.Person.Note = EditNote.Trim();
            _selectedPerson.Person.IsActive = EditActive;
            Save();
        }

        Refresh();
        HintText = "已保存。";
    }

    private void DeletePerson()
    {
        if (_selectedPerson is null)
        {
            return;
        }

        var person = _selectedPerson.Person;
        var references = FindReferences(person.Id);

        var message = references.Count == 0
            ? $"确定要删除值日生「{person.Name}」吗？"
            : $"值日生「{person.Name}」出现在以下安排中：\n\n• " + string.Join("\n• ", references) +
              "\n\n删除后会自动从这些安排中移除，历史完成记录会保留。\n确定删除吗？";

        if (!Dialogs.Confirm("删除值日生", message, "删除", "取消", danger: true))
        {
            return;
        }

        RemoveReferences(person.Id);
        Data.People.Remove(person);
        _selectedPerson = null;
        OnPropertyChanged(nameof(SelectedPerson));
        HasSelection = false;
        IsCreating = true;
        Save();
        Refresh();
        StartNew();
        HintText = $"已删除「{person.Name}」。";
    }

    private void ToggleActive()
    {
        if (_selectedPerson is null)
        {
            return;
        }

        _selectedPerson.Person.IsActive = !_selectedPerson.Person.IsActive;
        EditActive = _selectedPerson.Person.IsActive;
        Save();
        Refresh();
        HintText = _selectedPerson.Person.IsActive
            ? "已恢复为该值日生排班。"
            : "已停用，该值日生不会再出现在值日安排中（历史记录保留）。";
    }

    private void BatchAdd()
    {
        var names = BatchText
            .Replace("\r", "\n")
            .Split(new[] { '\n', ',', '，', '、', ';', '；', '\t', ' ' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(n => n.Trim())
            .Where(n => n.Length is > 0 and <= 20)
            .Distinct(StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        if (names.Count == 0)
        {
            Dialogs.Alert("没有可添加的姓名", "请每行输入一个姓名，或使用逗号分隔。");
            return;
        }

        var added = 0;
        foreach (var name in names)
        {
            if (Data.People.Any(p => string.Equals(p.Name.Trim(), name, StringComparison.CurrentCultureIgnoreCase)))
            {
                continue;
            }

            Data.People.Add(new DutyPerson { Name = name, SortOrder = Data.People.Count });
            added++;
        }

        BatchText = string.Empty;
        IsBatchMode = false;
        Save();
        Refresh();
        HintText = $"批量添加完成：新增 {added} 人，跳过 {names.Count - added} 个已存在的姓名。";
    }

    private void ImportCsv()
    {
        var dialog = new OpenFileDialog
        {
            Title = "选择人员名单 CSV 文件",
            Filter = "CSV 文件 (*.csv;*.txt)|*.csv;*.txt|所有文件 (*.*)|*.*",
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            var content = File.ReadAllText(dialog.FileName);
            var names = ConfigIoService.ParsePeopleCsv(content);
            if (names.Count == 0)
            {
                Dialogs.Alert("没有读取到姓名", "文件中没有找到有效的姓名。请确认第一行为姓名，或使用逗号分隔。");
                return;
            }

            BatchText = string.Join(Environment.NewLine, names);
            IsBatchMode = true;
            Dialogs.Alert("已读取名单", $"从文件中读取到 {names.Count} 个姓名，已填入批量添加框，请确认后点击「添加到名单」。");
        }
        catch (Exception ex)
        {
            Dialogs.Alert("读取失败", "无法读取文件：" + ex.Message);
        }
    }

    private void Move(int direction)
    {
        if (_selectedPerson is null)
        {
            return;
        }

        var ordered = Data.People.OrderBy(p => p.SortOrder).ThenBy(p => p.Name).ToList();
        var index = ordered.IndexOf(_selectedPerson.Person);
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

    private List<string> FindReferences(string personId)
    {
        var list = new List<string>();

        foreach (var rule in Data.Rules)
        {
            if (rule.Weekly.Any(w => w.PersonIds.Contains(personId)))
            {
                list.Add($"值日规则「{rule.Name}」的固定星期安排");
            }

            if (rule.RotationGroups.Any(g => g.PersonIds.Contains(personId)))
            {
                list.Add($"值日规则「{rule.Name}」的轮换分组");
            }

            if (rule.FixedDates.Any(f => f.PersonIds.Contains(personId)))
            {
                list.Add($"值日规则「{rule.Name}」的指定日期");
            }
        }

        foreach (var task in Data.Tasks.Where(t => t.AssigneeIds.Contains(personId)))
        {
            list.Add($"任务「{task.Name}」的固定值日生");
        }

        foreach (var special in Data.SpecialDates.Where(s => s.PersonIds.Contains(personId)))
        {
            list.Add($"特殊日期「{special.Name}」");
        }

        foreach (var over in Data.DateOverrides)
        {
            if (over.AddPersonIds.Contains(personId) || over.FullTasks.Any(t => t.PersonIds.Contains(personId)) ||
                over.ExtraTasks.Any(t => t.PersonIds.Contains(personId)))
            {
                list.Add($"临时调整（{over.Date:yyyy-MM-dd}）");
            }
        }

        return list;
    }

    private void RemoveReferences(string personId)
    {
        foreach (var rule in Data.Rules)
        {
            foreach (var entry in rule.Weekly)
            {
                entry.PersonIds.Remove(personId);
            }

            foreach (var group in rule.RotationGroups)
            {
                group.PersonIds.Remove(personId);
            }

            foreach (var entry in rule.FixedDates)
            {
                entry.PersonIds.Remove(personId);
            }
        }

        foreach (var task in Data.Tasks)
        {
            task.AssigneeIds.Remove(personId);
        }

        foreach (var special in Data.SpecialDates)
        {
            special.PersonIds.Remove(personId);
        }

        foreach (var over in Data.DateOverrides)
        {
            over.AddPersonIds.Remove(personId);
            over.RemovePersonIds.Remove(personId);
            foreach (var task in over.FullTasks.Concat(over.ExtraTasks))
            {
                task.PersonIds.Remove(personId);
            }
        }
    }
}
