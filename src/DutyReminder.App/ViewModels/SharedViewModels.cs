using System.Collections.ObjectModel;
using DutyReminder.App.Mvvm;
using DutyReminder.Core.Models;

namespace DutyReminder.App.ViewModels;

/// <summary>人员选择胶囊的 ViewModel。</summary>
public sealed class PersonChipViewModel : ObservableObject
{
    private bool _isSelected;

    public PersonChipViewModel(DutyPerson person, bool isSelected)
    {
        Person = person;
        _isSelected = isSelected;
    }

    public DutyPerson Person { get; }

    public string Id => Person.Id;

    public string Name => Person.Name;

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}

/// <summary>下拉选项（值 + 显示文字）。</summary>
public sealed class OptionItem
{
    public OptionItem(string label, object value)
    {
        Label = label;
        Value = value;
    }

    public string Label { get; }

    public object Value { get; }

    public override string ToString() => Label;
}

public static class PersonChipHelper
{
    public static ObservableCollection<PersonChipViewModel> Create(AppData data, IEnumerable<string>? selectedIds)
    {
        var selected = new HashSet<string>(selectedIds ?? Enumerable.Empty<string>(), StringComparer.Ordinal);
        var list = new ObservableCollection<PersonChipViewModel>();
        foreach (var person in data.People.OrderBy(p => p.SortOrder).ThenBy(p => p.Name))
        {
            if (!person.IsActive && !selected.Contains(person.Id))
            {
                continue;
            }

            list.Add(new PersonChipViewModel(person, selected.Contains(person.Id)));
        }

        return list;
    }

    public static List<string> Selected(ObservableCollection<PersonChipViewModel> chips)
        => chips.Where(c => c.IsSelected).Select(c => c.Id).ToList();

    public static void Apply(ObservableCollection<PersonChipViewModel> chips, IEnumerable<string> selectedIds)
    {
        var selected = new HashSet<string>(selectedIds, StringComparer.Ordinal);
        foreach (var chip in chips)
        {
            chip.IsSelected = selected.Contains(chip.Id);
        }
    }
}
