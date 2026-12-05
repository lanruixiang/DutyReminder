using DutyReminder.Core.Models;

namespace DutyReminder.Core.Scheduling;

/// <summary>
/// 循环轮换计算器。使用日期锚点（而不是程序启动时间）推算轮换位置，
/// 因此程序重启、时间调整都不会改变轮换结果。
/// </summary>
public static class RotationCalculator
{
    /// <summary>计算规则在某天使用的分组下标。</summary>
    /// <returns>该日期不在本规则覆盖范围内时返回 null。</returns>
    public static int? GetGroupIndex(DutyRule rule, DateOnly date, SchoolCalendar calendar)
    {
        if (rule.Type != DutyRuleType.Rotation || rule.RotationGroups.Count == 0)
        {
            return null;
        }

        var anchor = rule.AnchorDate ?? DateOnly.FromDateTime(DateTime.Today);
        var interval = Math.Max(1, rule.IntervalDays);
        var groupCount = rule.RotationGroups.Count;

        int position;

        if (rule.CycleMode == RotationCycleMode.CalendarDays)
        {
            var deltaDays = date.DayNumber - anchor.DayNumber;
            if (deltaDays % interval != 0)
            {
                return null;
            }

            position = FloorDiv(deltaDays, interval);
        }
        else
        {
            // 只统计上课日：放假、周末不占用轮换位置，假期后自动顺延。
            if (!calendar.IsSchoolDay(date))
            {
                return null;
            }

            var count = 0;
            if (date >= anchor)
            {
                for (var d = anchor; d < date; d = d.AddDays(1))
                {
                    if (calendar.IsSchoolDay(d))
                    {
                        count++;
                    }
                }
            }
            else
            {
                for (var d = date.AddDays(1); d <= anchor; d = d.AddDays(1))
                {
                    if (calendar.IsSchoolDay(d))
                    {
                        count--;
                    }
                }
            }

            if (count % interval != 0)
            {
                return null;
            }

            position = FloorDiv(count, interval);
        }

        // 保证负数也能正确环绕
        var index = ((position % groupCount) + groupCount) % groupCount;
        return index;
    }

    /// <summary>取得某天使用的轮换分组。</summary>
    public static RotationGroup? GetGroup(DutyRule rule, DateOnly date, SchoolCalendar calendar)
    {
        var index = GetGroupIndex(rule, date, calendar);
        return index is null ? null : rule.RotationGroups[index.Value];
    }

    /// <summary>取得某天下一个值日的日期（用于预览和提示）。</summary>
    public static DateOnly? FindNextDutyDate(DutyRule rule, DateOnly after, SchoolCalendar calendar, int searchDays = 400)
    {
        for (var i = 1; i <= searchDays; i++)
        {
            var d = after.AddDays(i);
            if (GetGroupIndex(rule, d, calendar) is not null && !calendar.IsNoDutyDay(d, rule.PeriodId, out _))
            {
                return d;
            }
        }

        return null;
    }

    /// <summary>取得某天下一个值日的日期（用于预览和提示）。</summary>
    public static DateOnly? FindPreviousDutyDate(DutyRule rule, DateOnly before, SchoolCalendar calendar, int searchDays = 400)
    {
        for (var i = 1; i <= searchDays; i++)
        {
            var d = before.AddDays(-i);
            if (GetGroupIndex(rule, d, calendar) is not null && !calendar.IsNoDutyDay(d, rule.PeriodId, out _))
            {
                return d;
            }
        }

        return null;
    }

    private static int FloorDiv(int value, int divisor)
    {
        var q = value / divisor;
        if (value % divisor != 0 && ((value < 0) != (divisor < 0)))
        {
            q--;
        }

        return q;
    }
}
