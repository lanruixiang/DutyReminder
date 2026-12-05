using DutyReminder.Core.Models;

namespace DutyReminder.Core.Scheduling;

/// <summary>提醒时间计算：判断当前所处时间段、计算下一次状态变化时间。</summary>
public static class ReminderTime
{
    /// <summary>判断时间段在指定时刻是否生效（支持跨午夜）。</summary>
    public static bool IsActive(ReminderPeriod period, DateTime now)
        => GetOperatingDate(period, now) is not null;

    /// <summary>
    /// 取得时间段当前实例的「营业日期」。跨午夜时间段在凌晨时属于前一天。
    /// 返回 null 表示当前不在该时间段内。
    /// </summary>
    public static DateOnly? GetOperatingDate(ReminderPeriod period, DateTime now)
    {
        if (!period.IsEnabled || period.Start == period.End)
        {
            return null;
        }

        var time = TimeOnly.FromDateTime(now);
        var today = DateOnly.FromDateTime(now);

        if (period.Start < period.End)
        {
            if (time < period.Start || time >= period.End)
            {
                return null;
            }

            return ScheduleEngine.IsPeriodApplicable(period, today) ? today : null;
        }

        // 跨午夜：例如 23:00 - 01:00
        if (time >= period.Start)
        {
            return ScheduleEngine.IsPeriodApplicable(period, today) ? today : null;
        }

        if (time < period.End)
        {
            var yesterday = today.AddDays(-1);
            return ScheduleEngine.IsPeriodApplicable(period, yesterday) ? yesterday : null;
        }

        return null;
    }

    /// <summary>取得当前所有生效的时间段实例（重叠时间段会同时返回）。</summary>
    public static List<PeriodOccurrence> GetActiveOccurrences(AppData data, DateTime now)
    {
        var result = new List<PeriodOccurrence>();
        foreach (var period in data.EnabledPeriods)
        {
            var date = GetOperatingDate(period, now);
            if (date is not null)
            {
                result.Add(new PeriodOccurrence(period, date.Value));
            }
        }

        return result;
    }

    /// <summary>时间段实例的结束时刻。</summary>
    public static DateTime GetEndAt(ReminderPeriod period, DateOnly occurrenceDate)
    {
        var end = occurrenceDate.ToDateTime(period.End);
        if (period.CrossesMidnight)
        {
            end = end.AddDays(1);
        }

        return end;
    }

    public static DateTime GetStartAt(ReminderPeriod period, DateOnly occurrenceDate)
        => occurrenceDate.ToDateTime(period.Start);

    /// <summary>计算下一次需要重新检查状态的时间（时间段开始/结束、跨天、暂停到期）。</summary>
    public static DateTime? GetNextBoundary(AppData data, DateTime now, int searchDays = 10)
    {
        var candidates = new List<DateTime>();

        var today = DateOnly.FromDateTime(now);
        for (var offset = -1; offset <= searchDays; offset++)
        {
            var date = today.AddDays(offset);
            foreach (var period in data.Periods.Where(p => p.IsEnabled))
            {
                if (period.Start == period.End)
                {
                    continue;
                }

                if (!ScheduleEngine.IsPeriodApplicable(period, date))
                {
                    continue;
                }

                var start = GetStartAt(period, date);
                var end = GetEndAt(period, date);
                if (start > now)
                {
                    candidates.Add(start);
                }

                if (end > now)
                {
                    candidates.Add(end);
                }
            }
        }

        if (data.Settings.PauseUntil is { } pauseUntil)
        {
            var local = pauseUntil.LocalDateTime;
            if (local > now)
            {
                candidates.Add(local);
            }
        }

        return candidates.Count == 0 ? null : candidates.Min();
    }

    /// <summary>是否处于暂停状态（暂停到期后自动视为恢复）。</summary>
    public static bool IsPaused(AppData data, DateTimeOffset now)
    {
        var settings = data.Settings;
        if (!settings.RemindersPaused)
        {
            return false;
        }

        if (settings.PauseUntil is { } until && now >= until)
        {
            return false;
        }

        return true;
    }

    /// <summary>暂停到期的时刻（用于自动恢复后的数据清理）。</summary>
    public static bool ShouldAutoResume(AppData data, DateTimeOffset now)
        => data.Settings.RemindersPaused &&
           data.Settings.PauseUntil is { } until &&
           now >= until;

    public static string DescribePause(AppData data, DateTimeOffset now)
    {
        if (!IsPaused(data, now))
        {
            return "提醒已开启";
        }

        return data.Settings.PauseUntil is { } until
            ? $"提醒已暂停至 {until.LocalDateTime:yyyy-MM-dd HH:mm}"
            : "提醒已暂停（需手动恢复）";
    }
}
