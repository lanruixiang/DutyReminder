using DutyReminder.Core.Models;

namespace DutyReminder.Core.Scheduling;

/// <summary>
/// 任务完成状态管理。完成记录使用「日期 + 时间段 + 任务 + 值日生」的稳定主键，
/// 重复点击完成按钮不会产生重复记录，程序重启后也保持已完成状态。
/// </summary>
public sealed class CompletionService
{
    private readonly AppData _data;
    private readonly Dictionary<DateOnly, HashSet<string>> _cache = new();

    public CompletionService(AppData data)
    {
        _data = data ?? throw new ArgumentNullException(nameof(data));
    }

    public static string BuildKey(DateOnly date, string periodId, string taskId, string personId)
        => CompletionRecord.BuildId(date, periodId, taskId, personId);

    public HashSet<string> GetCompletedKeys(DateOnly date)
    {
        if (_cache.TryGetValue(date, out var cached))
        {
            return cached;
        }

        var set = new HashSet<string>(StringComparer.Ordinal);
        foreach (var record in _data.Completions)
        {
            if (record.Date == date)
            {
                set.Add(record.Id);
            }
        }

        _cache[date] = set;
        return set;
    }

    public bool IsCompleted(DateOnly date, string periodId, string taskId, string personId)
        => GetCompletedKeys(date).Contains(BuildKey(date, periodId, taskId, personId));

    public CompletionRecord? GetRecord(DateOnly date, string periodId, string taskId, string personId)
    {
        var key = BuildKey(date, periodId, taskId, personId);
        return _data.Completions.FirstOrDefault(c => c.Id == key);
    }

    /// <summary>
    /// 标记完成（幂等）。已存在记录时返回 false，不会重复写入。
    /// </summary>
    public bool Complete(DateOnly date, string periodId, string taskId, string personId, DateTime now,
        string? taskName = null, string? personName = null)
    {
        var key = BuildKey(date, periodId, taskId, personId);
        var keys = GetCompletedKeys(date);
        if (keys.Contains(key))
        {
            return false;
        }

        _data.Completions.Add(new CompletionRecord
        {
            Id = key,
            Date = date,
            PeriodId = periodId,
            TaskId = taskId,
            PersonId = personId,
            CompletedAt = now,
            TaskName = taskName,
            PersonName = personName,
        });

        keys.Add(key);
        return true;
    }

    /// <summary>撤销完成状态（用于误操作恢复）。</summary>
    public bool Uncomplete(DateOnly date, string periodId, string taskId, string personId)
    {
        var key = BuildKey(date, periodId, taskId, personId);
        var record = _data.Completions.FirstOrDefault(c => c.Id == key);
        if (record is null)
        {
            return false;
        }

        _data.Completions.Remove(record);
        GetCompletedKeys(date).Remove(key);
        return true;
    }

    public int CountCompleted(DateOnly date)
        => _data.Completions.Count(c => c.Date == date);

    public int CountTasksComplete(TaskSchedule task, DateOnly date, string periodId)
        => task.PersonIds.Count(pid => IsCompleted(date, periodId, task.TaskId, pid));

    /// <summary>该时间段内所有任务是否都已完成。</summary>
    public bool IsPeriodComplete(PeriodSchedule schedule, DateOnly date)
    {
        var any = false;
        foreach (var task in schedule.Tasks)
        {
            foreach (var person in task.PersonIds)
            {
                any = true;
                if (!IsCompleted(date, schedule.PeriodId, task.TaskId, person))
                {
                    return false;
                }
            }
        }

        return any;
    }

    public void ClearDate(DateOnly date)
    {
        foreach (var record in _data.Completions.Where(c => c.Date == date).ToList())
        {
            _data.Completions.Remove(record);
        }

        _cache.Remove(date);
    }

    /// <summary>清理指定日期之前的完成记录，避免数据无限增长。</summary>
    public int PruneBefore(DateOnly cutoff)
    {
        var removed = 0;
        foreach (var record in _data.Completions.Where(c => c.Date < cutoff).ToList())
        {
            _data.Completions.Remove(record);
            removed++;
        }

        _cache.Clear();
        return removed;
    }

    public void InvalidateCache() => _cache.Clear();
}
