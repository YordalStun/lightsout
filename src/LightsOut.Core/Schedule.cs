namespace LightsOut.Core;

/// <summary>Decides when the nightly schedule should start or stop Lights Out.</summary>
public static class Schedule
{
    /// <summary>The date the current "night" started on, or null if now is outside the start..stop window.</summary>
    public static DateTime? NightOf(DateTime now, TimeSpan start, TimeSpan stop)
    {
        var t = now.TimeOfDay;
        if (start == stop) return null;
        if (start < stop) return t >= start && t < stop ? now.Date : null;     // e.g. 01:00 → 06:00
        if (t >= start) return now.Date;                                         // e.g. 23:30 → 07:00, before midnight
        if (t < stop) return now.Date.AddDays(-1);                               // after midnight
        return null;
    }

    public static bool DayAllowed(DateTime nightOf, ScheduleDays days) => days switch
    {
        // nights before a school or work day: Sunday to Thursday
        ScheduleDays.SchoolAndWorkNights => nightOf.DayOfWeek is not (DayOfWeek.Friday or DayOfWeek.Saturday),
        ScheduleDays.Weekends => nightOf.DayOfWeek is DayOfWeek.Friday or DayOfWeek.Saturday,
        _ => true,
    };

    public static bool ShouldStart(Settings s, DateTime now, TimeSpan idle, DateTime? lastAutoStartNight)
    {
        if (!s.ScheduleOn) return false;
        if (!ClockText.TryParseTime(s.ScheduleStart, out var a) || !ClockText.TryParseTime(s.ScheduleStop, out var b)) return false;
        var night = NightOf(now, a, b);
        if (night is null || !DayAllowed(night.Value, s.ScheduleDays)) return false;
        if (lastAutoStartNight == night) return false;   // once per night: if you wake it, it stays awake
        return idle >= TimeSpan.FromMinutes(5);
    }

    public static bool ShouldStop(Settings s, DateTime now)
    {
        if (!ClockText.TryParseTime(s.ScheduleStart, out var a) || !ClockText.TryParseTime(s.ScheduleStop, out var b)) return false;
        return NightOf(now, a, b) is null;
    }
}
