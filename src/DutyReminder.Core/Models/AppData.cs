using System.Collections.ObjectModel;
using System.Text.Json.Serialization;

namespace DutyReminder.Core.Models;

/// <summary>应用全部持久化数据的根对象。</summary>
public sealed class AppData
{
    /// <summary>当前数据结构版本，用于未来迁移。</summary>
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    public AppSettings Settings { get; set; } = new();

    public ObservableCollection<DutyPerson> People { get; set; } = new();

    public ObservableCollection<DutyTask> Tasks { get; set; } = new();

    public ObservableCollection<ReminderPeriod> Periods { get; set; } = new();

    public ObservableCollection<DutyRule> Rules { get; set; } = new();

    public ObservableCollection<SpecialDate> SpecialDates { get; set; } = new();

    public ObservableCollection<DateOverride> DateOverrides { get; set; } = new();

    public ObservableCollection<CompletionRecord> Completions { get; set; } = new();

    public DateTime LastModifiedUtc { get; set; } = DateTime.UtcNow;

    [JsonIgnore]
    public bool HasAnyPeople => People.Count > 0;

    [JsonIgnore]
    public bool HasAnyRules => Rules.Count > 0;

    public DutyPerson? FindPerson(string? id)
        => string.IsNullOrEmpty(id) ? null : People.FirstOrDefault(p => p.Id == id);

    public ReminderPeriod? FindPeriod(string? id)
        => string.IsNullOrEmpty(id) ? null : Periods.FirstOrDefault(p => p.Id == id);

    public DutyTask? FindTask(string? id)
        => string.IsNullOrEmpty(id) ? null : Tasks.FirstOrDefault(t => t.Id == id);

    public DutyRule? FindRule(string? id)
        => string.IsNullOrEmpty(id) ? null : Rules.FirstOrDefault(r => r.Id == id);

    /// <summary>按显示顺序返回启用中的值日生。</summary>
    [JsonIgnore]
    public IEnumerable<DutyPerson> ActivePeople =>
        People.Where(p => p.IsActive).OrderBy(p => p.SortOrder).ThenBy(p => p.Name);

    [JsonIgnore]
    public IEnumerable<DutyTask> EnabledTasks =>
        Tasks.Where(t => t.IsEnabled).OrderBy(t => t.SortOrder).ThenBy(t => t.Name);

    [JsonIgnore]
    public IEnumerable<ReminderPeriod> EnabledPeriods =>
        Periods.Where(p => p.IsEnabled).OrderBy(p => p.SortOrder).ThenBy(p => p.Name);

    [JsonIgnore]
    public IEnumerable<DutyRule> EnabledRules => Rules.Where(r => r.IsEnabled);
}

/// <summary>值日生。</summary>
public sealed class DutyPerson
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    public string Name { get; set; } = string.Empty;

    public bool IsActive { get; set; } = true;

    public string? Note { get; set; }

    public int SortOrder { get; set; }

    public override string ToString() => Name;
}

/// <summary>卫生任务。</summary>
public sealed class DutyTask
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    /// <summary>所属提醒时间段 Id。</summary>
    public string PeriodId { get; set; } = string.Empty;

    /// <summary>值日生来源：由规则计算，或任务上固定指定的值日生。</summary>
    public TaskAssignmentMode Assignment { get; set; } = TaskAssignmentMode.FromRule;

    public ObservableCollection<string> AssigneeIds { get; set; } = new();

    public bool IsEnabled { get; set; } = true;

    public int SortOrder { get; set; }

    public override string ToString() => Name;
}

/// <summary>提醒时间段。</summary>
public sealed class ReminderPeriod
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    public string Name { get; set; } = "新时间段";

    /// <summary>开始时间（本地时间）。</summary>
    public TimeOnly Start { get; set; } = new(7, 0);

    /// <summary>结束时间（本地时间）。若小于开始时间则表示跨越午夜。</summary>
    public TimeOnly End { get; set; } = new(7, 40);

    public bool IsEnabled { get; set; } = true;

    /// <summary>是否每天生效。</summary>
    public bool EveryDay { get; set; } = true;

    /// <summary>当 EveryDay 为 false 时生效的星期。</summary>
    public ObservableCollection<DayOfWeek> Days { get; set; } = new();

    /// <summary>额外生效的指定日期。</summary>
    public ObservableCollection<DateOnly> ExtraDates { get; set; } = new();

    /// <summary>该时间段是否播放提醒音效。</summary>
    public bool PlaySound { get; set; } = true;

    public int SortOrder { get; set; }

    /// <summary>该时间段使用的提醒窗口外观；为空表示使用全局外观设置。</summary>
    public ReminderDisplaySettings? DisplayOverride { get; set; }

    /// <summary>该时间段使用的音效设置；为空表示使用全局音效设置。</summary>
    public SoundSettings? SoundOverride { get; set; }

    [JsonIgnore]
    public bool CrossesMidnight => End <= Start;

    [JsonIgnore]
    public string TimeRangeText =>
        Start.ToString("HH:mm") + " - " + End.ToString("HH:mm") + (CrossesMidnight ? "（次日）" : string.Empty);

    public override string ToString() => Name;
}
