using DutyReminder.Core.Models;

namespace DutyReminder.Core.Scheduling;

/// <summary>时间段实例：某个日期上的某个提醒时间段（跨午夜时日期为时间段开始日期）。</summary>
public readonly record struct PeriodOccurrence(ReminderPeriod Period, DateOnly Date);

/// <summary>提醒窗口显示所需的快照（任务 + 值日生 + 完成状态）。</summary>
public sealed class ReminderSnapshot
{
    public DateOnly Date { get; init; }

    public DateTime Now { get; init; }

    public List<PeriodSnapshot> Periods { get; } = new();

    public bool IsEmpty => Periods.Count == 0;

    public int TotalCount => Periods.Sum(p => p.TotalCount);

    public int CompletedCount => Periods.Sum(p => p.CompletedCount);

    public bool AllComplete => Periods.Count > 0 && Periods.All(p => p.AllComplete);
}

public sealed class PeriodSnapshot
{
    public string PeriodId { get; init; } = string.Empty;

    public string PeriodName { get; init; } = string.Empty;

    public DateOnly Date { get; init; }

    public string TimeRangeText { get; init; } = string.Empty;

    public List<TaskSnapshot> Tasks { get; } = new();

    public int TotalCount => Tasks.Sum(t => t.People.Count);

    public int CompletedCount => Tasks.Sum(t => t.People.Count(p => p.IsCompleted));

    public bool AllComplete => Tasks.Count > 0 && Tasks.All(t => t.AllComplete);

    public string ProgressText => TotalCount == 0 ? "未配置值日生" : $"已完成 {CompletedCount} / {TotalCount}";
}

public sealed class TaskSnapshot
{
    public string TaskId { get; init; } = string.Empty;

    public string TaskName { get; init; } = string.Empty;

    public string? Description { get; init; }

    public List<PersonSnapshot> People { get; } = new();

    public bool AllComplete => People.Count > 0 && People.All(p => p.IsCompleted);

    public string StatusText => People.Count == 0 ? "无值日生" : AllComplete ? "已完成" : "进行中";
}

public sealed class PersonSnapshot
{
    public string PersonId { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public bool IsCompleted { get; set; }

    public DateTime? CompletedAt { get; set; }
}

public static class ReminderSnapshotBuilder
{
    /// <summary>根据时间段实例构建提醒快照。</summary>
    public static ReminderSnapshot Build(
        AppData data,
        ScheduleEngine engine,
        CompletionService completions,
        IReadOnlyList<PeriodOccurrence> occurrences,
        DateTime now)
    {
        var snapshot = new ReminderSnapshot
        {
            Date = occurrences.Count > 0 ? occurrences[0].Date : DateOnly.FromDateTime(now),
            Now = now,
        };

        foreach (var occurrence in occurrences)
        {
            var schedule = engine.ComputePeriod(occurrence.Date, occurrence.Period);
            if (schedule.IsSkipped || schedule.Tasks.Count == 0)
            {
                continue;
            }

            var period = new PeriodSnapshot
            {
                PeriodId = schedule.PeriodId,
                PeriodName = schedule.PeriodName,
                Date = occurrence.Date,
                TimeRangeText = occurrence.Period.TimeRangeText,
            };

            foreach (var task in schedule.Tasks)
            {
                var taskSnapshot = new TaskSnapshot
                {
                    TaskId = task.TaskId,
                    TaskName = task.TaskName,
                    Description = task.Description,
                };

                foreach (var personId in task.PersonIds)
                {
                    var person = data.FindPerson(personId);
                    if (person is null || !person.IsActive)
                    {
                        continue;
                    }

                    var record = completions.GetRecord(occurrence.Date, schedule.PeriodId, task.TaskId, personId);
                    taskSnapshot.People.Add(new PersonSnapshot
                    {
                        PersonId = personId,
                        Name = person.Name,
                        IsCompleted = record is not null,
                        CompletedAt = record?.CompletedAt,
                    });
                }

                period.Tasks.Add(taskSnapshot);
            }

            snapshot.Periods.Add(period);
        }

        return snapshot;
    }
}
