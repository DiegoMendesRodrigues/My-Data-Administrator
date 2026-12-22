using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Contracts.Schedule;

namespace MyDataAdministrator.Application.Monitoring;

/// <summary>Computes the next run of a task (ADR-MDA-047). Daily and weekly times are local to the computer.</summary>
internal static class ScheduleCalculator
{
    /// <summary>The first run strictly after <paramref name="after"/>.</summary>
    public static DateTimeOffset Next(ScheduledTask task, DateTimeOffset after, TimeZoneInfo zone)
    {
        if (task.ScheduleKind == ScheduleKinds.Interval)
        {
            return after.AddSeconds(task.IntervalSeconds);
        }

        var local = TimeZoneInfo.ConvertTime(after, zone);
        for (var day = 0; day <= 8; day++)
        {
            var date = local.Date.AddDays(day);
            if (task.ScheduleKind == ScheduleKinds.Weekly && (int)date.DayOfWeek != task.DayOfWeek)
            {
                continue;
            }

            var wall = date.AddMinutes(task.TimeOfDayMinutes);
            if (zone.IsInvalidTime(wall))
            {
                wall = wall.AddHours(1);
            }

            var candidate = new DateTimeOffset(wall, zone.GetUtcOffset(wall));
            if (candidate > after)
            {
                return candidate;
            }
        }

        return after.AddDays(1);
    }
}
