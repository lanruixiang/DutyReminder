using DutyReminder.Core.Models;

namespace DutyReminder.Core.Tests;

internal static class TestData
{
    public static AppData Create(bool skipWeekends = true)
    {
        var data = new AppData();
        data.Settings.SkipWeekends = skipWeekends;
        return data;
    }

    public static DutyPerson AddPerson(this AppData data, string name, bool active = true)
    {
        var person = new DutyPerson { Name = name, IsActive = active, SortOrder = data.People.Count };
        data.People.Add(person);
        return person;
    }

    public static ReminderPeriod AddPeriod(this AppData data, string name = "早晨", int startHour = 7,
        int startMinute = 0, int endHour = 7, int endMinute = 40, bool everyDay = true)
    {
        var period = new ReminderPeriod
        {
            Name = name,
            Start = new TimeOnly(startHour, startMinute),
            End = new TimeOnly(endHour, endMinute),
            EveryDay = everyDay,
            SortOrder = data.Periods.Count,
        };
        data.Periods.Add(period);
        return period;
    }

    public static DutyTask AddTask(this AppData data, string name, ReminderPeriod period,
        TaskAssignmentMode mode = TaskAssignmentMode.FromRule, params string[] personIds)
    {
        var task = new DutyTask
        {
            Name = name,
            PeriodId = period.Id,
            Assignment = mode,
            SortOrder = data.Tasks.Count,
        };
        foreach (var id in personIds)
        {
            task.AssigneeIds.Add(id);
        }

        data.Tasks.Add(task);
        return task;
    }

    public static DutyRule AddWeekly(this AppData data, string? periodId, params (DayOfWeek Day, string[] People)[] entries)
    {
        var rule = new DutyRule
        {
            Name = "固定星期",
            Type = DutyRuleType.Weekly,
            PeriodId = periodId,
            SortOrder = data.Rules.Count,
        };
        foreach (var (day, people) in entries)
        {
            var assignment = new WeeklyAssignment { DayOfWeek = day };
            foreach (var p in people)
            {
                assignment.PersonIds.Add(p);
            }

            rule.Weekly.Add(assignment);
        }

        data.Rules.Add(rule);
        return rule;
    }

    public static DutyRule AddRotation(this AppData data, DateOnly anchor, string? periodId,
        RotationCycleMode mode, int intervalDays, params string[][] groups)
    {
        var rule = new DutyRule
        {
            Name = "轮换",
            Type = DutyRuleType.Rotation,
            PeriodId = periodId,
            AnchorDate = anchor,
            CycleMode = mode,
            IntervalDays = intervalDays,
            SortOrder = data.Rules.Count,
        };

        foreach (var group in groups)
        {
            var g = new RotationGroup();
            foreach (var p in group)
            {
                g.PersonIds.Add(p);
            }

            rule.RotationGroups.Add(g);
        }

        data.Rules.Add(rule);
        return rule;
    }

    public static DateOnly Date(int year, int month, int day) => new(year, month, day);
}
