using DutyReminder.Core.Models;
using DutyReminder.Core.Scheduling;
using DutyReminder.App.ViewModels;
using DutyReminder.App.Views;
using Microsoft.Extensions.Logging;

namespace DutyReminder.App.Services;

/// <summary>负责提醒窗口的创建、复用、隐藏与关闭，避免重复弹窗。</summary>
public sealed class ReminderWindowManager : IDisposable
{
    private readonly AppState _state;
    private readonly AudioService _audio;
    private readonly ILoggerFactory _loggerFactory;
    private readonly ILogger<ReminderWindowManager> _logger;
    private ReminderWindow? _window;
    private ReminderViewModel? _viewModel;
    private bool _isPreview;
    private bool _disposed;

    public ReminderWindowManager(AppState state, AudioService audio, ILoggerFactory loggerFactory,
        ILogger<ReminderWindowManager> logger)
    {
        _state = state;
        _audio = audio;
        _loggerFactory = loggerFactory;
        _logger = logger;
    }

    /// <summary>全部完成并已自动关闭（用于通知调度器本时段不再弹出）。</summary>
    public event EventHandler? CompletedAndDismissed;

    /// <summary>窗口被最小化（隐藏）。</summary>
    public event EventHandler? WindowMinimized;

    public bool HasWindow => _window is not null;

    public bool IsWindowVisible => _window?.IsVisible == true;

    public ReminderViewModel? ViewModel => _viewModel;

    /// <summary>显示提醒窗口（已存在则复用并刷新内容）。</summary>
    public void ShowReminder(IReadOnlyList<PeriodOccurrence> occurrences, bool isPreview)
    {
        if (_disposed || occurrences.Count == 0)
        {
            return;
        }

        try
        {
            if (_window is null)
            {
                _isPreview = isPreview;
                _viewModel = new ReminderViewModel(_state, _audio,
                    _loggerFactory.CreateLogger<ReminderViewModel>(), occurrences, isPreview);
                _viewModel.MinimizeRequested += OnMinimizeRequested;
                _viewModel.CloseRequested += OnMinimizeRequested;
                _viewModel.AllCompleted += OnAllCompleted;

                _window = new ReminderWindow(_viewModel);
                _window.Closed += OnWindowClosed;
                _window.Show();
                _logger.LogInformation("提醒窗口已显示（{Mode}）", isPreview ? "预览" : "自动提醒");
                PlaySound();
            }
            else
            {
                _viewModel!.UpdateOccurrences(occurrences, isPreview);
                if (!_window.IsVisible)
                {
                    _window.Show();
                }

                if (_window.WindowState == System.Windows.WindowState.Minimized)
                {
                    _window.WindowState = System.Windows.WindowState.Normal;
                }

                _window.Activate();
                PlaySound();
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "显示提醒窗口失败");
        }
    }

    /// <summary>数据变化后刷新已打开的提醒窗口。</summary>
    public void RefreshIfOpen()
    {
        if (_window is null)
        {
            return;
        }

        try
        {
            _viewModel?.Rebuild();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "刷新提醒窗口失败");
        }
    }

    public void HideIfVisible()
    {
        if (_window is null || !_window.IsVisible)
        {
            return;
        }

        _audio.Stop();
        _window.Hide();
        WindowMinimized?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>关闭并释放提醒窗口（时间段结束时调用）。</summary>
    public void CloseWindow()
    {
        if (_window is null)
        {
            return;
        }

        try
        {
            _audio.Stop();
            _window.CloseForcibly();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "关闭提醒窗口失败");
        }
    }

    private void OnMinimizeRequested(object? sender, EventArgs e)
    {
        HideIfVisible();
    }

    private void OnAllCompleted(object? sender, EventArgs e)
    {
        if (!_isPreview)
        {
            CompletedAndDismissed?.Invoke(this, EventArgs.Empty);
        }

        CloseWindow();
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        _audio.Stop();
        if (_viewModel is not null)
        {
            _viewModel.MinimizeRequested -= OnMinimizeRequested;
            _viewModel.CloseRequested -= OnMinimizeRequested;
            _viewModel.AllCompleted -= OnAllCompleted;
            _viewModel.Dispose();
            _viewModel = null;
        }

        if (_window is not null)
        {
            _window.Closed -= OnWindowClosed;
            _window = null;
        }
    }

    private void PlaySound()
    {
        var occurrences = _viewModel?.Occurrences;
        if (occurrences is null || occurrences.Count == 0)
        {
            return;
        }

        var period = occurrences.FirstOrDefault(o => o.Period.PlaySound);
        if (period.Period is null)
        {
            return;
        }

        var sound = period.Period.SoundOverride ?? _state.Data.Settings.Sound;
        if (!sound.Enabled)
        {
            return;
        }

        _audio.Play(sound, _state.Paths.DefaultSoundFile, true);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_window is not null)
        {
            _window.Closed -= OnWindowClosed;
            try
            {
                _window.CloseForcibly();
            }
            catch (Exception)
            {
            }

            _window = null;
        }

        _viewModel?.Dispose();
        _viewModel = null;
    }
}
