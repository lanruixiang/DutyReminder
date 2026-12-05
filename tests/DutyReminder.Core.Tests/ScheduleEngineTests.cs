using DutyReminder.Core.Models;
using DutyReminder.Core.Scheduling;
using Xunit;

namespace DutyReminder.Core.Tests;

public class ScheduleEngineTests
{
    [Fact]
    public void WeeklyRule_ReturnsPeopleForMatchingDay()
    {
        var data = TestData.Create();
        var zhang = data.AddPerson("张三");
        var li = data.AddPerson("李四");
        var period = data.AddPeriod();
        data.AddTask("扫地", period);
        data.AddWeekly(null, (DayOfWeek.Monday, new[] { zhang.Id, li.Id }));

        var engine = new ScheduleEngine(data);
        // 2026-01-05 是星期一
        var schedule = engine.ComputePeriod(TestData.Date(2026, 1, 5), period);

        Assert.False(schedule.IsSkipped);
        Assert.Equal(new[] { zhang.Id, li.Id }, schedule.DutyPersonIds);
        Assert.Single(schedule.Tasks);
        Assert.Equal(new[] { zhang.Id, li.Id }, schedule.Tasks[0].PersonIds);
        Assert.Contains("固定星期", schedule.SourceNotes[0]);
    }

    [Fact]
    public void WeeklyRule_NoEntryForDay_ProducesNoPeople()
    {
        var data = TestData.Create();
        var zhang = data.AddPerson("张三");
        var period = data.AddPeriod();
        data.AddTask("扫地", period);
        data.AddWeekly(null, (DayOfWeek.Monday, new[] { zhang.Id }));

        var engine = new ScheduleEngine(data);
        var schedule = engine.ComputePeriod(TestData.Date(2026, 1, 6), period); // 星期二

        Assert.Empty(schedule.DutyPersonIds);
        Assert.Single(schedule.Tasks);
        Assert.Empty(schedule.Tasks[0].PersonIds);
    }

    [Fact]
    public void WeeklyRule_WeekendSkipped()
    {
        var data = TestData.Create();
        var zhang = data.AddPerson("张三");
        var period = data.AddPeriod();
        data.AddWeekdayOnlyFallback(period, zhang.Id);

        var engine = new ScheduleEngine(data);
        var schedule = engine.ComputePeriod(TestData.Date(2026, 1, 10), period); // 星期六

        Assert.True(schedule.IsSkipped);
        Assert.Equal("周末不需要值日", schedule.SkipReason);
    }

    [Fact]
    public void RotationRule_SchoolDays_RotatesEverySchoolDay()
    {
        var data = TestData.Create();
        var a = data.AddPerson("甲");
        var b = data.AddPerson("乙");
        var c = data.AddPerson("丙");
        var period = data.AddPeriod();
        data.AddRotation(TestData.Date(2026, 1, 5), null, RotationCycleMode.SchoolDays, 1,
            new[] { a.Id }, new[] { b.Id }, new[] { c.Id });

        var engine = new ScheduleEngine(data);

        Assert.Equal(new[] { a.Id }, engine.ComputePeriod(TestData.Date(2026, 1, 5), period).DutyPersonIds);
        Assert.Equal(new[] { b.Id }, engine.ComputePeriod(TestData.Date(2026, 1, 6), period).DutyPersonIds);
        Assert.Equal(new[] { c.Id }, engine.ComputePeriod(TestData.Date(2026, 1, 7), period).DutyPersonIds);
        Assert.Equal(new[] { a.Id }, engine.ComputePeriod(TestData.Date(2026, 1, 8), period).DutyPersonIds);
        Assert.Equal(new[] { b.Id }, engine.ComputePeriod(TestData.Date(2026, 1, 9), period).DutyPersonIds);

        // 周六周日跳过，不占用轮换位置
        Assert.True(engine.ComputePeriod(TestData.Date(2026, 1, 10), period).IsSkipped);
        Assert.True(engine.ComputePeriod(TestData.Date(2026, 1, 11), period).IsSkipped);

        // 周一继续轮到第三组
        Assert.Equal(new[] { c.Id }, engine.ComputePeriod(TestData.Date(2026, 1, 12), period).DutyPersonIds);
    }

    [Fact]
    public void RotationRule_SchoolDays_CrossMonthAndYear()
    {
        var data = TestData.Create();
        var a = data.AddPerson("甲");
        var b = data.AddPerson("乙");
        var period = data.AddPeriod();

        // 2026-12-28 星期一，两组轮换
        data.AddRotation(TestData.Date(2026, 12, 28), null, RotationCycleMode.SchoolDays, 1,
            new[] { a.Id }, new[] { b.Id });

        var engine = new ScheduleEngine(data);
        Assert.Equal(new[] { a.Id }, engine.ComputePeriod(TestData.Date(2026, 12, 28), period).DutyPersonIds);
        Assert.Equal(new[] { b.Id }, engine.ComputePeriod(TestData.Date(2026, 12, 29), period).DutyPersonIds);
        // 2026-12-30 星期三 → 甲；2026-12-31 星期四 → 乙
        Assert.Equal(new[] { a.Id }, engine.ComputePeriod(TestData.Date(2026, 12, 30), period).DutyPersonIds);
        Assert.Equal(new[] { b.Id }, engine.ComputePeriod(TestData.Date(2026, 12, 31), period).DutyPersonIds);
        // 2027-01-01 星期五 → 甲
        Assert.Equal(new[] { a.Id }, engine.ComputePeriod(TestData.Date(2027, 1, 1), period).DutyPersonIds);
        // 2027-01-04 星期一（跨周末）→ 乙
        Assert.Equal(new[] { b.Id }, engine.ComputePeriod(TestData.Date(2027, 1, 4), period).DutyPersonIds);
    }

    [Fact]
    public void RotationRule_SchoolDays_HandlesLeapYear()
    {
        var data = TestData.Create();
        var a = data.AddPerson("甲");
        var b = data.AddPerson("乙");
        var period = data.AddPeriod();

        // 2028-02-28 是星期一；2028 是闰年
        data.AddRotation(TestData.Date(2028, 2, 28), null, RotationCycleMode.SchoolDays, 1,
            new[] { a.Id }, new[] { b.Id });

        var engine = new ScheduleEngine(data);
        Assert.Equal(new[] { a.Id }, engine.ComputePeriod(TestData.Date(2028, 2, 28), period).DutyPersonIds);
        Assert.Equal(new[] { b.Id }, engine.ComputePeriod(TestData.Date(2028, 2, 29), period).DutyPersonIds);
        Assert.Equal(new[] { a.Id }, engine.ComputePeriod(TestData.Date(2028, 3, 1), period).DutyPersonIds);
    }

    [Fact]
    public void RotationRule_BeforeAnchor_StillProducesStableResult()
    {
        var data = TestData.Create();
        var a = data.AddPerson("甲");
        var b = data.AddPerson("乙");
        var period = data.AddPeriod();
        data.AddRotation(TestData.Date(2026, 1, 5), null, RotationCycleMode.SchoolDays, 1,
            new[] { a.Id }, new[] { b.Id });

        var engine = new ScheduleEngine(data);
        // 2026-01-02 是星期五
        var schedule = engine.ComputePeriod(TestData.Date(2026, 1, 2), period);
        Assert.Equal(new[] { b.Id }, schedule.DutyPersonIds);
    }

    [Fact]
    public void RotationRule_CalendarDays_WeeklyInterval()
    {
        var data = TestData.Create();
        var a = data.AddPerson("甲");
        var b = data.AddPerson("乙");
        var period = data.AddPeriod();
        data.AddRotation(TestData.Date(2026, 1, 5), null, RotationCycleMode.CalendarDays, 7,
            new[] { a.Id }, new[] { b.Id });

        var engine = new ScheduleEngine(data);
        Assert.Equal(new[] { a.Id }, engine.ComputePeriod(TestData.Date(2026, 1, 5), period).DutyPersonIds);
        // 非轮换日不产生值日生
        Assert.Empty(engine.ComputePeriod(TestData.Date(2026, 1, 6), period).DutyPersonIds);
        Assert.Equal(new[] { b.Id }, engine.ComputePeriod(TestData.Date(2026, 1, 12), period).DutyPersonIds);
        Assert.Equal(new[] { a.Id }, engine.ComputePeriod(TestData.Date(2026, 1, 19), period).DutyPersonIds);
    }

    [Fact]
    public void RotationRule_EveryThreeSchoolDays()
    {
        var data = TestData.Create();
        var a = data.AddPerson("甲");
        var b = data.AddPerson("乙");
        var period = data.AddPeriod();
        data.AddRotation(TestData.Date(2026, 1, 5), null, RotationCycleMode.SchoolDays, 3,
            new[] { a.Id }, new[] { b.Id });

        var engine = new ScheduleEngine(data);
        Assert.Equal(new[] { a.Id }, engine.ComputePeriod(TestData.Date(2026, 1, 5), period).DutyPersonIds);
        Assert.True(engine.ComputePeriod(TestData.Date(2026, 1, 6), period).IsSkipped == false);
        Assert.Empty(engine.ComputePeriod(TestData.Date(2026, 1, 6), period).DutyPersonIds);
        Assert.Empty(engine.ComputePeriod(TestData.Date(2026, 1, 7), period).DutyPersonIds);
        Assert.Equal(new[] { b.Id }, engine.ComputePeriod(TestData.Date(2026, 1, 8), period).DutyPersonIds);
    }

    [Fact]
    public void FixedDateRule_OverridesWeeklyRule()
    {
        var data = TestData.Create();
        var zhang = data.AddPerson("张三");
        var li = data.AddPerson("李四");
        var wang = data.AddPerson("王五");
        var period = data.AddPeriod();
        data.AddWeekly(null, (DayOfWeek.Monday, new[] { zhang.Id }));

        var rule = new DutyRule { Name = "按日期", Type = DutyRuleType.FixedDate };
        rule.FixedDates.Add(new FixedDateAssignment
        {
            Date = TestData.Date(2026, 1, 5),
            PersonIds = { li.Id, wang.Id },
        });
        data.Rules.Add(rule);

        var engine = new ScheduleEngine(data);
        var schedule = engine.ComputePeriod(TestData.Date(2026, 1, 5), period);
        Assert.Equal(new[] { li.Id, wang.Id }, schedule.DutyPersonIds);
        Assert.Contains("按日期", schedule.SourceNotes[0]);

        // 其他日期仍使用固定星期规则
        var other = engine.ComputePeriod(TestData.Date(2026, 1, 12), period);
        Assert.Equal(new[] { zhang.Id }, other.DutyPersonIds);
    }

    [Fact]
    public void SpecialDutyDate_OverridesNormalRules()
    {
        var data = TestData.Create();
        var zhang = data.AddPerson("张三");
        var li = data.AddPerson("李四");
        var period = data.AddPeriod();
        data.AddWeekly(null, (DayOfWeek.Monday, new[] { zhang.Id }));

        data.SpecialDates.Add(new SpecialDate
        {
            Kind = SpecialDateKind.SpecialDuty,
            Name = "大扫除",
            StartDate = TestData.Date(2026, 1, 5),
            PersonIds = { li.Id },
        });

        var engine = new ScheduleEngine(data);
        var schedule = engine.ComputePeriod(TestData.Date(2026, 1, 5), period);
        Assert.Equal(new[] { li.Id }, schedule.DutyPersonIds);
        Assert.Contains("大扫除", schedule.SourceNotes[0]);
    }

    [Fact]
    public void NoDutySpecialDate_SkipsDay()
    {
        var data = TestData.Create();
        var zhang = data.AddPerson("张三");
        var period = data.AddPeriod();
        data.AddWeekly(null, (DayOfWeek.Monday, new[] { zhang.Id }));

        data.SpecialDates.Add(new SpecialDate
        {
            Kind = SpecialDateKind.NoDuty,
            Name = "国庆节",
            StartDate = TestData.Date(2026, 1, 5),
            EndDate = TestData.Date(2026, 1, 7),
        });

        var engine = new ScheduleEngine(data);
        var schedule = engine.ComputePeriod(TestData.Date(2026, 1, 6), period);
        Assert.True(schedule.IsSkipped);
        Assert.Equal("国庆节", schedule.SkipReason);
    }

    [Fact]
    public void MakeupDay_EnablesWeekendDuty()
    {
        var data = TestData.Create();
        var zhang = data.AddPerson("张三");
        var period = data.AddPeriod();
        data.AddWeekly(null, (DayOfWeek.Saturday, new[] { zhang.Id }));

        data.SpecialDates.Add(new SpecialDate
        {
            Kind = SpecialDateKind.MakeupDay,
            Name = "周六补课",
            StartDate = TestData.Date(2026, 1, 10),
        });

        var engine = new ScheduleEngine(data);
        var schedule = engine.ComputePeriod(TestData.Date(2026, 1, 10), period);
        Assert.False(schedule.IsSkipped);
        Assert.Equal(new[] { zhang.Id }, schedule.DutyPersonIds);
    }

    [Fact]
    public void Holiday_DoesNotConsumeRotationPosition()
    {
        var data = TestData.Create();
        var a = data.AddPerson("甲");
        var b = data.AddPerson("乙");
        var period = data.AddPeriod();
        data.AddRotation(TestData.Date(2026, 1, 5), null, RotationCycleMode.SchoolDays, 1,
            new[] { a.Id }, new[] { b.Id });

        data.SpecialDates.Add(new SpecialDate
        {
            Kind = SpecialDateKind.NoDuty,
            Name = "放假日",
            StartDate = TestData.Date(2026, 1, 6),
        });

        var engine = new ScheduleEngine(data);
        // 1/5 甲；1/6 放假；1/7 仍然轮到乙（假期不占用轮换位置）
        Assert.Equal(new[] { a.Id }, engine.ComputePeriod(TestData.Date(2026, 1, 5), period).DutyPersonIds);
        Assert.True(engine.ComputePeriod(TestData.Date(2026, 1, 6), period).IsSkipped);
        Assert.Equal(new[] { b.Id }, engine.ComputePeriod(TestData.Date(2026, 1, 7), period).DutyPersonIds);
    }

    [Fact]
    public void FullOverride_ReplacesTasksAndPeople()
    {
        var data = TestData.Create();
        var zhang = data.AddPerson("张三");
        var li = data.AddPerson("李四");
        var period = data.AddPeriod();
        data.AddWeekly(null, (DayOfWeek.Monday, new[] { zhang.Id }));
        data.AddTask("扫地", period);

        var customTask = data.AddTask("临时搬书", period);

        data.DateOverrides.Add(new DateOverride
        {
            Date = TestData.Date(2026, 1, 5),
            Kind = DateOverrideKind.FullOverride,
            Note = "临时调整",
            FullTasks =
            {
                new OverrideTask { TaskId = customTask.Id, PersonIds = { li.Id } },
            },
        });

        var engine = new ScheduleEngine(data);
        var schedule = engine.ComputePeriod(TestData.Date(2026, 1, 5), period);

        Assert.Single(schedule.Tasks);
        Assert.Equal("临时搬书", schedule.Tasks[0].TaskName);
        Assert.Equal(new[] { li.Id }, schedule.Tasks[0].PersonIds);
        Assert.Contains("完全覆盖", schedule.SourceNotes[0]);
    }

    [Fact]
    public void FullOverride_WorksOnHoliday()
    {
        var data = TestData.Create();
        var zhang = data.AddPerson("张三");
        var period = data.AddPeriod();
        data.AddTask("扫地", period);
        data.SpecialDates.Add(new SpecialDate
        {
            Kind = SpecialDateKind.NoDuty,
            Name = "放假",
            StartDate = TestData.Date(2026, 1, 5),
        });
        data.DateOverrides.Add(new DateOverride
        {
            Date = TestData.Date(2026, 1, 5),
            Kind = DateOverrideKind.FullOverride,
            FullTasks = { new OverrideTask { Name = "大扫除", PersonIds = { zhang.Id } } },
        });

        var engine = new ScheduleEngine(data);
        var schedule = engine.ComputePeriod(TestData.Date(2026, 1, 5), period);
        Assert.False(schedule.IsSkipped);
        Assert.Equal("大扫除", schedule.Tasks[0].TaskName);
        Assert.True(schedule.Tasks[0].IsTemporary);
    }

    [Fact]
    public void AdjustOverride_AddsAndRemovesPeople()
    {
        var data = TestData.Create();
        var zhang = data.AddPerson("张三");
        var li = data.AddPerson("李四");
        var wang = data.AddPerson("王五");
        var period = data.AddPeriod();
        data.AddTask("扫地", period);
        data.AddWeekly(null, (DayOfWeek.Monday, new[] { zhang.Id, li.Id }));

        data.DateOverrides.Add(new DateOverride
        {
            Date = TestData.Date(2026, 1, 5),
            Kind = DateOverrideKind.Adjust,
            AddPersonIds = { wang.Id },
            RemovePersonIds = { li.Id },
        });

        var engine = new ScheduleEngine(data);
        var schedule = engine.ComputePeriod(TestData.Date(2026, 1, 5), period);
        Assert.Equal(new[] { zhang.Id, wang.Id }, schedule.DutyPersonIds);
    }

    [Fact]
    public void AdjustOverride_ExtraAndDisabledTasks()
    {
        var data = TestData.Create();
        var zhang = data.AddPerson("张三");
        var period = data.AddPeriod();
        var sweep = data.AddTask("扫地", period);
        var trash = data.AddTask("倒垃圾", period);
        data.AddWeekly(null, (DayOfWeek.Monday, new[] { zhang.Id }));

        data.DateOverrides.Add(new DateOverride
        {
            Date = TestData.Date(2026, 1, 5),
            Kind = DateOverrideKind.Adjust,
            DisabledTaskIds = { sweep.Id },
            ExtraTasks = { new OverrideTask { Name = "擦窗户", PersonIds = { zhang.Id } } },
        });

        var engine = new ScheduleEngine(data);
        var schedule = engine.ComputePeriod(TestData.Date(2026, 1, 5), period);

        Assert.DoesNotContain(schedule.Tasks, t => t.TaskId == sweep.Id);
        Assert.Contains(schedule.Tasks, t => t.TaskId == trash.Id);
        Assert.Contains(schedule.Tasks, t => t.TaskName == "擦窗户");
    }

    [Fact]
    public void ConflictingRules_ProduceWarningAndDeterministicChoice()
    {
        var data = TestData.Create();
        var zhang = data.AddPerson("张三");
        var li = data.AddPerson("李四");
        var period = data.AddPeriod();
        data.AddTask("扫地", period);
        var first = data.AddWeekly(null, (DayOfWeek.Monday, new[] { zhang.Id }));
        first.SortOrder = 0;

        var second = data.AddWeekly(null, (DayOfWeek.Monday, new[] { li.Id }));
        second.SortOrder = 1;

        var engine = new ScheduleEngine(data);
        var schedule = engine.ComputePeriod(TestData.Date(2026, 1, 5), period);

        Assert.Equal(new[] { zhang.Id }, schedule.DutyPersonIds);
        Assert.Contains(schedule.Warnings, w => w.Contains("冲突"));
    }

    [Fact]
    public void RuleScopedToPeriod_DoesNotAffectOtherPeriods()
    {
        var data = TestData.Create();
        var zhang = data.AddPerson("张三");
        var li = data.AddPerson("李四");
        var morning = data.AddPeriod("早晨", 7, 0, 7, 40);
        var noon = data.AddPeriod("中午", 12, 0, 12, 30);
        data.AddTask("扫地", morning);
        data.AddTask("倒垃圾", noon);
        data.AddWeekly(morning.Id, (DayOfWeek.Monday, new[] { zhang.Id }));
        data.AddWeekly(noon.Id, (DayOfWeek.Monday, new[] { li.Id }));

        var engine = new ScheduleEngine(data);
        var day = engine.ComputeDay(TestData.Date(2026, 1, 5));

        Assert.Equal(new[] { zhang.Id }, day.Periods.Single(p => p.PeriodId == morning.Id).DutyPersonIds);
        Assert.Equal(new[] { li.Id }, day.Periods.Single(p => p.PeriodId == noon.Id).DutyPersonIds);
    }

    [Fact]
    public void ExplicitTaskAssignees_UsedWhenConfigured()
    {
        var data = TestData.Create();
        var zhang = data.AddPerson("张三");
        var li = data.AddPerson("李四");
        var wang = data.AddPerson("王五");
        var period = data.AddPeriod();
        data.AddTask("扫地", period, TaskAssignmentMode.Explicit, zhang.Id);
        data.AddTask("拖地", period, TaskAssignmentMode.Explicit, li.Id);
        data.AddWeekly(null, (DayOfWeek.Monday, new[] { wang.Id }));

        var engine = new ScheduleEngine(data);
        var schedule = engine.ComputePeriod(TestData.Date(2026, 1, 5), period);

        Assert.Equal(new[] { zhang.Id }, schedule.Tasks.Single(t => t.TaskName == "扫地").PersonIds);
        Assert.Equal(new[] { li.Id }, schedule.Tasks.Single(t => t.TaskName == "拖地").PersonIds);
        Assert.Equal(new[] { wang.Id }, schedule.DutyPersonIds);
    }

    [Fact]
    public void InactivePerson_IsFilteredOut()
    {
        var data = TestData.Create();
        var zhang = data.AddPerson("张三", active: false);
        var period = data.AddPeriod();
        data.AddTask("扫地", period);
        data.AddWeekly(null, (DayOfWeek.Monday, new[] { zhang.Id }));

        var engine = new ScheduleEngine(data);
        var schedule = engine.ComputePeriod(TestData.Date(2026, 1, 5), period);

        Assert.Empty(schedule.DutyPersonIds);
        Assert.Contains(schedule.Warnings, w => w.Contains("停用"));
    }

    [Fact]
    public void NoTasksButPeople_CreatesVirtualTask()
    {
        var data = TestData.Create();
        var zhang = data.AddPerson("张三");
        var period = data.AddPeriod();
        data.AddWeekly(null, (DayOfWeek.Monday, new[] { zhang.Id }));

        var engine = new ScheduleEngine(data);
        var schedule = engine.ComputePeriod(TestData.Date(2026, 1, 5), period);

        Assert.Single(schedule.Tasks);
        Assert.Equal(ScheduleEngine.VirtualTaskId, schedule.Tasks[0].TaskId);
        Assert.Equal(new[] { zhang.Id }, schedule.Tasks[0].PersonIds);
    }
}

internal static class ScheduleEngineTestExtensions
{
    public static void AddWeekdayOnlyFallback(this AppData data, ReminderPeriod period, string personId)
    {
        // 仅在周末跳过测试中使用：保证规则存在，便于验证周末跳过逻辑
        data.AddWeekly(null, (DayOfWeek.Monday, new[] { personId }));
    }
}
