using System.Collections.ObjectModel;

namespace DutyReminder.Core.Models;

/// <summary>值日规则。一个班级可以为不同时间段配置不同的规则。</summary>
public sealed class DutyRule
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    public string Name { get; set; } = "新规则";

    public DutyRuleType Type { get; set; } = DutyRuleType.Weekly;

    public bool IsEnabled { get; set; } = true;

    /// <summary>适用的时间段 Id；为空表示适用于全部时间段。</summary>
    public string? PeriodId { get; set; }

    /// <summary>排序（越小越优先）。同级规则冲突时按此顺序决定并给出提示。</summary>
    public int SortOrder { get; set; }

    // ---------- 固定星期规则 ----------

    /// <summary>每周各天的值日生。未列出的星期视为未配置。</summary>
    public ObservableCollection<WeeklyAssignment> Weekly { get; set; } = new();

    // ---------- 循环轮换 / 周期规则 ----------

    /// <summary>轮换分组，按顺序循环。每组可以有多人。</summary>
    public ObservableCollection<RotationGroup> RotationGroups { get; set; } = new();

    /// <summary>轮换起点日期（锚点），为 null 时视为规则创建日期（不建议）。</summary>
    public DateOnly? AnchorDate { get; set; }

    /// <summary>轮换计数方式。</summary>
    public RotationCycleMode CycleMode { get; set; } = RotationCycleMode.SchoolDays;

    /// <summary>每多少天（或多少个上课日）轮换一次。</summary>
    public int IntervalDays { get; set; } = 1;

    // ---------- 按日期规则 ----------

    /// <summary>指定日期的值日生。</summary>
    public ObservableCollection<FixedDateAssignment> FixedDates { get; set; } = new();

    public override string ToString() => Name;
}

/// <summary>固定星期规则中的一天。</summary>
public sealed class WeeklyAssignment
{
    public DayOfWeek DayOfWeek { get; set; }

    public ObservableCollection<string> PersonIds { get; set; } = new();
}

/// <summary>轮换分组。</summary>
public sealed class RotationGroup
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    public string Name { get; set; } = string.Empty;

    public ObservableCollection<string> PersonIds { get; set; } = new();
}

/// <summary>指定日期的值日生。</summary>
public sealed class FixedDateAssignment
{
    public DateOnly Date { get; set; }

    public ObservableCollection<string> PersonIds { get; set; } = new();

    public string? Note { get; set; }
}
