using System.Globalization;

namespace LightsOut.Core;

/// <summary>The words on the page: times, dates and the "story" sentence.</summary>
public static class ClockText
{
    static readonly string[] Hours = { "twelve", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven" };
    static readonly string[] Fives = { "", "five", "ten", "a quarter", "twenty", "twenty-five" };
    static readonly string[] Ordinals =
    {
        "", "first", "second", "third", "fourth", "fifth", "sixth", "seventh", "eighth", "ninth", "tenth",
        "eleventh", "twelfth", "thirteenth", "fourteenth", "fifteenth", "sixteenth", "seventeenth", "eighteenth",
        "nineteenth", "twentieth", "twenty-first", "twenty-second", "twenty-third", "twenty-fourth", "twenty-fifth",
        "twenty-sixth", "twenty-seventh", "twenty-eighth", "twenty-ninth", "thirtieth", "thirty-first",
    };
    static readonly string[] Chapters =
    {
        "Twenty-Four", "One", "Two", "Three", "Four", "Five", "Six", "Seven", "Eight", "Nine", "Ten", "Eleven", "Twelve",
        "Thirteen", "Fourteen", "Fifteen", "Sixteen", "Seventeen", "Eighteen", "Nineteen", "Twenty",
        "Twenty-One", "Twenty-Two", "Twenty-Three",
    };

    public static string Time(int hour, int minute, bool use24)
    {
        if (use24) return $"{hour:00}:{minute:00}";
        return $"{(hour % 12 == 0 ? 12 : hour % 12)}:{minute:00}";
    }

    public static string AmPm(int hour) => hour < 12 ? "am" : "pm";

    public static string TimeWithSuffix(int hour, int minute, bool use24) =>
        use24 ? Time(hour, minute, true) : Time(hour, minute, false) + " " + AmPm(hour);

    /// <summary>"It is a quarter past eleven, and the house is quiet."</summary>
    public static string Sentence(int hour, int minute)
    {
        int r = (int)Math.Round(minute / 5.0, MidpointRounding.AwayFromZero) * 5;
        int hh = r > 30 ? hour + 1 : hour;
        string n = Hours[hh % 12];
        int x = hh % 24;
        string tail = x < 5 || x >= 21 ? "and the house is quiet." : x < 12 ? "and the morning is coming." : "and the day goes on.";
        string t = r switch
        {
            0 or 60 => $"It is {n} o'clock",
            30 => $"It is half past {n}",
            < 30 => $"It is {Fives[r / 5]} past {n}",
            _ => $"It is {Fives[(60 - r) / 5]} to {n}",
        };
        return t + ", " + tail;
    }

    public static string Chapter(int hour) => "Chapter " + Chapters[hour];

    public static string DayName(DateTime d) => d.ToString("dddd", CultureInfo.InvariantCulture);

    /// <summary>"the third of December"</summary>
    public static string DateWords(DateTime d) =>
        $"the {Ordinals[d.Day]} of {d.ToString("MMMM", CultureInfo.InvariantCulture)}";

    public static string DayAndDate(DateTime d) =>
        $"{DayName(d)} {d.Day} {d.ToString("MMMM", CultureInfo.InvariantCulture)}";

    public static bool TryParseTime(string? s, out TimeSpan t)
    {
        t = default;
        if (string.IsNullOrWhiteSpace(s)) return false;
        var p = s.Trim().Split(':');
        if (p.Length != 2 || !int.TryParse(p[0], out int h) || !int.TryParse(p[1], out int m)) return false;
        if (h is < 0 or > 23 || m is < 0 or > 59) return false;
        t = new TimeSpan(h, m, 0);
        return true;
    }

    /// <summary>Time until the next occurrence of the alarm.</summary>
    public static TimeSpan UntilNext(DateTime now, TimeSpan at)
    {
        var next = now.Date + at;
        if (next <= now) next = next.AddDays(1);
        return next - now;
    }

    /// <summary>"7 h 46 m" or "12 min".</summary>
    public static string Duration(TimeSpan d)
    {
        int mins = (int)Math.Round(d.TotalMinutes);
        if (mins < 1) return "under a minute";
        return mins >= 60 ? $"{mins / 60} h {mins % 60} m" : $"{mins} min";
    }
}
