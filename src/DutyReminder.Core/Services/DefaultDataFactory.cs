using DutyReminder.Core.Models;

namespace DutyReminder.Core.Services;

/// <summary>首次启动时创建的默认数据。</summary>
public static class DefaultDataFactory
{
    public static AppData CreateDefault()
    {
        var data = new AppData();
        data.Settings = new AppSettings();

        data.Periods.Add(new ReminderPeriod
        {
            Name = "早晨",
            Start = new TimeOnly(7, 0),
            End = new TimeOnly(7, 40),
            SortOrder = 0,
        });

        data.Periods.Add(new ReminderPeriod
        {
            Name = "中午",
            Start = new TimeOnly(12, 0),
            End = new TimeOnly(12, 30),
            SortOrder = 1,
        });

        data.Periods.Add(new ReminderPeriod
        {
            Name = "下午",
            Start = new TimeOnly(16, 0),
            End = new TimeOnly(17, 0),
            SortOrder = 2,
        });

        var morning = data.Periods[0];
        var noon = data.Periods[1];
        var afternoon = data.Periods[2];

        AddTask(data, "扫地", morning, 0, "清扫教室地面");
        AddTask(data, "擦黑板", morning, 1, "擦干净黑板并整理粉笔槽");
        AddTask(data, "倒垃圾", noon, 0, "清理垃圾桶并套好垃圾袋");
        AddTask(data, "整理讲台", noon, 1, "整理讲台桌面");
        AddTask(data, "拖地", afternoon, 0, "教室地面拖洗");
        AddTask(data, "清理窗台", afternoon, 1, "擦拭窗台和玻璃下方区域");

        return data;
    }

    private static void AddTask(AppData data, string name, ReminderPeriod period, int sort, string description)
    {
        data.Tasks.Add(new DutyTask
        {
            Name = name,
            Description = description,
            PeriodId = period.Id,
            SortOrder = sort,
            Assignment = TaskAssignmentMode.FromRule,
        });
    }

    /// <summary>为一个新规则填入合理的默认值。</summary>
    public static DutyRule CreateRule(string? periodId, DutyRuleType type)
    {
        var rule = new DutyRule
        {
            Type = type,
            PeriodId = periodId,
            AnchorDate = DateOnly.FromDateTime(DateTime.Today),
            CycleMode = RotationCycleMode.SchoolDays,
            IntervalDays = 1,
        };

        switch (type)
        {
            case DutyRuleType.Weekly:
                rule.Name = "固定星期规则";
                foreach (var day in new[]
                         {
                             DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday,
                             DayOfWeek.Friday,
                         })
                {
                    rule.Weekly.Add(new WeeklyAssignment { DayOfWeek = day });
                }

                break;
            case DutyRuleType.Rotation:
                rule.Name = "循环轮换规则";
                break;
            default:
                rule.Name = "按日期规则";
                break;
        }

        return rule;
    }
}
