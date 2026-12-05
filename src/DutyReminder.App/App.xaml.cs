using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using DutyReminder.App.Services;
using DutyReminder.App.ViewModels;
using DutyReminder.App.ViewModels.Schedule;
using MainWindowView = DutyReminder.App.Views.MainWindow;
using DutyReminder.Core.Models;
using DutyReminder.Core.Scheduling;
using DutyReminder.Infrastructure.Logging;
using DutyReminder.Infrastructure.Storage;
using DutyReminder.Infrastructure.Windows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace DutyReminder.App;

/// <summary>程序入口：单实例、依赖注入、系统托盘、提醒调度与应用生命周期。</summary>
public partial class App : Application
{
    private SingleInstanceGuard? _guard;
    private ServiceProvider? _services;
    private ILogger<App>? _logger;
    private AppState? _state;
    private ReminderSchedulerService? _scheduler;
    private ReminderWindowManager? _manager;
    private TrayIconService? _tray;
    private IDialogService? _dialogs;
    private MainViewModel? _shell;
    private MainWindowView? _mainWindow;
    private bool _exiting;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        _guard = new SingleInstanceGuard();
        if (!_guard.TryAcquire())
        {
            // 已有实例在运行：通知它显示主窗口，然后自己退出
            SingleInstanceGuard.SignalExistingInstance();
            Shutdown();
            return;
        }

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;

        try
        {
            Initialize(e.Args);
        }
        catch (Exception ex)
        {
            try
            {
                var dump = Path.Combine(Path.GetTempPath(), "DutyReminder-startup-error.txt");
                File.WriteAllText(dump, ex.ToString());
                _logger?.LogCritical(ex, "启动失败。");
            }
            catch (Exception)
            {
                // 记录失败时忽略
            }

            MessageBox.Show(
                "值日提醒助手启动失败：\n\n" + ex.Message +
                "\n\n可以尝试：\n· 重新启动程序\n· 检查系统时间是否正确\n· 查看日志目录中的日志文件",
                "启动失败", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    private void Initialize(string[] args)
    {
        var paths = new AppPaths();
        paths.EnsureCreated();

        var loggerProvider = new FileLoggerProvider(paths.LogDirectory, new FileLoggerOptions
        {
            MinimumLevel = LogLevel.Information,
            RetentionDays = 30,
        });

        var services = new ServiceCollection();
        services.AddSingleton(paths);
        services.AddLogging(builder =>
        {
            builder.SetMinimumLevel(LogLevel.Information);
            builder.AddProvider(loggerProvider);
        });

        services.AddSingleton<JsonDataStore>();
        services.AddSingleton<AppState>();
        services.AddSingleton<IAutoStartService, AutoStartService>();
        services.AddSingleton<AudioService>();
        services.AddSingleton<TrayIconService>();
        services.AddSingleton<ReminderSchedulerService>();
        services.AddSingleton<ReminderWindowManager>();
        services.AddSingleton<IDialogService, DialogService>();

        services.AddSingleton<HomeViewModel>();
        services.AddSingleton<ScheduleViewModel>();
        services.AddSingleton<PeopleViewModel>();
        services.AddSingleton<TasksViewModel>();
        services.AddSingleton<PeriodsViewModel>();
        services.AddSingleton<AppearanceViewModel>();
        services.AddSingleton<SoundViewModel>();
        services.AddSingleton<SystemViewModel>();
        services.AddSingleton<MainViewModel>();
        services.AddSingleton<MainWindowView>();

        _services = services.BuildServiceProvider();
        _logger = _services.GetRequiredService<ILogger<App>>();
        _logger.LogInformation("值日提醒助手启动，版本 {Version}，参数：{Args}",
            typeof(App).Assembly.GetName().Version?.ToString(3), string.Join(' ', args));

        _state = _services.GetRequiredService<AppState>();
        var load = _state.Load();
        if (load.IsFirstRun)
        {
            _logger.LogInformation("首次运行，已生成默认值日配置（人员需自行添加）。");
        }

        if (load.Message is not null)
        {
            _logger.LogWarning("加载数据时出现问题：{Message}", load.Message);
            _dialogs = _services.GetRequiredService<IDialogService>();
            _dialogs.Alert("数据已自动修复",
                load.Message + "\n\n建议到「系统设置」中检查配置是否仍然正确。");
        }

        _dialogs = _services.GetRequiredService<IDialogService>();
        _scheduler = _services.GetRequiredService<ReminderSchedulerService>();
        _manager = _services.GetRequiredService<ReminderWindowManager>();
        _tray = _services.GetRequiredService<TrayIconService>();
        _shell = _services.GetRequiredService<MainViewModel>();
        _mainWindow = _services.GetRequiredService<MainWindowView>();

        MainWindow = _mainWindow;
        WireEvents();

        var startMinimized = args.Any(a =>
            a.Equals("--autostart", StringComparison.OrdinalIgnoreCase) ||
            a.Equals("/autostart", StringComparison.OrdinalIgnoreCase) ||
            a.Equals("-autostart", StringComparison.OrdinalIgnoreCase));

        if (startMinimized && _state.Data.Settings.WelcomeShown)
        {
            _logger.LogInformation("开机自启动：程序在后台运行，不显示主窗口。");
        }
        else
        {
            _mainWindow.ShowAndActivate();
        }

        // 保存开机启动状态与实际情况保持一致
        try
        {
            var autoStart = _services.GetRequiredService<IAutoStartService>();
            var actual = autoStart.IsEnabled();
            if (actual != _state.Data.Settings.AutoStartEnabled)
            {
                _state.Data.Settings.AutoStartEnabled = actual;
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "检查开机自启动状态失败。");
        }

        if (!_state.Data.Settings.WelcomeShown)
        {
            _state.Data.Settings.WelcomeShown = true;
            _state.MarkDirty();
        }

        _scheduler.Start();
        _tray.UpdateState(_state.IsPaused, ReminderTime.DescribePause(_state.Data, DateTimeOffset.Now));
        _logger.LogInformation("程序已就绪，数据目录：{Path}", _state.Paths.RootDirectory);
    }

    private void WireEvents()
    {
        if (_shell is not null && _mainWindow is not null)
        {
            _shell.HideRequested += (_, _) => _mainWindow.HideToTray();
            _shell.ExitRequested += (_, _) => RequestExit();
        }

        if (_tray is not null)
        {
            _tray.OpenRequested += (_, _) => ShowMainWindow();
            _tray.ShowReminderRequested += (_, _) => ShowTodayReminder();
            _tray.PauseToggleRequested += (_, _) => TogglePause();
            _tray.ExitRequested += (_, _) => RequestExit();
            _tray.OpenLogDirectoryRequested += (_, _) => OpenFolder(_state?.Paths.LogDirectory);
        }

        if (_scheduler is not null)
        {
            _scheduler.ReminderActivated += OnReminderActivated;
            _scheduler.ReminderDeactivated += OnReminderDeactivated;
        }

        if (_manager is not null)
        {
            _manager.CompletedAndDismissed += OnReminderCompleted;
            _manager.WindowMinimized += (_, _) => _tray?.SetReminderAvailable(true);
        }

        if (_state is not null)
        {
            _state.DataChanged += OnDataChanged;
            _state.SaveFailed += (_, message) =>
            {
                _logger?.LogError("保存失败：{Message}", message);
                _dialogs?.Alert("保存失败", message);
            };
        }

        if (_guard is not null)
        {
            _guard.ActivationRequested += (_, _) => Dispatcher.BeginInvoke(new Action(ShowMainWindow));
        }
    }

    private void OnDataChanged(object? sender, EventArgs e)
    {
        if (_state is null || _scheduler is null || _tray is null)
        {
            return;
        }

        var paused = _state.IsPaused;
        _tray.UpdateState(paused, ReminderTime.DescribePause(_state.Data, DateTimeOffset.Now));

        // 配置变化后立即重新计算，保证提醒时间与界面一致
        _scheduler.Recheck("配置发生变化");
    }

    private void OnReminderActivated(object? sender, ReminderActivatedEventArgs e)
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            try
            {
                _logger?.LogInformation("进入提醒时间段：{Periods}",
                    string.Join("、", e.Occurrences.Select(o => o.Period.Name)));
                _manager?.ShowReminder(e.Occurrences, isPreview: false);
                _tray?.SetReminderAvailable(true);
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "显示提醒窗口失败。");
            }
        }));
    }

    private void OnReminderDeactivated(object? sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            try
            {
                _logger?.LogInformation("离开提醒时间段，关闭提醒窗口。");
                _manager?.CloseWindow();
                _tray?.SetReminderAvailable(false);
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "关闭提醒窗口失败。");
            }
        }));
    }

    private void OnReminderCompleted(object? sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            // 全部完成并已自动隐藏：本时段不再重复弹出提醒
            _scheduler?.MarkCurrentDismissed();
            _tray?.SetReminderAvailable(true);
        }));
    }

    private void ShowMainWindow()
    {
        if (_mainWindow is null)
        {
            return;
        }

        if (!_mainWindow.IsVisible)
        {
            _mainWindow.Show();
        }

        _mainWindow.ShowAndActivate();
    }

    private void ShowTodayReminder()
    {
        if (_manager is null || _state is null)
        {
            return;
        }

        var occurrences = PreviewOccurrenceBuilder.Build(_state, DateTime.Now);
        if (occurrences.Count == 0)
        {
            _dialogs?.Alert("暂时无法显示", "还没有启用的提醒时间段。请先到「时间设置」中添加时间段。");
            return;
        }

        _manager.ShowReminder(occurrences, isPreview: true);
    }
    private void TogglePause()
    {
        if (_state is null)
        {
            return;
        }

        var paused = !_state.IsPaused;
        _state.SetPaused(paused);
        _scheduler?.Recheck("托盘暂停/恢复");
        _tray?.UpdateState(_state.IsPaused, ReminderTime.DescribePause(_state.Data, DateTimeOffset.Now));
        _logger?.LogInformation(paused ? "提醒已暂停（托盘）。" : "提醒已恢复（托盘）。");
    }

    /// <summary>预览提醒窗口（首页、外观设置、音效设置共用）。</summary>
    public void ShowReminderPreview(IReadOnlyList<PeriodOccurrence> occurrences)
        => _manager?.ShowReminder(occurrences, isPreview: true);

    /// <summary>主窗口隐藏到托盘时提示一次。</summary>
    public void NotifyMinimizedToTray()
    {
        _tray?.ShowBalloon("值日提醒助手仍在后台运行",
            "关闭窗口不会退出程序。提醒时间到达时会自动弹出提醒，可在系统托盘图标中右键退出。");
    }

    /// <summary>退出程序（托盘菜单、主界面退出按钮共用）。</summary>
    public void RequestExit() => _ = ExitAsync();

    private async Task ExitAsync()
    {
        if (_exiting)
        {
            return;
        }

        var confirm = _dialogs?.Confirm("退出值日提醒助手",
            "退出后将不再自动弹出值日提醒，需要时请重新启动程序。\n\n确定要退出吗？",
            "退出", "取消", danger: true) ?? true;

        if (!confirm)
        {
            return;
        }

        _exiting = true;
        _logger?.LogInformation("用户请求退出程序。");

        try
        {
            _scheduler?.Stop();
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "停止调度器失败。");
        }

        try
        {
            _manager?.CloseWindow();
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "关闭提醒窗口失败。");
        }

        try
        {
            if (_state is not null)
            {
                await _state.SaveNowAsync().ConfigureAwait(true);
            }
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "退出前保存数据失败。");
        }

        try
        {
            _tray?.Dispose();
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "释放托盘图标失败。");
        }

        if (_mainWindow is not null)
        {
            _mainWindow.AllowRealClose();
            _mainWindow.Close();
        }

        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _logger?.LogInformation("程序即将退出。");

        try
        {
            _shell?.Dispose();
        }
        catch (Exception)
        {
            // 退出阶段忽略
        }

        try
        {
            _services?.Dispose();
        }
        catch (Exception)
        {
            // 退出阶段忽略
        }

        try
        {
            _guard?.Dispose();
        }
        catch (Exception)
        {
            // 退出阶段忽略
        }

        base.OnExit(e);
    }

    private static void OpenFolder(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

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

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        _logger?.LogError(e.Exception, "界面线程发生未处理异常。");
        e.Handled = true;
        MessageBox.Show(
            "程序遇到一个错误，但已尽量继续运行。\n\n" + e.Exception.Message +
            "\n\n如果问题反复出现，请到「系统设置」中打开日志目录，并把日志文件反馈给维护者。",
            "值日提醒助手", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception ex)
        {
            _logger?.LogCritical(ex, "后台线程发生未处理异常，程序可能退出。");
        }
    }

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        _logger?.LogError(e.Exception, "后台任务发生未观察异常。");
        e.SetObserved();
    }
}
