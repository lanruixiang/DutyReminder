using System.Text;
using DutyReminder.Core.Models;

namespace DutyReminder.Core.Scheduling;

/// <summary>一天的完整值日安排（所有时间段）。</summary>
public sealed class DaySchedule
{
    public DateOnly Date { get; init; }

    public List<PeriodSchedule> Periods { get; } = new();

    public bool HasDuty => Periods.Any(p => !p.IsSkipped && p.Tasks.Count > 0);

    public bool IsHoliday => Periods.Count > 0 && Periods.All(p => p.IsSkipped);

    public string DateText => $"{Date:yyyy年M月d日} 星期{WeekdayText(Date.DayOfWeek)}";

    public static string WeekdayText(DayOfWeek day) => day switch
    {
        DayOfWeek.Monday => "一",
        DayOfWeek.Tuesday => "二",
        DayOfWeek.Wednesday => "三",
        DayOfWeek.Thursday => "四",
        DayOfWeek.Friday => "五",
        DayOfWeek.Saturday => "六",
        _ => "日",
    };
}

/// <summary>某个时间段在指定日期的值日安排。</summary>
public sealed class PeriodSchedule
{
    public string PeriodId { get; init; } = string.Empty;

    public string PeriodName { get; init; } = string.Empty;

    public TimeOnly Start { get; init; }

    public TimeOnly End { get; init; }

    public bool IsSkipped { get; set; }

    public string? SkipReason { get; set; }

    /// <summary>当天该时间段的值日生（来自规则，已经过临时调整）。</summary>
    public List<string> DutyPersonIds { get; } = new();

    public List<TaskSchedule> Tasks { get; } = new();

    /// <summary>生效规则来源说明。</summary>
    public List<string> SourceNotes { get; } = new();

    /// <summary>规则冲突等问题提示。</summary>
    public List<string> Warnings { get; } = new();

    public bool HasTasks => Tasks.Count > 0;
}

/// <summary>某个时间段内的一项值日任务及其值日生。</summary>
public sealed class TaskSchedule
{
    public string TaskId { get; init; } = string.Empty;

    public string TaskName { get; init; } = string.Empty;

    public string? Description { get; init; }

    public List<string> PersonIds { get; init; } = new();

    /// <summary>是否为临时任务 / 虚拟任务（没有对应的任务管理记录）。</summary>
    public bool IsTemporary { get; init; }
}

/// <summary>
/// 值日规则引擎。预览、提醒窗口、首页状态全部调用这里，确保结果一致。
/// 规则优先级（高 → 低）：
/// 1. 指定日期完全覆盖
/// 2. 指定日期的临时调整
/// 3. 特殊日期（特殊值日）
/// 4. 明确指定的日期项（各规则中的「按日期」配置）
/// 5. 固定星期规则
/// 6. 循环轮换 / 周期规则
/// </summary>
public sealed class ScheduleEngine
{
    /// <summary>未配置具体任务时使用的占位任务 Id。</summary>
    public const string VirtualTaskId = "__duty__";

    private readonly AppData _data;

    public ScheduleEngine(AppData data)
    {
        _data = data ?? throw new ArgumentNullException(nameof(data));
        Calendar = new SchoolCalendar(data);
    }

    public SchoolCalendar Calendar { get; }

    public AppData Data => _data;

    public DaySchedule ComputeDay(DateOnly date, bool includeDisabledPeriods = false)
    {
        var day = new DaySchedule { Date = date };
        var periods = _data.Periods
            .OrderBy(p => p.SortOrder)
            .ThenBy(p => p.Start)
            .ToList();

        foreach (var period in periods)
        {
            if (!includeDisabledPeriods && !period.IsEnabled)
            {
                continue;
            }

            day.Periods.Add(ComputePeriod(date, period));
        }

        return day;
    }

    public IEnumerable<DaySchedule> ComputeRange(DateOnly start, int days)
    {
        for (var i = 0; i < days; i++)
        {
            yield return ComputeDay(start.AddDays(i));
        }
    }

    /// <summary>时间段是否在指定日期生效（不考虑节假日）。</summary>
    public static bool IsPeriodApplicable(ReminderPeriod period, DateOnly date)
    {
        if (period.ExtraDates.Contains(date))
        {
            return true;
        }

        return period.EveryDay || period.Days.Contains(date.DayOfWeek);
    }

    public PeriodSchedule ComputePeriod(DateOnly date, ReminderPeriod period)
    {
        var result = new PeriodSchedule
        {
            PeriodId = period.Id,
            PeriodName = period.Name,
            Start = period.Start,
            End = period.End,
        };

        if (!period.IsEnabled)
        {
            result.IsSkipped = true;
            result.SkipReason = "该时间段已停用";
            return result;
        }

        if (!IsPeriodApplicable(period, date))
        {
            result.IsSkipped = true;
            result.SkipReason = "今天不在此时间段的值日范围";
            return result;
        }

        var fullOverride = FindFullOverride(date, period.Id);
        var adjust = FindAdjustOverride(date, period.Id);

        if (fullOverride is null)
        {
            if (Calendar.IsNoDutyDay(date, period.Id, out var reason))
            {
                var forced = adjust is not null &&
                             (adjust.AddPersonIds.Count > 0 || adjust.ExtraTasks.Count > 0 || adjust.RemovePersonIds.Count > 0);
                if (!forced)
                {
                    result.IsSkipped = true;
                    result.SkipReason = reason;
                    return result;
                }

                result.Warnings.Add($"该日为「{reason}」，因存在临时调整仍按调整后的安排执行。");
            }
        }

        // ---------- 指定日期完全覆盖 ----------
        if (fullOverride is not null)
        {
            result.SourceNotes.Add("指定日期完全覆盖" +
                                   (string.IsNullOrWhiteSpace(fullOverride.Note) ? string.Empty : $"：{fullOverride.Note}"));

            foreach (var task in fullOverride.FullTasks)
            {
                var personIds = FilterPeople(task.PersonIds, result.Warnings, $"覆盖任务「{TaskDisplayName(task)}」");
                var taskId = ResolveTaskId(task);
                result.Tasks.Add(new TaskSchedule
                {
                    TaskId = taskId,
                    TaskName = TaskDisplayName(task),
                    Description = task.Description,
                    PersonIds = personIds,
                    IsTemporary = task.TaskId is null,
                });

                foreach (var pid in personIds.Where(p => !result.DutyPersonIds.Contains(p)))
                {
                    result.DutyPersonIds.Add(pid);
                }
            }

            if (result.Tasks.Count == 0 && result.DutyPersonIds.Count == 0)
            {
                result.Warnings.Add("覆盖设置中没有值日任务或值日生。");
            }

            return result;
        }

        // ---------- 规则计算 ----------
        var resolution = ResolvePeople(date, period);
        result.SourceNotes.AddRange(resolution.Notes);
        result.Warnings.AddRange(resolution.Warnings);

        var people = new List<string>(resolution.PersonIds);

        // ---------- 临时调整（增减人员、增减任务） ----------
        if (adjust is not null)
        {
            result.SourceNotes.Add("已应用临时调整" +
                                   (string.IsNullOrWhiteSpace(adjust.Note) ? string.Empty : $"：{adjust.Note}"));

            foreach (var pid in adjust.RemovePersonIds)
            {
                people.Remove(pid);
            }

            foreach (var pid in adjust.AddPersonIds)
            {
                if (_data.FindPerson(pid) is null)
                {
                    result.Warnings.Add("临时调整中增加的值日生不存在或已删除，已忽略。");
                    continue;
                }

                if (!people.Contains(pid))
                {
                    people.Add(pid);
                }
            }
        }

        result.DutyPersonIds.AddRange(people);

        // ---------- 任务 ----------
        var tasks = _data.Tasks
            .Where(t => t.IsEnabled && t.PeriodId == period.Id)
            .OrderBy(t => t.SortOrder)
            .ThenBy(t => t.Name, StringComparer.CurrentCulture)
            .ToList();

        foreach (var task in tasks)
        {
            if (adjust is not null && adjust.DisabledTaskIds.Contains(task.Id))
            {
                result.SourceNotes.Add($"任务「{task.Name}」已被临时取消");
                continue;
            }

            var personIds = task.Assignment == TaskAssignmentMode.Explicit && task.AssigneeIds.Count > 0
                ? FilterPeople(task.AssigneeIds, result.Warnings, $"任务「{task.Name}」")
                : new List<string>(people);

            result.Tasks.Add(new TaskSchedule
            {
                TaskId = task.Id,
                TaskName = task.Name,
                Description = task.Description,
                PersonIds = personIds,
            });
        }

        if (adjust is not null)
        {
            foreach (var extra in adjust.ExtraTasks)
            {
                var personIds = extra.PersonIds.Count > 0
                    ? FilterPeople(extra.PersonIds, result.Warnings, $"临时任务「{TaskDisplayName(extra)}」")
                    : new List<string>(people);

                result.Tasks.Add(new TaskSchedule
                {
                    TaskId = ResolveTaskId(extra),
                    TaskName = TaskDisplayName(extra),
                    Description = extra.Description,
                    PersonIds = personIds,
                    IsTemporary = extra.TaskId is null,
                });
            }
        }

        // 没有任何任务但有值日生时，生成一个占位任务，保证提醒窗口可用。
        if (result.Tasks.Count == 0 && result.DutyPersonIds.Count > 0)
        {
            result.Tasks.Add(new TaskSchedule
            {
                TaskId = VirtualTaskId,
                TaskName = "值日",
                Description = "尚未为该时间段配置具体任务",
                PersonIds = new List<string>(result.DutyPersonIds),
                IsTemporary = true,
            });
        }

        return result;
    }

    public PeriodSchedule? TryComputePeriod(DateOnly date, string periodId)
    {
        var period = _data.FindPeriod(periodId);
        return period is null ? null : ComputePeriod(date, period);
    }

    private DateOverride? FindFullOverride(DateOnly date, string periodId)
        => _data.DateOverrides.FirstOrDefault(o =>
            o.IsEnabled && o.Kind == DateOverrideKind.FullOverride && o.Date == date && o.MatchesPeriod(periodId));

    private DateOverride? FindAdjustOverride(DateOnly date, string periodId)
        => _data.DateOverrides.FirstOrDefault(o =>
            o.IsEnabled && o.Kind == DateOverrideKind.Adjust && o.Date == date && o.MatchesPeriod(periodId));

    private string ResolveTaskId(OverrideTask task)
        => task.TaskId ?? "ovr-" + task.Id;

    private string TaskDisplayName(OverrideTask task)
    {
        if (!string.IsNullOrWhiteSpace(task.TaskId))
        {
            var master = _data.FindTask(task.TaskId);
            if (master is not null)
            {
                return master.Name;
            }
        }

        return string.IsNullOrWhiteSpace(task.Name) ? "临时任务" : task.Name;
    }

    private sealed class PeopleResolution
    {
        public List<string> PersonIds { get; } = new();

        public List<string> Notes { get; } = new();

        public List<string> Warnings { get; } = new();
    }

    private PeopleResolution ResolvePeople(DateOnly date, ReminderPeriod period)
    {
        var result = new PeopleResolution();

        var rules = _data.EnabledRules
            .Where(r => string.IsNullOrEmpty(r.PeriodId) || r.PeriodId == period.Id)
            .OrderBy(r => r.SortOrder)
            .ThenBy(r => r.Name, StringComparer.CurrentCulture)
            .ToList();

        // ---- 3. 特殊值日日期 ----
        var specialDuty = _data.SpecialDates
            .Where(s => s.Kind == SpecialDateKind.SpecialDuty && s.Contains(date) && s.MatchesPeriod(period.Id))
            .OrderBy(s => s.StartDate)
            .ToList();

        if (specialDuty.Count > 0)
        {
            var chosen = specialDuty[0];
            result.PersonIds.AddRange(FilterPeople(chosen.PersonIds, result.Warnings, $"特殊值日「{chosen.Name}」"));
            result.Notes.Add($"特殊值日：{chosen.Name}（{(chosen.StartDate == chosen.EffectiveEnd ? chosen.StartDate.ToString("M月d日") : chosen.StartDate.ToString("M月d日") + "-" + chosen.EffectiveEnd.ToString("M月d日"))}）");

            if (specialDuty.Count > 1)
            {
                result.Warnings.Add("同一天存在多个特殊值日设置，已采用最早配置的一条：" +
                                    string.Join("、", specialDuty.Select(s => s.Name)));
            }

            return result;
        }

        // ---- 4. 明确指定的日期项 ----
        var fixedMatches = new List<(DutyRule Rule, FixedDateAssignment Entry)>();
        foreach (var rule in rules)
        {
            foreach (var entry in rule.FixedDates)
            {
                if (entry.Date == date && entry.PersonIds.Count > 0)
                {
                    fixedMatches.Add((rule, entry));
                }
            }
        }

        if (fixedMatches.Count > 0)
        {
            var chosen = fixedMatches[0];
            result.PersonIds.AddRange(FilterPeople(chosen.Entry.PersonIds, result.Warnings, "指定日期规则"));
            result.Notes.Add($"按日期规则「{chosen.Rule.Name}」");
            ReportConflict(result.Warnings,
                fixedMatches.Select(m => (m.Rule, (IReadOnlyList<string>)m.Entry.PersonIds)).ToList(),
                "按日期规则");
            return result;
        }

        // ---- 5. 固定星期规则 ----
        var weeklyMatches = new List<(DutyRule Rule, WeeklyAssignment Entry)>();
        foreach (var rule in rules.Where(r => r.Type == DutyRuleType.Weekly))
        {
            foreach (var entry in rule.Weekly)
            {
                if (entry.DayOfWeek == date.DayOfWeek && entry.PersonIds.Count > 0)
                {
                    weeklyMatches.Add((rule, entry));
                }
            }
        }

        if (weeklyMatches.Count > 0)
        {
            var chosen = weeklyMatches[0];
            result.PersonIds.AddRange(FilterPeople(chosen.Entry.PersonIds, result.Warnings, "固定星期规则"));
            result.Notes.Add($"固定星期规则「{chosen.Rule.Name}」（星期{DaySchedule.WeekdayText(date.DayOfWeek)}）");
            ReportConflict(result.Warnings,
                weeklyMatches.Select(m => (m.Rule, (IReadOnlyList<string>)m.Entry.PersonIds)).ToList(),
                "固定星期规则");
            return result;
        }

        // ---- 6. 循环轮换 ----
        var rotationMatches = new List<(DutyRule Rule, RotationGroup Group)>();
        foreach (var rule in rules.Where(r => r.Type == DutyRuleType.Rotation))
        {
            var group = RotationCalculator.GetGroup(rule, date, Calendar);
            if (group is not null && group.PersonIds.Count > 0)
            {
                rotationMatches.Add((rule, group));
            }
        }

        if (rotationMatches.Count > 0)
        {
            var chosen = rotationMatches[0];
            result.PersonIds.AddRange(FilterPeople(chosen.Group.PersonIds, result.Warnings, "轮换规则"));
            result.Notes.Add($"轮换规则「{chosen.Rule.Name}」（第 {chosen.Rule.RotationGroups.IndexOf(chosen.Group) + 1} 组）");
            ReportConflict(result.Warnings,
                rotationMatches.Select(m => (m.Rule, (IReadOnlyList<string>)m.Group.PersonIds)).ToList(),
                "轮换规则");
            return result;
        }

        result.Notes.Add("未找到适用的值日规则");
        return result;
    }

    private void ReportConflict(List<string> warnings,
        IReadOnlyList<(DutyRule Rule, IReadOnlyList<string> PersonIds)> matches,
        string levelName)
    {
        var list = matches.ToList();
        if (list.Count <= 1)
        {
            return;
        }

        var signatures = list.Select(m => string.Join(",", m.PersonIds.OrderBy(x => x))).Distinct().ToList();
        if (signatures.Count <= 1)
        {
            return;
        }

        var sb = new StringBuilder();
        sb.Append($"{levelName}冲突：");
        sb.Append(string.Join("；", list.Select(m =>
            $"{m.Rule.Name} = {FormatNames(m.PersonIds)}")));
        sb.Append($"。已按排序优先采用「{list[0].Rule.Name}」，请在值日规则中调整。");
        warnings.Add(sb.ToString());
    }

    private List<string> FilterPeople(IEnumerable<string> ids, List<string> warnings, string context)
    {
        var result = new List<string>();
        foreach (var id in ids)
        {
            if (result.Contains(id))
            {
                continue;
            }

            var person = _data.FindPerson(id);
            if (person is null)
            {
                warnings.Add($"{context} 中指定的值日生已不存在，已忽略。");
                continue;
            }

            if (!person.IsActive)
            {
                warnings.Add($"{context} 中的值日生「{person.Name}」已停用，本次不显示。");
                continue;
            }

            result.Add(id);
        }

        return result;
    }

    public string FormatNames(IEnumerable<string> personIds)
    {
        var names = personIds
            .Select(id => _data.FindPerson(id)?.Name)
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .ToList();
        return names.Count == 0 ? "（无）" : string.Join("、", names);
    }
}
