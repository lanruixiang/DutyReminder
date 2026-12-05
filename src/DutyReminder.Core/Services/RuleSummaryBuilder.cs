using System.Text;
using DutyReminder.Core.Models;
using DutyReminder.Core.Scheduling;

namespace DutyReminder.Core.Services;

/// <summary>规则的说明文字（用于界面列表显示）。</summary>
public static class RuleSummaryBuilder
{
    public static string Build(DutyRule rule, AppData data, SchoolCalendar calendar)
    {
        return Build(rule, data, calendar, DateOnly.FromDateTime(DateTime.Today));
    }

    public static string Build(DutyRule rule, AppData data, SchoolCalendar calendar, DateOnly referenceDate)
    {
        return rule.Type switch
        {
            DutyRuleType.Weekly => BuildWeekly(rule, data),
            DutyRuleType.Rotation => BuildRotation(rule, data, calendar, referenceDate),
            _ => BuildFixedDates(rule, data),
        };
    }

    private static string BuildWeekly(DutyRule rule, AppData data)
    {
        var parts = new List<string>();
        foreach (var entry in rule.Weekly.OrderBy(w => ((int)w.DayOfWeek + 6) % 7))
        {
            if (entry.PersonIds.Count == 0)
            {
                continue;
            }

            parts.Add($"周{DaySchedule.WeekdayText(entry.DayOfWeek)} {Names(data, entry.PersonIds)}");
        }

        return parts.Count == 0 ? "固定星期：尚未设置任何一天的值日生" : "固定星期：" + string.Join("；", parts);
    }

    private static string BuildRotation(DutyRule rule, AppData data, SchoolCalendar calendar, DateOnly referenceDate)
    {
        if (rule.RotationGroups.Count == 0)
        {
            return "轮换：尚未设置轮换分组";
        }

        var span = rule.IntervalDays <= 1
            ? (rule.CycleMode == RotationCycleMode.SchoolDays ? "每个上课日" : "每天")
            : (rule.CycleMode == RotationCycleMode.SchoolDays
                ? $"每 {rule.IntervalDays} 个上课日"
                : $"每 {rule.IntervalDays} 天");

        var sb = new StringBuilder();
        sb.Append($"轮换：共 {rule.RotationGroups.Count} 组，{span}轮换");
        if (rule.AnchorDate is { } anchor)
        {
            sb.Append($"，起点 {anchor:yyyy-MM-dd}");
        }

        var index = RotationCalculator.GetGroupIndex(rule, referenceDate, calendar);
        if (index is not null)
        {
            var group = rule.RotationGroups[index.Value];
            sb.Append($"；{referenceDate:M月d日} 轮到第 {index.Value + 1} 组");
            var names = Names(data, group.PersonIds);
            if (names.Length > 0)
            {
                sb.Append($"（{names}）");
            }
        }

        return sb.ToString();
    }

    private static string BuildFixedDates(DutyRule rule, AppData data)
    {
        if (rule.FixedDates.Count == 0)
        {
            return "按日期：尚未设置任何指定日期";
        }

        var ordered = rule.FixedDates.OrderBy(f => f.Date).Take(4).ToList();
        var parts = ordered.Select(f => $"{f.Date:M月d日} {Names(data, f.PersonIds)}");
        var text = "按日期：" + string.Join("；", parts);
        if (rule.FixedDates.Count > ordered.Count)
        {
            text += $" 等 {rule.FixedDates.Count} 个日期";
        }

        return text;
    }

    public static string Names(AppData data, IEnumerable<string> personIds)
    {
        var names = personIds
            .Select(id => data.FindPerson(id)?.Name)
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .ToList();
        return names.Count == 0 ? "（未设置）" : string.Join("、", names);
    }
}

/// <summary>配置检查结果级别。</summary>
public enum ValidationSeverity
{
    Info,
    Warning,
    Error,
}

public sealed record ValidationIssue(ValidationSeverity Severity, string Message);

/// <summary>数据完整性检查，帮助教师发现自己配置中的问题。</summary>
public static class DataValidator
{
    public static List<ValidationIssue> Validate(AppData data)
    {
        var issues = new List<ValidationIssue>();

        if (data.People.Count == 0)
        {
            issues.Add(new ValidationIssue(ValidationSeverity.Info, "还没有添加值日生，提醒窗口将没有可显示的人员。"));
        }

        if (data.Periods.Count == 0)
        {
            issues.Add(new ValidationIssue(ValidationSeverity.Error, "还没有任何提醒时间段，程序不会自动弹出提醒。"));
        }

        foreach (var period in data.Periods)
        {
            if (period.Start == period.End)
            {
                issues.Add(new ValidationIssue(ValidationSeverity.Error,
                    $"时间段「{period.Name}」的开始时间和结束时间相同，将不会生效。"));
            }

            if (!period.EveryDay && period.Days.Count == 0 && period.ExtraDates.Count == 0)
            {
                issues.Add(new ValidationIssue(ValidationSeverity.Warning,
                    $"时间段「{period.Name}」只设置了指定星期生效，但没有选择任何星期。"));
            }

            if (!data.Tasks.Any(t => t.IsEnabled && t.PeriodId == period.Id))
            {
                issues.Add(new ValidationIssue(ValidationSeverity.Warning,
                    $"时间段「{period.Name}」还没有启用中的值日任务。"));
            }
        }

        // 时间段重叠
        foreach (var a in data.EnabledPeriods)
        {
            foreach (var b in data.EnabledPeriods)
            {
                if (string.CompareOrdinal(a.Id, b.Id) >= 0)
                {
                    continue;
                }

                if (PeriodsOverlap(a, b))
                {
                    issues.Add(new ValidationIssue(ValidationSeverity.Info,
                        $"时间段「{a.Name}」与「{b.Name}」时间重叠，提醒窗口会把它们合并显示。"));
                }
            }
        }

        // 任务所属时间段
        foreach (var task in data.Tasks)
        {
            if (data.FindPeriod(task.PeriodId) is null)
            {
                issues.Add(new ValidationIssue(ValidationSeverity.Warning,
                    $"任务「{task.Name}」所属的时间段已被删除，该任务不会显示。"));
            }

            if (task.Assignment == TaskAssignmentMode.Explicit && task.AssigneeIds.Count == 0)
            {
                issues.Add(new ValidationIssue(ValidationSeverity.Info,
                    $"任务「{task.Name}」选择了「固定值日生」但没有选择人员，将改为使用当天规则计算的值日生。"));
            }

            foreach (var id in task.AssigneeIds.Where(id => data.FindPerson(id) is null))
            {
                issues.Add(new ValidationIssue(ValidationSeverity.Warning,
                    $"任务「{task.Name}」中有一位值日生已被删除，请重新选择。"));
            }
        }

        // 规则
        if (data.EnabledRules.Any() is false && data.People.Count > 0)
        {
            issues.Add(new ValidationIssue(ValidationSeverity.Info,
                "还没有值日规则，提醒窗口无法计算当天由谁值日。请到「值日表 - 值日规则」中添加。"));
        }

        foreach (var rule in data.Rules)
        {
            if (rule.Type == DutyRuleType.Rotation)
            {
                if (rule.RotationGroups.Count == 0)
                {
                    issues.Add(new ValidationIssue(ValidationSeverity.Warning,
                        $"轮换规则「{rule.Name}」还没有分组。"));
                }

                if (rule.AnchorDate is null)
                {
                    issues.Add(new ValidationIssue(ValidationSeverity.Warning,
                        $"轮换规则「{rule.Name}」没有设置起始日期，轮换位置会随日期变化而不稳定。"));
                }
            }

            if (rule.Type == DutyRuleType.Weekly && rule.Weekly.All(w => w.PersonIds.Count == 0))
            {
                issues.Add(new ValidationIssue(ValidationSeverity.Warning,
                    $"固定星期规则「{rule.Name}」还没有设置任何值日生。"));
            }

            if (rule.Type == DutyRuleType.FixedDate && rule.FixedDates.Count == 0)
            {
                issues.Add(new ValidationIssue(ValidationSeverity.Warning,
                    $"按日期规则「{rule.Name}」还没有设置任何日期。"));
            }

            if (!string.IsNullOrEmpty(rule.PeriodId) && data.FindPeriod(rule.PeriodId) is null)
            {
                issues.Add(new ValidationIssue(ValidationSeverity.Warning,
                    $"规则「{rule.Name}」所属的时间段已被删除，该规则不会生效。"));
            }
        }

        // 重名
        var duplicates = data.People
            .GroupBy(p => p.Name.Trim(), StringComparer.CurrentCultureIgnoreCase)
            .Where(g => g.Count() > 1)
            .Select(g => g.Key);
        foreach (var name in duplicates)
        {
            issues.Add(new ValidationIssue(ValidationSeverity.Warning, $"存在同名的值日生「{name}」，请确认是否重复添加。"));
        }

        return issues;
    }

    /// <summary>判断两个时间段是否重叠（考虑跨午夜）。</summary>
    public static bool PeriodsOverlap(ReminderPeriod a, ReminderPeriod b)
    {
        // 以参考日期（周一）展开 48 小时的区间进行判断
        var reference = new DateTime(2024, 1, 1); // 星期一
        var intervals = new List<(DateTime Start, DateTime End)>();
        foreach (var period in new[] { a, b })
        {
            var day = DateOnly.FromDateTime(reference);
            for (var i = 0; i < 2; i++)
            {
                var d = day.AddDays(i);
                var start = d.ToDateTime(period.Start);
                var end = d.ToDateTime(period.End);
                if (period.CrossesMidnight)
                {
                    end = end.AddDays(1);
                }

                intervals.Add((start, end));
            }
        }

        var aIntervals = intervals.Take(2).ToList();
        var bIntervals = intervals.Skip(2).ToList();
        return aIntervals.Any(x => bIntervals.Any(y => x.Start < y.End && y.Start < x.End));
    }
}
