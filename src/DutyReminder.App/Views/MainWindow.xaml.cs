using System.ComponentModel;
using System.Windows;
using DutyReminder.App.ViewModels;

namespace DutyReminder.App.Views;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private bool _allowClose;
    private bool _trayHintShown;

    public MainWindow(MainViewModel viewModel)
    {
        _viewModel = viewModel;
        DataContext = viewModel;
        InitializeComponent();
        Closing += OnClosing;
    }

    public bool IsHiddenToTray { get; private set; }

    /// <summary>点击标题栏的关闭按钮：隐藏到系统托盘，不退出程序。</summary>
    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_allowClose)
        {
            return;
        }

        e.Cancel = true;
        HideToTray();
    }

    public void HideToTray()
    {
        Hide();
        IsHiddenToTray = true;
        if (!_trayHintShown)
        {
            _trayHintShown = true;
            if (Application.Current is App app)
            {
                app.NotifyMinimizedToTray();
            }
        }
    }

    public void ShowAndActivate()
    {
        if (!IsVisible)
        {
            Show();
        }

        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        IsHiddenToTray = false;
        Activate();
        Topmost = true;
        Topmost = false;
        Focus();
    }

    public void AllowRealClose()
    {
        _allowClose = true;
    }

    private void OnExitClick(object sender, RoutedEventArgs e)
    {
        _viewModel.RequestExit();
    }
}
