using DutyReminder.Core.Models;

namespace DutyReminder.Core.Scheduling;

/// <summary>
/// 校历计算：判断某一天是否为上课日、是否放假、是否为补课日。
/// 所有规则计算都通过这里判断，保证预览和实际提醒结果一致。
/// </summary>
public sealed class SchoolCalendar
{
    private readonly AppData _data;

    public SchoolCalendar(AppData data)
    {
        _data = data ?? throw new ArgumentNullException(nameof(data));
    }

    public IReadOnlyList<SpecialDate> AllSpecialDates => _data.SpecialDates;

    /// <summary>查找覆盖该日期的「不需要值日」特殊日期。</summary>
    public SpecialDate? FindNoDuty(DateOnly date, string? periodId)
        => _data.SpecialDates.FirstOrDefault(s =>
            s.Kind == SpecialDateKind.NoDuty && s.Contains(date) && s.MatchesPeriod(periodId));

    /// <summary>查找覆盖该日期的「特殊值日」特殊日期。</summary>
    public IReadOnlyList<SpecialDate> FindSpecialDuty(DateOnly date, string? periodId)
        => _data.SpecialDates
            .Where(s => s.Kind == SpecialDateKind.SpecialDuty && s.Contains(date) && s.MatchesPeriod(periodId))
            .OrderBy(s => s.StartDate)
            .ToList();

    /// <summary>是否为补课日（周末按上课日计算）。</summary>
    public bool IsMakeupDay(DateOnly date)
        => _data.SpecialDates.Any(s => s.Kind == SpecialDateKind.MakeupDay && s.Contains(date));

    public bool IsWeekend(DateOnly date)
        => date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;

    /// <summary>周末是否被跳过（补课日除外）。</summary>
    public bool IsWeekendSkipped(DateOnly date)
        => _data.Settings.SkipWeekends && IsWeekend(date) && !IsMakeupDay(date);

    /// <summary>
    /// 判断该日期（指定时间段）是否无需值日。
    /// </summary>
    public bool IsNoDutyDay(DateOnly date, string? periodId, out string? reason)
    {
        var holiday = FindNoDuty(date, periodId);
        if (holiday is not null)
        {
            reason = string.IsNullOrWhiteSpace(holiday.Name) ? "特殊日期：不需要值日" : holiday.Name;
            return true;
        }

        if (IsWeekendSkipped(date))
        {
            reason = "周末不需要值日";
            return true;
        }

        reason = null;
        return false;
    }

    /// <summary>
    /// 是否为轮换计数使用的「上课日」。
    /// 周末（未设补课）、不需要值日的特殊日期都不算上课日。
    /// </summary>
    public bool IsSchoolDay(DateOnly date)
    {
        if (IsMakeupDay(date))
        {
            return true;
        }

        if (IsWeekendSkipped(date))
        {
            return false;
        }

        var holiday = FindNoDuty(date, null);
        if (holiday is not null)
        {
            return false;
        }

        // 指定了某个时间段的放假日期不影响其他时间段的轮换计数
        return true;
    }

    /// <summary>统计 [start, end] 之间（含首尾）上课日的数量。</summary>
    public int CountSchoolDays(DateOnly start, DateOnly end)
    {
        if (end < start)
        {
            return -CountSchoolDays(end, start);
        }

        var count = 0;
        for (var d = start; d <= end; d = d.AddDays(1))
        {
            if (IsSchoolDay(d))
            {
                count++;
            }
        }

        return count;
    }
}
