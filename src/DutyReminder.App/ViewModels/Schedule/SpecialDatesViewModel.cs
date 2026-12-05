using System.Collections.ObjectModel;
using System.Windows.Input;
using DutyReminder.App.Mvvm;
using DutyReminder.App.Services;
using DutyReminder.Core.Models;

namespace DutyReminder.App.ViewModels.Schedule;

/// <summary>特殊日期列表项。</summary>
public sealed class SpecialDateRowViewModel
{
    public SpecialDateRowViewModel(SpecialDate entry, AppData data)
    {
        Entry = entry;

        KindText = entry.Kind switch
        {
            SpecialDateKind.NoDuty => "停值日",
            SpecialDateKind.SpecialDuty => "特殊值日",
            _ => "补课日",
        };

        RangeText = entry.EffectiveEnd == entry.StartDate
            ? entry.StartDate.ToString("yyyy年M月d日")
            : $"{entry.StartDate:yyyy年M月d日} - {entry.EffectiveEnd:M月d日}";

        ScopeText = string.IsNullOrEmpty(entry.PeriodId)
            ? "全部时间段"
            : data.FindPeriod(entry.PeriodId!)?.Name ?? "（时间段已删除）";

        PeopleText = string.Join("、", entry.PersonIds
            .Select(id => data.FindPerson(id)?.Name)
            .Where(n => !string.IsNullOrWhiteSpace(n)));
    }

    public SpecialDate Entry { get; }

    public string Name => Entry.Name;

    public string KindText { get; }

    public string RangeText { get; }

    public string ScopeText { get; }

    public string PeopleText { get; }

    public bool HasPeople => !string.IsNullOrWhiteSpace(PeopleText);

    public string NoteText => string.IsNullOrWhiteSpace(Entry.Note) ? string.Empty : Entry.Note!;

    public bool HasNote => !string.IsNullOrWhiteSpace(Entry.Note);
}

/// <summary>特殊日期管理：节假日停值日、特殊值日、补课日。</summary>
public sealed class SpecialDatesViewModel : ObservableObject
{
    private readonly AppState _state;
    private readonly IDialogService _dialogs;

    private SpecialDateRowViewModel? _selected;
    private SpecialDate? _editing;
    private string _editName = "节假日";
    private DateTime? _editStart = DateTime.Today;
    private DateTime? _editEnd = DateTime.Today;
    private bool _isMultiDay;
    private SpecialDateKind _editKind = SpecialDateKind.NoDuty;
    private OptionItem? _selectedScope;
    private string _editNote = string.Empty;
    private string _validationText = string.Empty;

    public SpecialDatesViewModel(AppState state, IDialogService dialogs)
    {
        _state = state;
        _dialogs = dialogs;

        NewCommand = new RelayCommand(StartNew);
        SaveCommand = new RelayCommand(SaveEntry);
        DeleteCommand = new RelayCommand(DeleteEntry);
        CancelCommand = new RelayCommand(CancelEdit);

        Rebuild();
        LoadDraft(null);
    }

    public ObservableCollection<SpecialDateRowViewModel> Items { get; } = new();

    public ObservableCollection<OptionItem> KindOptions { get; } = new()
    {
        new OptionItem("停值日（节假日）", SpecialDateKind.NoDuty),
        new OptionItem("特殊值日", SpecialDateKind.SpecialDuty),
        new OptionItem("补课日（周末照常值日）", SpecialDateKind.MakeupDay),
    };

    public ObservableCollection<OptionItem> ScopeOptions { get; } = new();

    public ObservableCollection<PersonChipViewModel> PersonChips { get; } = new();

    public SpecialDateRowViewModel? SelectedItem
    {
        get => _selected;
        set
        {
            if (!SetProperty(ref _selected, value))
            {
                return;
            }

            LoadDraft(value?.Entry);
            OnPropertyChanged(nameof(HasSelection));
            OnPropertyChanged(nameof(EditorTitle));
        }
    }

    public bool HasSelection => _selected is not null;

    public string EditorTitle => _editing is null ? "新增特殊日期" : "编辑特殊日期";

    public string EditName
    {
        get => _editName;
        set => SetProperty(ref _editName, value);
    }

    public DateTime? EditStart
    {
        get => _editStart;
        set
        {
            if (SetProperty(ref _editStart, value))
            {
                if (!IsMultiDay)
                {
                    _editEnd = value;
                    OnPropertyChanged(nameof(EditEnd));
                }

                UpdateValidation();
            }
        }
    }

    public DateTime? EditEnd
    {
        get => _editEnd;
        set
        {
            if (SetProperty(ref _editEnd, value))
            {
                UpdateValidation();
            }
        }
    }

    public bool IsMultiDay
    {
        get => _isMultiDay;
        set
        {
            if (SetProperty(ref _isMultiDay, value))
            {
                if (!value)
                {
                    _editEnd = _editStart;
                    OnPropertyChanged(nameof(EditEnd));
                }

                UpdateValidation();
            }
        }
    }

    public SpecialDateKind EditKind
    {
        get => _editKind;
        set
        {
            if (SetProperty(ref _editKind, value))
            {
                OnPropertyChanged(nameof(IsSpecialDuty));
                OnPropertyChanged(nameof(ShowScope));
                UpdateValidation();
            }
        }
    }

    /// <summary>只有特殊值日需要选择值日生。</summary>
    public bool IsSpecialDuty => _editKind == SpecialDateKind.SpecialDuty;

    /// <summary>停值日与特殊值日可以限定时间段；补课日按整天处理。</summary>
    public bool ShowScope => _editKind != SpecialDateKind.MakeupDay;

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

    public string ValidationText
    {
        get => _validationText;
        private set => SetProperty(ref _validationText, value);
    }

    public ICommand NewCommand { get; }

    public ICommand SaveCommand { get; }

    public ICommand DeleteCommand { get; }

    public ICommand CancelCommand { get; }

    public void Rebuild()
    {
        var selectedId = _selected?.Entry.Id;

        Items.Clear();
        foreach (var entry in _state.Data.SpecialDates
                     .OrderBy(e => e.StartDate)
                     .ThenBy(e => e.Kind))
        {
            Items.Add(new SpecialDateRowViewModel(entry, _state.Data));
        }

        _selected = Items.FirstOrDefault(i => i.Entry.Id == selectedId);
        OnPropertyChanged(nameof(SelectedItem));
        OnPropertyChanged(nameof(HasSelection));

        BuildScopeOptions();
        OnPropertyChanged(nameof(Items));
    }

    private void BuildScopeOptions()
    {
        var current = SelectedScope?.Value as string;
        ScopeOptions.Clear();
        ScopeOptions.Add(new OptionItem("全部时间段", string.Empty));
        foreach (var period in _state.Data.Periods.OrderBy(p => p.Start))
        {
            ScopeOptions.Add(new OptionItem(period.Name, period.Id));
        }

        _selectedScope = ScopeOptions.FirstOrDefault(o => (string)o.Value == (current ?? string.Empty))
                         ?? ScopeOptions[0];
        OnPropertyChanged(nameof(SelectedScope));
    }

    private void StartNew()
    {
        _selected = null;
        OnPropertyChanged(nameof(SelectedItem));
        OnPropertyChanged(nameof(HasSelection));
        LoadDraft(null);
    }

    private void LoadDraft(SpecialDate? entry)
    {
        _editing = entry;

        PersonChips.Clear();
        foreach (var chip in PersonChipHelper.Create(_state.Data, entry?.PersonIds))
        {
            PersonChips.Add(chip);
        }

        BuildScopeOptions();

        _editName = entry?.Name ?? (entry is null ? "节假日" : string.Empty);
        _editKind = entry?.Kind ?? SpecialDateKind.NoDuty;
        _editStart = (entry?.StartDate ?? DateOnly.FromDateTime(DateTime.Today)).ToDateTime(TimeOnly.MinValue);
        _isMultiDay = entry?.EndDate is not null && entry.EndDate > entry.StartDate;
        _editEnd = (_isMultiDay ? entry!.EffectiveEnd : entry?.StartDate ?? DateOnly.FromDateTime(DateTime.Today))
            .ToDateTime(TimeOnly.MinValue);
        _editNote = entry?.Note ?? string.Empty;
        _selectedScope = ScopeOptions.FirstOrDefault(o => (string)o.Value == (entry?.PeriodId ?? string.Empty))
                         ?? ScopeOptions[0];

        OnPropertyChanged(nameof(EditName));
        OnPropertyChanged(nameof(EditKind));
        OnPropertyChanged(nameof(IsSpecialDuty));
        OnPropertyChanged(nameof(ShowScope));
        OnPropertyChanged(nameof(EditStart));
        OnPropertyChanged(nameof(EditEnd));
        OnPropertyChanged(nameof(IsMultiDay));
        OnPropertyChanged(nameof(EditNote));
        OnPropertyChanged(nameof(SelectedScope));
        OnPropertyChanged(nameof(EditorTitle));

        UpdateValidation();
    }

    private void CancelEdit()
    {
        _selected = null;
        OnPropertyChanged(nameof(SelectedItem));
        OnPropertyChanged(nameof(HasSelection));
        LoadDraft(null);
    }

    private void UpdateValidation()
    {
        if (EditStart is null)
        {
            ValidationText = "请选择开始日期。";
            return;
        }

        if (IsMultiDay && EditEnd is not null && EditEnd.Value.Date < EditStart.Value.Date)
        {
            ValidationText = "结束日期不能早于开始日期。";
            return;
        }

        if (EditKind == SpecialDateKind.SpecialDuty && !PersonChips.Any(c => c.IsSelected))
        {
            ValidationText = "特殊值日需要至少选择一名值日生。";
            return;
        }

        ValidationText = string.Empty;
    }

    private void SaveEntry()
    {
        if (EditStart is null)
        {
            ValidationText = "请选择开始日期。";
            return;
        }

        var start = DateOnly.FromDateTime(EditStart.Value);
        var end = IsMultiDay && EditEnd is not null
            ? DateOnly.FromDateTime(EditEnd.Value)
            : (DateOnly?)null;

        if (end is not null && end < start)
        {
            ValidationText = "结束日期不能早于开始日期。";
            return;
        }

        var selectedPeople = PersonChipHelper.Selected(PersonChips);
        if (EditKind == SpecialDateKind.SpecialDuty && selectedPeople.Count == 0)
        {
            ValidationText = "特殊值日需要至少选择一名值日生。";
            return;
        }

        var name = string.IsNullOrWhiteSpace(EditName)
            ? EditKind switch
            {
                SpecialDateKind.NoDuty => "节假日",
                SpecialDateKind.SpecialDuty => "特殊值日",
                _ => "补课日",
            }
            : EditName.Trim();

        var scopeId = SelectedScope?.Value as string;
        scopeId = string.IsNullOrEmpty(scopeId) ? null : scopeId;

        var target = _editing;
        if (target is null)
        {
            target = new SpecialDate();
            _state.Data.SpecialDates.Add(target);
        }

        target.Name = name;
        target.Kind = EditKind;
        target.StartDate = start;
        target.EndDate = end;
        target.PeriodId = scopeId;
        target.Note = string.IsNullOrWhiteSpace(EditNote) ? null : EditNote.Trim();

        target.PersonIds.Clear();
        if (EditKind == SpecialDateKind.SpecialDuty)
        {
            foreach (var id in selectedPeople)
            {
                target.PersonIds.Add(id);
            }
        }

        _editing = target;
        OnPropertyChanged(nameof(EditorTitle));
        _state.MarkDirty();
        Rebuild();

        var row = Items.FirstOrDefault(i => i.Entry.Id == target.Id);
        if (row is not null)
        {
            _selected = row;
            OnPropertyChanged(nameof(SelectedItem));
            OnPropertyChanged(nameof(HasSelection));
            LoadDraft(row.Entry);
        }
    }

    private void DeleteEntry()
    {
        if (_editing is null)
        {
            _dialogs.Alert("未选择特殊日期", "请先在左侧列表中选择要删除的特殊日期。");
            return;
        }

        if (!_dialogs.Confirm("删除特殊日期",
                $"确定要删除「{_editing.Name}」吗？删除后该日期会按正常值日规则计算。",
                "删除", "取消", danger: true))
        {
            return;
        }

        _state.Data.SpecialDates.Remove(_editing);
        _editing = null;
        _selected = null;
        OnPropertyChanged(nameof(SelectedItem));
        OnPropertyChanged(nameof(HasSelection));
        _state.MarkDirty();
        Rebuild();
        LoadDraft(null);
    }
}
