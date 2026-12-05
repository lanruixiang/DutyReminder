using System.Windows.Threading;
using DutyReminder.Core.Models;
using DutyReminder.Core.Scheduling;
using Microsoft.Extensions.Logging;

namespace DutyReminder.App.Services;

public sealed class ReminderActivatedEventArgs : EventArgs
{
    public ReminderActivatedEventArgs(IReadOnlyList<PeriodOccurrence> occurrences, DateTime time)
    {
        Occurrences = occurrences;
        Time = time;
    }

    public IReadOnlyList<PeriodOccurrence> Occurrences { get; }

    public DateTime Time { get; }
}

/// <summary>
/// 提醒调度器：只在「时间段开始 / 结束 / 暂停到期」等关键时刻唤醒，
/// 另外每分钟做一次状态校验（不是高频轮询），可应对系统睡眠、时间调整等情况。
/// </summary>
public sealed class ReminderSchedulerService : IDisposable
{
    private readonly AppState _state;
    private readonly ILogger<ReminderSchedulerService> _logger;
    private readonly DispatcherTimer _timer;
    private readonly List<string> _dismissed = new();
    private IReadOnlyList<PeriodOccurrence> _active = Array.Empty<PeriodOccurrence>();
    private string? _activeSignature;
    private bool _started;
    private bool _rechecking;

    public ReminderSchedulerService(AppState state, ILogger<ReminderSchedulerService> logger)
    {
        _state = state;
        _logger = logger;
        _timer = new DispatcherTimer(DispatcherPriority.Normal)
        {
            Interval = TimeSpan.FromSeconds(30),
        };
        _timer.Tick += OnTimerTick;
    }

    public event EventHandler<ReminderActivatedEventArgs>? ReminderActivated;

    public event EventHandler? ReminderDeactivated;

    public event EventHandler? StateChanged;

    public IReadOnlyList<PeriodOccurrence> ActiveOccurrences => _active;

    public bool IsReminderActive => _activeSignature is not null;

    public string? ActiveSignature => _activeSignature;

    public DateTime? NextCheckAt { get; private set; }

    public void Start()
    {
        if (_started)
        {
            return;
        }

        _started = true;
        _state.DataChanged += OnDataChanged;
        _logger.LogInformation("提醒调度器已启动");
        Recheck("程序启动");
    }

    public void Stop()
    {
        if (!_started)
        {
            return;
        }

        _started = false;
        _timer.Stop();
        _state.DataChanged -= OnDataChanged;
        _logger.LogInformation("提醒调度器已停止");
    }

    private void OnDataChanged(object? sender, EventArgs e)
    {
        if (!_started)
        {
            return;
        }

        // 配置或完成状态变化后立即重新计算当前状态
        Recheck("配置变化");
    }

    private void OnTimerTick(object? sender, EventArgs e)
    {
        _timer.Stop();
        Recheck("定时检查");
    }

    /// <summary>立即重新计算当前提醒状态。</summary>
    public void Recheck(string reason)
    {
        if (!_started || _rechecking)
        {
            return;
        }

        _rechecking = true;
        try
        {
            _timer.Stop();
            var now = DateTime.Now;
            _state.ApplyAutoResumeIfNeeded();

            if (ReminderTime.IsPaused(_state.Data, DateTimeOffset.Now))
            {
                ClearActive("提醒已暂停");
                ScheduleNext(now);
                return;
            }

            var occurrences = ReminderTime.GetActiveOccurrences(_state.Data, now);
            var signature = BuildSignature(occurrences);

            if (signature != _activeSignature)
            {
                if (occurrences.Count == 0)
                {
                    ClearActive("时间段结束");
                }
                else if (_dismissed.Contains(signature))
                {
                    // 本时段已完成或用户已关闭，不再重复弹出
                    ClearActive("本时段已处理");
                }
                else
                {
                    _logger.LogInformation("进入提醒时段：{Signature}（{Reason}）", signature, reason);
                    _active = occurrences;
                    _activeSignature = signature;
                    ReminderActivated?.Invoke(this, new ReminderActivatedEventArgs(occurrences, now));
                    StateChanged?.Invoke(this, EventArgs.Empty);
                }
            }
            else if (occurrences.Count == 0 && _activeSignature is not null)
            {
                ClearActive("时间段结束");
            }
            else
            {
                StateChanged?.Invoke(this, EventArgs.Empty);
            }

            ScheduleNext(now);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "调度检查出现异常");
            ScheduleNext(DateTime.Now);
        }
        finally
        {
            _rechecking = false;
        }
    }

    private void ClearActive(string reason)
    {
        if (_activeSignature is null && _active.Count == 0)
        {
            return;
        }

        _logger.LogInformation("提醒结束：{Reason}", reason);
        _active = Array.Empty<PeriodOccurrence>();
        _activeSignature = null;
        ReminderDeactivated?.Invoke(this, EventArgs.Empty);
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>标记当前时段已处理（全部完成或用户关闭），本时段内不再自动弹出。</summary>
    public void MarkCurrentDismissed()
    {
        if (_activeSignature is null)
        {
            return;
        }

        _dismissed.Add(_activeSignature);
        if (_dismissed.Count > 30)
        {
            _dismissed.RemoveAt(0);
        }

        ClearActive("已完成");
        ScheduleNext(DateTime.Now);
    }

    private void ScheduleNext(DateTime now)
    {
        DateTime? next;
        try
        {
            next = ReminderTime.GetNextBoundary(_state.Data, now);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "计算下一次检查时间失败");
            next = null;
        }

        NextCheckAt = next;
        var delay = next.HasValue ? next.Value - now : TimeSpan.FromMinutes(1);
        if (delay < TimeSpan.FromSeconds(3))
        {
            delay = TimeSpan.FromSeconds(3);
        }

        if (delay > TimeSpan.FromSeconds(60))
        {
            delay = TimeSpan.FromSeconds(60);
        }

        _timer.Interval = delay;
        if (_started)
        {
            _timer.Start();
        }
    }

    public static string BuildSignature(IReadOnlyList<PeriodOccurrence> occurrences)
    {
        if (occurrences.Count == 0)
        {
            return string.Empty;
        }

        return string.Join("|", occurrences
            .OrderBy(o => o.Period.SortOrder)
            .Select(o => $"{o.Date:yyyyMMdd}:{o.Period.Id}"));
    }

    public void Dispose()
    {
        Stop();
        _timer.Tick -= OnTimerTick;
    }
}
