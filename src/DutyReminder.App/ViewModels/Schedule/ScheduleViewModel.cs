using System.Collections.ObjectModel;
using DutyReminder.App.Services;
using DutyReminder.Infrastructure.Storage;

namespace DutyReminder.App.ViewModels.Schedule;

/// <summary>值日表页面的一个标签页。</summary>
public sealed class ScheduleTabViewModel
{
    public ScheduleTabViewModel(string title, string hint, object content)
    {
        Title = title;
        Hint = hint;
        Content = content;
    }

    public string Title { get; }

    public string Hint { get; }

    public object Content { get; }
}

/// <summary>值日表页面：规则、预览、特殊日期、临时调整与配置导入导出。</summary>
public sealed class ScheduleViewModel : PageViewModelBase
{
    private ScheduleTabViewModel _selectedTab;

    public ScheduleViewModel(AppState state, IDialogService dialogs, JsonDataStore store) : base(state, dialogs)
    {
        Rules = new RulesViewModel(state, dialogs);
        Preview = new PreviewViewModel(state, dialogs);
        SpecialDates = new SpecialDatesViewModel(state, dialogs);
        Overrides = new OverridesViewModel(state, dialogs);
        ImportExport = new ImportExportViewModel(state, dialogs, store);

        Tabs = new ObservableCollection<ScheduleTabViewModel>
        {
            new("值日规则", "设置固定星期、循环轮换或指定日期的值日安排", Rules),
            new("值日表预览", "查看任意日期的值日安排，预览与实际提醒使用同一套计算", Preview),
            new("特殊日期", "节假日停值日、特殊值日、周末补课日", SpecialDates),
            new("临时调整", "某一天临时加减值日生、取消任务或完全覆盖", Overrides),
            new("导入 / 导出", "备份或迁移整套配置，也可查看数据保存位置", ImportExport),
        };

        _selectedTab = Tabs[0];

        Preview.OverrideRequested += (_, date) => OpenOverrideForDate(date);
        Overrides.PreviewRequested += (_, date) =>
        {
            SelectTab(1);
            Preview.SetDate(date);
        };
    }

    public override string Title => "值日表";

    public RulesViewModel Rules { get; }

    public PreviewViewModel Preview { get; }

    public SpecialDatesViewModel SpecialDates { get; }

    public OverridesViewModel Overrides { get; }

    public ImportExportViewModel ImportExport { get; }

    public ObservableCollection<ScheduleTabViewModel> Tabs { get; }

    public ScheduleTabViewModel SelectedTab
    {
        get => _selectedTab;
        set
        {
            if (value is null || ReferenceEquals(value, _selectedTab))
            {
                return;
            }

            _selectedTab = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CurrentContent));
            OnPropertyChanged(nameof(TabHint));
            RefreshContent(value.Content);
        }
    }

    public object CurrentContent => _selectedTab.Content;

    public string TabHint => _selectedTab.Hint;

    /// <summary>切换到指定标签页（按序号）。</summary>
    public void SelectTab(int index)
    {
        if (index >= 0 && index < Tabs.Count)
        {
            SelectedTab = Tabs[index];
        }
    }

    /// <summary>从值日表预览跳转：以该日期新建临时调整。</summary>
    public void OpenOverrideForDate(DateOnly date)
    {
        SelectTab(3);
        Overrides.StartForDate(date);
    }

    public override void Refresh()
    {
        RefreshContent(_selectedTab.Content);
    }

    public override void OnNavigatedTo()
    {
        RefreshContent(_selectedTab.Content);
    }

    private void RefreshContent(object content)
    {
        switch (content)
        {
            case RulesViewModel rules:
                rules.Refresh();
                break;
            case PreviewViewModel preview:
                preview.Rebuild();
                break;
            case SpecialDatesViewModel specialDates:
                specialDates.Rebuild();
                break;
            case OverridesViewModel overrides:
                overrides.Rebuild();
                break;
            case ImportExportViewModel io:
                io.Rebuild();
                break;
        }
    }
}
