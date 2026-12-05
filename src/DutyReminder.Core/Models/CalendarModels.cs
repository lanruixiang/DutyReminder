using System.Collections.ObjectModel;
using System.Text.Json.Serialization;

namespace DutyReminder.Core.Models;

/// <summary>特殊日期：节假日、特殊值日、补课日。</summary>
public sealed class SpecialDate
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    public SpecialDateKind Kind { get; set; } = SpecialDateKind.NoDuty;

    /// <summary>说明，例如「国庆节」「周六补课」。</summary>
    public string Name { get; set; } = "特殊日期";

    public DateOnly StartDate { get; set; } = DateOnly.FromDateTime(DateTime.Today);

    /// <summary>结束日期；为空表示仅一天。</summary>
    public DateOnly? EndDate { get; set; }

    /// <summary>适用的时间段；为空表示全部时间段（临时特殊值日可指定单个时间段）。</summary>
    public string? PeriodId { get; set; }

    /// <summary>特殊值日日期使用的值日生。</summary>
    public ObservableCollection<string> PersonIds { get; set; } = new();

    public string? Note { get; set; }

    [JsonIgnore]
    public DateOnly EffectiveEnd => EndDate ?? StartDate;

    public bool Contains(DateOnly date) => date >= StartDate && date <= EffectiveEnd;

    public bool MatchesPeriod(string? periodId)
        => string.IsNullOrEmpty(PeriodId) || PeriodId == periodId;

    public override string ToString() => Name;
}

/// <summary>指定日期的临时调整。临时调整不会破坏原有轮换规则。</summary>
public sealed class DateOverride
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    public DateOnly Date { get; set; } = DateOnly.FromDateTime(DateTime.Today);

    /// <summary>适用的时间段；为空表示全部时间段。</summary>
    public string? PeriodId { get; set; }

    public DateOverrideKind Kind { get; set; } = DateOverrideKind.Adjust;

    /// <summary>Adjust：临时增加的值日生。</summary>
    public ObservableCollection<string> AddPersonIds { get; set; } = new();

    /// <summary>Adjust：临时移除的值日生。</summary>
    public ObservableCollection<string> RemovePersonIds { get; set; } = new();

    /// <summary>Adjust：临时取消的任务 Id。</summary>
    public ObservableCollection<string> DisabledTaskIds { get; set; } = new();

    /// <summary>Adjust：临时增加的任务。</summary>
    public ObservableCollection<OverrideTask> ExtraTasks { get; set; } = new();

    /// <summary>FullOverride：当天的完整任务与值日生安排。</summary>
    public ObservableCollection<OverrideTask> FullTasks { get; set; } = new();

    public string? Note { get; set; }

    public bool IsEnabled { get; set; } = true;

    public bool MatchesPeriod(string? periodId)
        => string.IsNullOrEmpty(PeriodId) || PeriodId == periodId;

    public override string ToString() => $"{Date:yyyy-MM-dd} {(Kind == DateOverrideKind.FullOverride ? "完全覆盖" : "临时调整")}";
}

/// <summary>临时调整中使用的任务条目。</summary>
public sealed class OverrideTask
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>引用的任务 Id；为空表示临时自定义任务。</summary>
    public string? TaskId { get; set; }

    /// <summary>任务名称（TaskId 为空时使用）。</summary>
    public string Name { get; set; } = string.Empty;

    public ObservableCollection<string> PersonIds { get; set; } = new();

    public string? Description { get; set; }

    public override string ToString() => Name;
}

/// <summary>任务完成记录。</summary>
public sealed class CompletionRecord
{
    /// <summary>稳定主键：日期|时间段|任务|值日生。</summary>
    public string Id { get; set; } = string.Empty;

    public DateOnly Date { get; set; }

    public string PeriodId { get; set; } = string.Empty;

    public string TaskId { get; set; } = string.Empty;

    public string PersonId { get; set; } = string.Empty;

    public DateTime CompletedAt { get; set; }

    /// <summary>任务名称快照，便于历史查看（即使任务被删除）。</summary>
    public string? TaskName { get; set; }

    /// <summary>值日生姓名快照。</summary>
    public string? PersonName { get; set; }

    public static string BuildId(DateOnly date, string periodId, string taskId, string personId)
        => $"{date:yyyyMMdd}|{periodId}|{taskId}|{personId}";
}
