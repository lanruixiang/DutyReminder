using DutyReminder.Core.Models;
using DutyReminder.Core.Scheduling;
using Xunit;

namespace DutyReminder.Core.Tests;

public class ReminderTimeTests
{
    [Fact]
    public void ActivePeriod_DetectedInsideRange()
    {
        var data = TestData.Create();
        var period = data.AddPeriod("早晨", 7, 0, 7, 40);

        Assert.True(ReminderTime.IsActive(period, new DateTime(2026, 1, 5, 7, 0, 0)));
        Assert.True(ReminderTime.IsActive(period, new DateTime(2026, 1, 5, 7, 20, 0)));
        Assert.False(ReminderTime.IsActive(period, new DateTime(2026, 1, 5, 6, 59, 59)));
        Assert.False(ReminderTime.IsActive(period, new DateTime(2026, 1, 5, 7, 40, 0)));
    }

    [Fact]
    public void CrossMidnightPeriod_IsActiveInBothHalves()
    {
        var data = TestData.Create();
        var period = data.AddPeriod("晚间", 23, 0, 1, 0);

        Assert.True(ReminderTime.IsActive(period, new DateTime(2026, 1, 5, 23, 30, 0)));
        Assert.True(ReminderTime.IsActive(period, new DateTime(2026, 1, 6, 0, 30, 0)));
        Assert.False(ReminderTime.IsActive(period, new DateTime(2026, 1, 6, 1, 0, 0)));
        Assert.False(ReminderTime.IsActive(period, new DateTime(2026, 1, 5, 22, 59, 0)));
    }

    [Fact]
    public void CrossMidnightPeriod_AfterMidnightUsesPreviousDate()
    {
        var data = TestData.Create();
        var period = data.AddPeriod("晚间", 23, 0, 1, 0);

        var opDate = ReminderTime.GetOperatingDate(period, new DateTime(2026, 1, 6, 0, 30, 0));
        Assert.Equal(TestData.Date(2026, 1, 5), opDate);

        var beforeMidnight = ReminderTime.GetOperatingDate(period, new DateTime(2026, 1, 5, 23, 30, 0));
        Assert.Equal(TestData.Date(2026, 1, 5), beforeMidnight);
    }

    [Fact]
    public void PeriodWithSpecificWeekdays_OnlyActiveOnThoseDays()
    {
        var data = TestData.Create();
        var period = data.AddPeriod("早晨", 7, 0, 7, 40, everyDay: false);
        period.Days.Add(DayOfWeek.Monday);

        Assert.True(ReminderTime.IsActive(period, new DateTime(2026, 1, 5, 7, 10, 0)));  // 周一
        Assert.False(ReminderTime.IsActive(period, new DateTime(2026, 1, 6, 7, 10, 0))); // 周二
    }

    [Fact]
    public void OverlappingPeriods_BothActive()
    {
        var data = TestData.Create();
        var p1 = data.AddPeriod("早晨A", 7, 0, 8, 0);
        var p2 = data.AddPeriod("早晨B", 7, 30, 8, 30);

        var active = ReminderTime.GetActiveOccurrences(data, new DateTime(2026, 1, 5, 7, 45, 0));
        Assert.Equal(2, active.Count);
    }

    [Fact]
    public void DisabledPeriod_NeverActive()
    {
        var data = TestData.Create();
        var period = data.AddPeriod();
        period.IsEnabled = false;

        Assert.False(ReminderTime.IsActive(period, new DateTime(2026, 1, 5, 7, 10, 0)));
    }

    [Fact]
    public void NextBoundary_IsStartOfUpcomingPeriod()
    {
        var data = TestData.Create();
        data.AddPeriod("早晨", 7, 0, 7, 40);
        data.AddPeriod("中午", 12, 0, 12, 30);

        var now = new DateTime(2026, 1, 5, 8, 0, 0);
        var next = ReminderTime.GetNextBoundary(data, now);

        Assert.NotNull(next);
        Assert.Equal(new DateTime(2026, 1, 5, 12, 0, 0), next);
    }

    [Fact]
    public void NextBoundary_IncludesEndOfCurrentPeriod()
    {
        var data = TestData.Create();
        data.AddPeriod("早晨", 7, 0, 7, 40);

        var now = new DateTime(2026, 1, 5, 7, 20, 0);
        var next = ReminderTime.GetNextBoundary(data, now);

        Assert.Equal(new DateTime(2026, 1, 5, 7, 40, 0), next);
    }

    [Fact]
    public void NextBoundary_HandlesCrossMidnightEnd()
    {
        var data = TestData.Create();
        data.AddPeriod("晚间", 23, 0, 1, 0);

        var now = new DateTime(2026, 1, 5, 23, 30, 0);
        var next = ReminderTime.GetNextBoundary(data, now);

        Assert.Equal(new DateTime(2026, 1, 6, 1, 0, 0), next);
    }

    [Fact]
    public void PausedWithExpiry_AutoResumes()
    {
        var data = TestData.Create();
        data.Settings.RemindersPaused = true;
        data.Settings.PauseUntil = new DateTimeOffset(2026, 1, 5, 9, 0, 0, TimeSpan.FromHours(8));

        Assert.True(ReminderTime.IsPaused(data, new DateTimeOffset(2026, 1, 5, 8, 0, 0, TimeSpan.FromHours(8))));
        Assert.False(ReminderTime.IsPaused(data, new DateTimeOffset(2026, 1, 5, 9, 1, 0, TimeSpan.FromHours(8))));
        Assert.True(ReminderTime.ShouldAutoResume(data,
            new DateTimeOffset(2026, 1, 5, 9, 1, 0, TimeSpan.FromHours(8))));
    }

    [Fact]
    public void PausedWithoutExpiry_StaysPaused()
    {
        var data = TestData.Create();
        data.Settings.RemindersPaused = true;

        Assert.True(ReminderTime.IsPaused(data, DateTimeOffset.Now.AddYears(1)));
    }
}

public class CompletionTests
{
    [Fact]
    public void Complete_IsIdempotent()
    {
        var data = TestData.Create();
        var person = data.AddPerson("张三");
        var service = new CompletionService(data);
        var date = TestData.Date(2026, 1, 5);

        Assert.True(service.Complete(date, "p1", "t1", person.Id, DateTime.Now));
        Assert.False(service.Complete(date, "p1", "t1", person.Id, DateTime.Now));
        Assert.Single(data.Completions);
        Assert.True(service.IsCompleted(date, "p1", "t1", person.Id));
    }

    [Fact]
    public void Completion_IsIndependentPerPeriod()
    {
        var data = TestData.Create();
        var person = data.AddPerson("张三");
        var service = new CompletionService(data);
        var date = TestData.Date(2026, 1, 5);

        service.Complete(date, "morning", "t1", person.Id, DateTime.Now);

        Assert.False(service.IsCompleted(date, "noon", "t1", person.Id));
        Assert.False(service.IsCompleted(date.AddDays(1), "morning", "t1", person.Id));
    }

    [Fact]
    public void Uncomplete_RemovesRecord()
    {
        var data = TestData.Create();
        var person = data.AddPerson("张三");
        var service = new CompletionService(data);
        var date = TestData.Date(2026, 1, 5);

        service.Complete(date, "p1", "t1", person.Id, DateTime.Now);
        Assert.True(service.Uncomplete(date, "p1", "t1", person.Id));
        Assert.False(service.IsCompleted(date, "p1", "t1", person.Id));
    }

    [Fact]
    public void PruneBefore_RemovesOldRecords()
    {
        var data = TestData.Create();
        var person = data.AddPerson("张三");
        var service = new CompletionService(data);

        service.Complete(TestData.Date(2026, 1, 1), "p1", "t1", person.Id, DateTime.Now);
        service.Complete(TestData.Date(2026, 2, 1), "p1", "t1", person.Id, DateTime.Now);

        var removed = service.PruneBefore(TestData.Date(2026, 1, 15));
        Assert.Equal(1, removed);
        Assert.Single(data.Completions);
    }

    [Fact]
    public void Snapshot_ReflectsCompletionStateAndAllComplete()
    {
        var data = TestData.Create();
        var zhang = data.AddPerson("张三");
        var li = data.AddPerson("李四");
        var period = data.AddPeriod();
        var task = data.AddTask("扫地", period);
        data.AddWeekly(null, (DayOfWeek.Monday, new[] { zhang.Id, li.Id }));

        var engine = new ScheduleEngine(data);
        var completions = new CompletionService(data);
        var date = TestData.Date(2026, 1, 5);
        var now = date.ToDateTime(new TimeOnly(7, 10));

        completions.Complete(date, period.Id, task.Id, zhang.Id, now);
        var snapshot = ReminderSnapshotBuilder.Build(data, engine, completions,
            new[] { new PeriodOccurrence(period, date) }, now);

        Assert.Single(snapshot.Periods);
        Assert.Equal(2, snapshot.TotalCount);
        Assert.Equal(1, snapshot.CompletedCount);
        Assert.False(snapshot.AllComplete);

        completions.Complete(date, period.Id, task.Id, li.Id, now);
        snapshot = ReminderSnapshotBuilder.Build(data, engine, completions,
            new[] { new PeriodOccurrence(period, date) }, now);

        Assert.Equal(2, snapshot.CompletedCount);
        Assert.True(snapshot.AllComplete);
    }
}
