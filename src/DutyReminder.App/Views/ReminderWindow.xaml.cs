using System.ComponentModel;
using System.Windows;
using DutyReminder.App.ViewModels;

namespace DutyReminder.App.Views;

public partial class ReminderWindow : Window
{
    private readonly ReminderViewModel _viewModel;
    private bool _allowClose;

    public ReminderWindow(ReminderViewModel viewModel)
    {
        _viewModel = viewModel;
        DataContext = viewModel;
        InitializeComponent();
        ConfigureWindow();
        Closing += OnClosing;
    }

    private void ConfigureWindow()
    {
        var display = _viewModel.Display;
        Topmost = display.AlwaysOnTop;
        Opacity = Math.Clamp(display.Opacity, 0.6, 1.0);

        if (display.FullScreen)
        {
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.Manual;
            var area = SystemParameters.WorkArea;
            Left = area.Left;
            Top = area.Top;
            Width = area.Width;
            Height = area.Height;
        }
        else
        {
            WindowStyle = WindowStyle.SingleBorderWindow;
            ResizeMode = ResizeMode.CanResize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Width = 1000;
            Height = 780;
            MinWidth = 760;
            MinHeight = 560;
        }
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_allowClose)
        {
            return;
        }

        // 普通模式下点击关闭按钮等同于最小化：不改变任务状态，也不取消本次提醒
        e.Cancel = true;
        _viewModel.StopSound();
        Hide();
    }

    /// <summary>真正关闭窗口（时间段结束、全部完成或程序退出时使用）。</summary>
    public void CloseForcibly()
    {
        _allowClose = true;
        Close();
    }
}
