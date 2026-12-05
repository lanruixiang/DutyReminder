using System.Collections.Specialized;
using System.Windows.Threading;
using DutyReminder.Core.Models;
using DutyReminder.Core.Scheduling;
using DutyReminder.Infrastructure.Storage;
using Microsoft.Extensions.Logging;

namespace DutyReminder.App.Services;

/// <summary>
/// 应用数据的唯一入口：加载、自动保存、变更通知。
/// 所有界面修改数据后调用 <see cref="MarkDirty"/>，程序会在短暂延迟后自动保存。
/// </summary>
public sealed class AppState : IDisposable
{
    private readonly JsonDataStore _store;
    private readonly ILogger<AppState> _logger;
    private readonly DispatcherTimer _saveTimer;
    private readonly SemaphoreSlim _saveGate = new(1, 1);
    private bool _subscribed;

    public AppState(JsonDataStore store, ILogger<AppState> logger)
    {
        _store = store;
        _logger = logger;
        _saveTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(700),
        };
        _saveTimer.Tick += OnSaveTimerTick;
    }

    public AppData Data { get; private set; } = new();

    public AppPaths Paths => _store.Paths;

    public string DataFilePath => _store.FilePath;

    public bool IsDirty { get; private set; }

    /// <summary>数据发生变更（界面需要刷新）。</summary>
    public event EventHandler? DataChanged;

    /// <summary>保存失败（参数为给用户看的提示）。</summary>
    public event EventHandler<string>? SaveFailed;

    /// <summary>保存成功。</summary>
    public event EventHandler? Saved;

    public bool IsPaused => ReminderTime.IsPaused(Data, DateTimeOffset.Now);

    public LoadResult Load()
    {
        var result = _store.Load();
        Data = result.Data;
        Subscribe(Data);
        if (result.Message is not null)
        {
            _logger.LogWarning("加载数据时出现问题：{Message}", result.Message);
        }

        if (result.Recovered)
        {
            // 数据恢复后立即备份当前状态，避免再次损坏
            _ = SaveNowAsync();
        }

        return result;
    }

    public void ReplaceData(AppData data)
    {
        Unsubscribe(Data);
        Data = data;
        Subscribe(data);
        IsDirty = true;
        DataChanged?.Invoke(this, EventArgs.Empty);
    }

    private void Subscribe(AppData data)
    {
        if (_subscribed)
        {
            return;
        }

        data.People.CollectionChanged += OnCollectionChanged;
        data.Tasks.CollectionChanged += OnCollectionChanged;
        data.Periods.CollectionChanged += OnCollectionChanged;
        data.Rules.CollectionChanged += OnCollectionChanged;
        data.SpecialDates.CollectionChanged += OnCollectionChanged;
        data.DateOverrides.CollectionChanged += OnCollectionChanged;
        data.Completions.CollectionChanged += OnCollectionChanged;
        _subscribed = true;
    }

    private void Unsubscribe(AppData data)
    {
        if (!_subscribed)
        {
            return;
        }

        data.People.CollectionChanged -= OnCollectionChanged;
        data.Tasks.CollectionChanged -= OnCollectionChanged;
        data.Periods.CollectionChanged -= OnCollectionChanged;
        data.Rules.CollectionChanged -= OnCollectionChanged;
        data.SpecialDates.CollectionChanged -= OnCollectionChanged;
        data.DateOverrides.CollectionChanged -= OnCollectionChanged;
        data.Completions.CollectionChanged -= OnCollectionChanged;
        _subscribed = false;
    }

    private void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
        => MarkDirty();

    /// <summary>标记数据已修改：刷新界面并安排自动保存。</summary>
    public void MarkDirty(bool notify = true)
    {
        IsDirty = true;
        _saveTimer.Stop();
        _saveTimer.Start();
        if (notify)
        {
            DataChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private async void OnSaveTimerTick(object? sender, EventArgs e)
    {
        _saveTimer.Stop();
        await SaveNowAsync();
    }

    /// <summary>立即保存（必须在 UI 线程调用；序列化在 UI 线程完成，写盘异步执行）。</summary>
    public async Task SaveNowAsync()
    {
        string json;
        try
        {
            Data.LastModifiedUtc = DateTime.UtcNow;
            json = JsonConfig.Serialize(Data);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "序列化数据失败");
            SaveFailed?.Invoke(this, "保存数据失败：" + ex.Message);
            return;
        }

        await _saveGate.WaitAsync().ConfigureAwait(true);
        try
        {
            await _store.SaveRawAsync(json).ConfigureAwait(true);
            IsDirty = false;
            Saved?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "保存数据文件失败：{Path}", _store.FilePath);
            SaveFailed?.Invoke(this, "保存数据失败：" + ex.Message + "\n请检查磁盘空间或数据目录权限。");
        }
        finally
        {
            _saveGate.Release();
        }
    }

    public SchoolCalendar CreateCalendar() => new(Data);

    public ScheduleEngine CreateEngine() => new(Data);

    public CompletionService CreateCompletionService() => new(Data);

    /// <summary>暂停或恢复提醒。</summary>
    public void SetPaused(bool paused, DateTimeOffset? until = null)
    {
        Data.Settings.RemindersPaused = paused;
        Data.Settings.PauseUntil = paused ? until : null;
        MarkDirty();
    }

    /// <summary>如果暂停已到期，自动恢复。</summary>
    public bool ApplyAutoResumeIfNeeded()
    {
        if (!ReminderTime.ShouldAutoResume(Data, DateTimeOffset.Now))
        {
            return false;
        }

        Data.Settings.RemindersPaused = false;
        Data.Settings.PauseUntil = null;
        _logger.LogInformation("暂停时间已到，提醒自动恢复");
        MarkDirty();
        return true;
    }

    public void Dispose()
    {
        _saveTimer.Stop();
        Unsubscribe(Data);
        _saveGate.Dispose();
    }
}
