using LightsOut.Core;

public class ClockTextTests
{
    [Theory]
    [InlineData(23, 14, "It is a quarter past eleven, and the house is quiet.")]
    [InlineData(0, 40, "It is twenty to one, and the house is quiet.")]
    [InlineData(6, 58, "It is seven o'clock, and the morning is coming.")]
    [InlineData(12, 30, "It is half past twelve, and the day goes on.")]
    [InlineData(20, 57, "It is five to nine, and the house is quiet.")]
    [InlineData(3, 2, "It is three o'clock, and the house is quiet.")]
    [InlineData(10, 23, "It is twenty-five past ten, and the morning is coming.")]
    public void Sentence(int h, int m, string expected) => Assert.Equal(expected, ClockText.Sentence(h, m));

    [Fact]
    public void Times()
    {
        Assert.Equal("00:05", ClockText.Time(0, 5, true));
        Assert.Equal("12:05", ClockText.Time(0, 5, false));
        Assert.Equal("1:30 pm", ClockText.TimeWithSuffix(13, 30, false));
        Assert.Equal("the third of December", ClockText.DateWords(new DateTime(2026, 12, 3)));
        Assert.Equal("Chapter Twenty-Four", ClockText.Chapter(0));
        Assert.Equal("Chapter Twenty-Three", ClockText.Chapter(23));
    }

    [Fact]
    public void UntilAlarm()
    {
        var now = new DateTime(2026, 12, 3, 23, 14, 0);
        Assert.Equal("7 h 46 m", ClockText.Duration(ClockText.UntilNext(now, new TimeSpan(7, 0, 0))));
        Assert.Equal("16 min", ClockText.Duration(ClockText.UntilNext(now, new TimeSpan(23, 30, 0))));
        Assert.False(ClockText.TryParseTime("25:00", out _));
        Assert.True(ClockText.TryParseTime(" 7:05 ", out var t) && t == new TimeSpan(7, 5, 0));
    }
}

public class StatusTests
{
    [Fact]
    public void ParsesFencedJson()
    {
        var reply = "```json\n{\"tasks\":[{\"kind\":\"download\",\"name\":\"game_update.zip\",\"percent\":\"62%\",\"time_left\":\"About 2 hours remaining\"},{\"kind\":\"render\",\"name\":\"night_city\",\"percent\":46,\"time_left\":null},{\"kind\":\"render\",\"name\":\"NIGHT_CITY\",\"percent\":46,\"time_left\":null}]}\n```";
        var items = StatusTracker.Parse(reply);
        Assert.Equal(2, items.Count);
        Assert.Equal(62, items[0].Percent);
        Assert.Equal("Download game_update.zip · 62% · About 2 hours remaining", StatusTracker.ShortLine(items[0]));
        Assert.Null(items[1].TimeLeft);
    }

    [Fact]
    public void DropsGuessesWithNoProgress()
    {
        // real replies from the AI test on a desktop with nothing running
        Assert.Empty(StatusTracker.Parse("{\"tasks\":[{\"kind\":\"download\",\"name\":\"batteries for the remote\",\"percent\":null,\"time_left\":null}]}"));
        Assert.Empty(StatusTracker.Parse("{\"tasks\":[{\"kind\":\"download\",\"name\":\"notes.txt\",\"percent\":0,\"time_left\":\"0:00\"}]}"));
        // "time left" that isn't a time is dropped, the task stays
        var u = StatusTracker.Parse("{\"tasks\":[{\"kind\":\"update\",\"name\":\"Windows Update\",\"percent\":35,\"time_left\":\"35%\"}]}");
        Assert.Null(Assert.Single(u).TimeLeft);
        // a task with only a time left is kept
        Assert.Single(StatusTracker.Parse("{\"tasks\":[{\"kind\":\"render\",\"name\":\"Blender\",\"percent\":null,\"time_left\":\"00:12:30\"}]}"));
    }

    [Fact]
    public void BadJsonGivesNothing()
    {
        Assert.Empty(StatusTracker.Parse("I can't see anything"));
        Assert.Empty(StatusTracker.Parse("{\"tasks\": [ {\"kind\": "));
    }

    [Fact]
    public void EstimatesTimeLeftAndFinished()
    {
        var tr = new StatusTracker();
        var t0 = new DateTime(2026, 12, 3, 23, 0, 0);
        tr.Update(new[] { new StatusItem("render", "night_city", 40, null), new StatusItem("download", "a.zip", 90, null) }, t0);
        tr.Update(new[] { new StatusItem("render", "night_city", 45, null) }, t0.AddMinutes(5));
        Assert.Equal("about 55 min", tr.Current[0].TimeLeft);
        Assert.Equal(new[] { "a.zip" }, tr.Finished);
        Assert.Equal("The render of night_city is 45% done, with about 55 min to go.", StatusTracker.StorySentence(tr.Current[0]));
    }
}

public class ScheduleTests
{
    static Settings S(ScheduleDays d = ScheduleDays.EveryNight) => new() { ScheduleOn = true, ScheduleStart = "23:30", ScheduleStop = "07:00", ScheduleDays = d };

    [Fact]
    public void StartsOncePerNightWhenIdle()
    {
        var now = new DateTime(2026, 12, 3, 23, 45, 0); // Thursday
        Assert.True(Schedule.ShouldStart(S(), now, TimeSpan.FromMinutes(6), null));
        Assert.False(Schedule.ShouldStart(S(), now, TimeSpan.FromMinutes(2), null));
        Assert.False(Schedule.ShouldStart(S(), now, TimeSpan.FromMinutes(6), now.Date));
        Assert.True(Schedule.ShouldStart(S(), now.AddHours(2), TimeSpan.FromMinutes(6), null)); // 01:45 Friday belongs to Thursday night
        Assert.Equal(now.Date, Schedule.NightOf(now.AddHours(2), new TimeSpan(23, 30, 0), new TimeSpan(7, 0, 0)));
        Assert.False(Schedule.ShouldStart(S(), new DateTime(2026, 12, 3, 12, 0, 0), TimeSpan.FromHours(1), null));
    }

    [Fact]
    public void Days()
    {
        var fri = new DateTime(2026, 12, 4, 23, 45, 0);
        Assert.False(Schedule.ShouldStart(S(ScheduleDays.SchoolAndWorkNights), fri, TimeSpan.FromMinutes(6), null));
        Assert.True(Schedule.ShouldStart(S(ScheduleDays.Weekends), fri, TimeSpan.FromMinutes(6), null));
        Assert.True(Schedule.ShouldStop(S(), new DateTime(2026, 12, 5, 7, 1, 0)));
        Assert.False(Schedule.ShouldStop(S(), new DateTime(2026, 12, 5, 6, 59, 0)));
    }
}

public class HotkeyTests
{
    [Fact]
    public void RoundTrips()
    {
        Assert.True(Hotkey.TryParse("win + alt + l", out var hk));
        Assert.Equal("Win+Alt+L", hk.ToString());
        Assert.Equal(0x4C, hk.Key);
        Assert.True(Hotkey.TryParse("Ctrl+Shift+F12", out hk));
        Assert.Equal("Ctrl+Shift+F12", hk.ToString());
        Assert.False(Hotkey.TryParse("L", out _));
        Assert.False(Hotkey.TryParse("Shift+L", out _));
        Assert.False(Hotkey.TryParse("Win+Alt+Nope", out _));
    }
}

public class ModelTests
{
    [Fact]
    public void PicksFourBitAndProjector()
    {
        var files = new[]
        {
            new RemoteFile("Qwen2.5-VL-3B-Instruct-f16.gguf", 6_000), new RemoteFile("Qwen2.5-VL-3B-Instruct-Q4_K_M.gguf", 2_000),
            new RemoteFile("Qwen2.5-VL-3B-Instruct-Q8_0.gguf", 3_000), new RemoteFile("mmproj-Qwen2.5-VL-3B-Instruct-f16.gguf", 1_300),
            new RemoteFile("mmproj-Qwen2.5-VL-3B-Instruct-Q8_0.gguf", 800), new RemoteFile("README.md", 5),
        };
        var p = ModelCatalog.PickFiles(files)!.Value;
        Assert.Equal("Qwen2.5-VL-3B-Instruct-Q4_K_M.gguf", p.Model.Path);
        Assert.Equal("mmproj-Qwen2.5-VL-3B-Instruct-Q8_0.gguf", p.Proj.Path);
        Assert.Null(ModelCatalog.PickFiles(new[] { new RemoteFile("x-Q4_K_M.gguf", 1) }));
        Assert.True(ModelCatalog.IsValidRepo("ggml-org/gemma-3-4b-it-GGUF"));
        Assert.False(ModelCatalog.IsValidRepo("https://evil/x"));
    }

    [Fact]
    public void SettingsRoundTrip()
    {
        var path = Path.GetTempFileName();
        new Settings { SeeThrough = 99, Layout = PageLayout.Story }.Save(path);
        var s = Settings.Load(path);
        Assert.Equal(PageLayout.Story, s.Layout);
        Assert.Equal(40, s.SeeThrough);
        File.WriteAllText(path, "{not json");
        Assert.Equal(16, Settings.Load(path).SeeThrough);
    }
}
