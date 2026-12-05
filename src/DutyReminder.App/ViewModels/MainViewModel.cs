using System.Collections.ObjectModel;
using System.Windows.Input;
using System.Windows.Threading;
using DutyReminder.App.Mvvm;
using DutyReminder.App.Services;
using DutyReminder.App.ViewModels.Schedule;
using DutyReminder.Core.Scheduling;

namespace DutyReminder.App.ViewModels;

public sealed class NavItemViewModel
{
    public NavItemViewModel(string title, string icon, PageViewModelBase page)
    {
        Title = title;
        Icon = icon;
        Page = page;
    }

    public string Title { get; }

    public string Icon { get; }

    public PageViewModelBase Page { get; }
}

/// <summary>主窗口 ViewModel：左侧导航 + 顶部状态栏。</summary>
public sealed class MainViewModel : ObservableObject, IDisposable
{
    private readonly AppState _state;
    private readonly ReminderSchedulerService _scheduler;
    private readonly ReminderWindowManager _manager;
    private readonly IDialogService _dialogs;
    private readonly DispatcherTimer _clockTimer;
    private NavItemViewModel _selectedNav;
    private string _statusDetail = string.Empty;

    public MainViewModel(
        AppState state,
        ReminderSchedulerService scheduler,
        ReminderWindowManager manager,
        IDialogService dialogs,
        HomeViewModel home,
        ScheduleViewModel schedule,
        PeopleViewModel people,
        TasksViewModel tasks,
        PeriodsViewModel periods,
        AppearanceViewModel appearance,
        SoundViewModel sound,
        SystemViewModel system)
    {
        _state = state;
        _scheduler = scheduler;
        _manager = manager;
        _dialogs = dialogs;

        NavItems = new ObservableCollection<NavItemViewModel>
        {
            new("首页", "\uE80F", home),
            new("值日表", "\uE787", schedule),
            new("人员管理", "\uE716", people),
            new("任务管理", "\uE74C", tasks),
            new("时间设置", "\uE823", periods),
            new("外观设置", "\uE790", appearance),
            new("音效设置", "\uE767", sound),
            new("系统设置", "\uE713", system),
        };

        _selectedNav = NavItems[0];

        TogglePauseCommand = new RelayCommand(TogglePause);
        PreviewReminderCommand = new RelayCommand(PreviewReminder);
        OpenDataFolderCommand = new RelayCommand(() => OpenFolder(_state.Paths.RootDirectory));
        OpenLogFolderCommand = new RelayCommand(() => OpenFolder(_state.Paths.LogDirectory));

        state.DataChanged += OnStateChanged;
        scheduler.StateChanged += OnStateChanged;

        _clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        _clockTimer.Tick += (_, _) => UpdateStatus();
        _clockTimer.Start();
        UpdateStatus();
    }

    /// <summary>请求隐藏主窗口（关闭到托盘）。</summary>
    public event EventHandler? HideRequested;

    /// <summary>请求退出程序。</summary>
    public event EventHandler? ExitRequested;

    public ObservableCollection<NavItemViewModel> NavItems { get; }

    public string AppTitle => "值日提醒助手";

    public string AppSubtitle => "DutyReminder";

    public string VersionText => "版本 " + (System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString(3)
                                              ?? "1.0.0");

    public NavItemViewModel SelectedNav
    {
        get => _selectedNav;
        set
        {
            if (value is null || ReferenceEquals(value, _selectedNav))
            {
                return;
            }

            _selectedNav = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CurrentPage));
            OnPropertyChanged(nameof(PageTitle));
            value.Page.OnNavigatedTo();
        }
    }

    public object CurrentPage => _selectedNav.Page;

    public string PageTitle => _selectedNav.Title;

    public bool IsPaused => _state.IsPaused;

    public bool IsReminderActive => _scheduler.IsReminderActive;

    public string PauseButtonText => IsPaused ? "恢复提醒" : "暂停提醒";

    public string StatusText
    {
        get
        {
            if (IsPaused)
            {
                return "提醒已暂停";
            }

            return IsReminderActive ? "正在提醒" : "提醒正常";
        }
    }

    public string StatusDetail
    {
        get => _statusDetail;
        private set => SetProperty(ref _statusDetail, value);
    }

    public string TodayText => DateTime.Now.ToString("yyyy年M月d日") +
                               " 星期" + DaySchedule.WeekdayText(DateTime.Now.DayOfWeek);

    public ICommand TogglePauseCommand { get; }

    public ICommand PreviewReminderCommand { get; }

    public ICommand OpenDataFolderCommand { get; }

    public ICommand OpenLogFolderCommand { get; }

    public void RequestExit() => ExitRequested?.Invoke(this, EventArgs.Empty);

    public void RequestHide() => HideRequested?.Invoke(this, EventArgs.Empty);

    public void NavigateTo(PageViewModelBase page)
    {
        var item = NavItems.FirstOrDefault(n => ReferenceEquals(n.Page, page));
        if (item is not null)
        {
            SelectedNav = item;
        }
    }

    private void TogglePause()
    {
        if (_state.IsPaused)
        {
            _state.SetPaused(false);
            _dialogs.Alert("已恢复提醒", "值日提醒已恢复，进入提醒时间段时会自动弹出提醒窗口。");
        }
        else
        {
            _state.SetPaused(true);
            _dialogs.Alert("已暂停提醒",
                "提醒已暂停，程序仍在后台运行，但不会自动弹出提醒窗口。\n\n可以随时点击「恢复提醒」或在系统托盘中恢复。");
        }

        OnStateChanged(this, EventArgs.Empty);
        _scheduler.Recheck("手动暂停/恢复");
    }

    private void PreviewReminder()
    {
        var occurrences = PreviewOccurrenceBuilder.Build(_state, DateTime.Now);
        if (occurrences.Count == 0)
        {
            _dialogs.Alert("暂时无法预览", "还没有启用的提醒时间段。请先到「时间设置」中添加时间段。");
            return;
        }

        _manager.ShowReminder(occurrences, isPreview: true);
    }
    private void OnStateChanged(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(IsPaused));
        OnPropertyChanged(nameof(IsReminderActive));
        OnPropertyChanged(nameof(PauseButtonText));
        OnPropertyChanged(nameof(StatusText));
        UpdateStatus();
    }

    private void UpdateStatus()
    {
        OnPropertyChanged(nameof(TodayText));
        if (_state.IsPaused)
        {
            StatusDetail = ReminderTime.DescribePause(_state.Data, DateTimeOffset.Now);
            return;
        }

        if (_scheduler.IsReminderActive && _scheduler.ActiveOccurrences.Count > 0)
        {
            StatusDetail = "当前时段：" +
                           string.Join("、", _scheduler.ActiveOccurrences.Select(o => o.Period.Name));
            return;
        }

        var next = ReminderTime.GetNextBoundary(_state.Data, DateTime.Now);
        StatusDetail = next is { } value
            ? $"下一次提醒：{value:HH:mm}" + (value.Date != DateTime.Today ? $"（{value:M月d日}）" : string.Empty)
            : "今日暂无提醒";
    }

    private static void OpenFolder(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = path,
                UseShellExecute = true,
            });
        }
        catch (Exception)
        {
            // 打开目录失败时忽略
        }
    }

    public void Dispose()
    {
        _clockTimer.Stop();
        _state.DataChanged -= OnStateChanged;
        _scheduler.StateChanged -= OnStateChanged;
        foreach (var item in NavItems)
        {
            item.Page.Dispose();
        }
    }
}
