using System.Text.Json;
using System.Text.Json.Serialization;

namespace LightsOut.Core;

public enum OverlayMode { NightPage, Blackout }
public enum PageLayout { BigClock, Story, ClockAndNotes }
public enum DesktopLook { EInk, Colour }
public enum PageFont { Book, Sans }
public enum PageScreens { Main, All }
public enum OtherScreens { Black, EInk }
public enum AiHardware { Auto, GraphicsCard, Cpu }
public enum ScreenshotQuality { Full, Balanced }
public enum ScheduleDays { EveryNight, SchoolAndWorkNights, Weekends }

/// <summary>Everything the user can change. Saved as JSON next to the app, so the folder stays portable.</summary>
public sealed class Settings
{
    // General
    public OverlayMode Mode { get; set; } = OverlayMode.NightPage;
    public bool MuteSound { get; set; } = true;
    public bool RestoreSoundOnWake { get; set; } = true;
    public bool StartWithWindows { get; set; }
    public bool KeepAwake { get; set; } = true;
    public bool DimBacklight { get; set; } = true;

    // Night Page
    public PageLayout Layout { get; set; } = PageLayout.BigClock;
    public DesktopLook DesktopLook { get; set; } = DesktopLook.EInk;
    /// <summary>Seconds between desktop refreshes behind the page. 0 = live, -1 = frozen.</summary>
    public int CalmMotionSeconds { get; set; } = 60;
    public bool DisableWindowsAnimations { get; set; } = true;
    public int SeeThrough { get; set; } = 16;
    public int Brightness { get; set; } = 75;
    public string TextColour { get; set; } = "#C9BBA3";
    public PageFont Font { get; set; } = PageFont.Book;
    public bool Dust { get; set; }
    public int DustAmount { get; set; } = 45;
    public bool PaperGrain { get; set; } = true;

    // Clock and alarm
    public bool Use24Hour { get; set; } = true;
    public bool ShowDate { get; set; } = true;
    public bool ShowAlarm { get; set; } = true;
    public string AlarmTime { get; set; } = "07:00";

    // Screens
    public PageScreens PageOn { get; set; } = PageScreens.Main;
    public OtherScreens OtherScreens { get; set; } = OtherScreens.Black;

    // Wake and shortcuts
    public bool MouseWakes { get; set; }
    public int FadeMs { get; set; } = 1000;
    public string HotkeyNightPage { get; set; } = "Win+Alt+L";
    public string HotkeyBlackout { get; set; } = "Win+Alt+O";

    // AI status notes
    public bool AiEnabled { get; set; } = true;
    public int AiEveryMinutes { get; set; } = 5;
    public bool AiDownloads { get; set; } = true;
    public bool AiRenders { get; set; } = true;
    public bool AiInstalls { get; set; } = true;
    public bool AiOther { get; set; } = true;
    public bool AiInBlackout { get; set; }
    public AiHardware AiRunOn { get; set; } = AiHardware.Auto;
    public ScreenshotQuality AiQuality { get; set; } = ScreenshotQuality.Full;
    public string AiModel { get; set; } = "";
    public List<string> CustomModels { get; set; } = new();

    // Schedule
    public bool ScheduleOn { get; set; }
    public string ScheduleStart { get; set; } = "23:30";
    public string ScheduleStop { get; set; } = "07:00";
    public ScheduleDays ScheduleDays { get; set; } = ScheduleDays.EveryNight;

    public bool FirstRunDone { get; set; }

    public static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static Settings Load(string path)
    {
        try
        {
            if (File.Exists(path))
                return (JsonSerializer.Deserialize<Settings>(File.ReadAllText(path), Json) ?? new Settings()).Clamp();
        }
        catch { /* a broken file falls back to defaults rather than stopping the app */ }
        return new Settings();
    }

    public void Save(string path)
    {
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, Json));
        File.Move(tmp, path, true);
    }

    public Settings Clamp()
    {
        SeeThrough = Math.Clamp(SeeThrough, 0, 40);
        Brightness = Math.Clamp(Brightness, 20, 100);
        DustAmount = Math.Clamp(DustAmount, 10, 120);
        AiEveryMinutes = Math.Clamp(AiEveryMinutes, 1, 60);
        FadeMs = Math.Clamp(FadeMs, 0, 5000);
        if (!ClockText.TryParseTime(AlarmTime, out _)) AlarmTime = "07:00";
        if (!ClockText.TryParseTime(ScheduleStart, out _)) ScheduleStart = "23:30";
        if (!ClockText.TryParseTime(ScheduleStop, out _)) ScheduleStop = "07:00";
        CustomModels ??= new();
        return this;
    }
}
