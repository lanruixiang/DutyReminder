using DutyReminder.App.Services;
using DutyReminder.Core.Models;
using DutyReminder.Core.Scheduling;

namespace DutyReminder.App.ViewModels;

/// <summary>
/// 预览提醒时的日期选择：优先使用当前正在提醒的时段；
/// 如果当前没有值日安排（例如周末），自动跳到最近有值日安排的一天，
/// 保证「预览提醒」总能展示真实的值日内容。
/// </summary>
public static class PreviewOccurrenceBuilder
{
    public static IReadOnlyList<PeriodOccurrence> Build(AppState state, DateTime now, int searchDays = 14)
    {
        var active = ReminderTime.GetActiveOccurrences(state.Data, now);
        if (active.Count > 0)
        {
            return active;
        }

        var engine = state.CreateEngine();
        var today = DateOnly.FromDateTime(now);
        for (var offset = 0; offset < searchDays; offset++)
        {
            var date = today.AddDays(offset);
            var day = engine.ComputeDay(date);
            var occurrences = new List<PeriodOccurrence>();
            foreach (var period in day.Periods)
            {
                if (period.IsSkipped || period.Tasks.Count == 0)
                {
                    continue;
                }

                var model = state.Data.FindPeriod(period.PeriodId);
                if (model is not null)
                {
                    occurrences.Add(new PeriodOccurrence(model, date));
                }
            }

            if (occurrences.Count > 0)
            {
                return occurrences;
            }
        }

        // 完全没有值日安排时，仍然展示今天的时间段，方便检查界面外观
        return state.Data.EnabledPeriods
            .Select(p => new PeriodOccurrence(p, today))
            .ToList();
    }
}
