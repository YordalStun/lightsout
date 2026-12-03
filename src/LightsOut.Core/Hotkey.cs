namespace LightsOut.Core;

/// <summary>A keyboard shortcut such as "Win+Alt+L". Key is a Windows virtual-key code.</summary>
public readonly record struct Hotkey(bool Win, bool Ctrl, bool Alt, bool Shift, int Key)
{
    public const uint MOD_ALT = 0x1, MOD_CONTROL = 0x2, MOD_SHIFT = 0x4, MOD_WIN = 0x8, MOD_NOREPEAT = 0x4000;

    public uint Modifiers => (Alt ? MOD_ALT : 0) | (Ctrl ? MOD_CONTROL : 0) | (Shift ? MOD_SHIFT : 0) | (Win ? MOD_WIN : 0) | MOD_NOREPEAT;

    public bool HasModifier => Win || Ctrl || Alt;

    public override string ToString()
    {
        var p = new List<string>();
        if (Win) p.Add("Win");
        if (Ctrl) p.Add("Ctrl");
        if (Alt) p.Add("Alt");
        if (Shift) p.Add("Shift");
        p.Add(KeyName(Key));
        return string.Join("+", p);
    }

    public static bool TryParse(string? s, out Hotkey hk)
    {
        hk = default;
        if (string.IsNullOrWhiteSpace(s)) return false;
        bool win = false, ctrl = false, alt = false, shift = false;
        int key = 0;
        foreach (var raw in s.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            switch (raw.ToLowerInvariant())
            {
                case "win": win = true; break;
                case "ctrl": case "control": ctrl = true; break;
                case "alt": alt = true; break;
                case "shift": shift = true; break;
                default:
                    if (key != 0) return false;
                    key = KeyCode(raw);
                    if (key == 0) return false;
                    break;
            }
        }
        if (key == 0) return false;
        hk = new Hotkey(win, ctrl, alt, shift, key);
        return hk.HasModifier;
    }

    static string KeyName(int vk) => vk switch
    {
        >= 0x30 and <= 0x39 or >= 0x41 and <= 0x5A => ((char)vk).ToString(),
        >= 0x70 and <= 0x87 => "F" + (vk - 0x6F),
        0x20 => "Space",
        0x13 => "Pause",
        0x91 => "ScrollLock",
        0x2D => "Insert",
        0x24 => "Home",
        0x23 => "End",
        _ => "0x" + vk.ToString("X2"),
    };

    static int KeyCode(string name)
    {
        var n = name.ToUpperInvariant();
        if (n.Length == 1 && (char.IsAsciiLetterUpper(n[0]) || char.IsAsciiDigit(n[0]))) return n[0];
        if (n.Length is 2 or 3 && n[0] == 'F' && int.TryParse(n[1..], out int f) && f is >= 1 and <= 24) return 0x6F + f;
        return n switch
        {
            "SPACE" => 0x20,
            "PAUSE" => 0x13,
            "SCROLLLOCK" => 0x91,
            "INSERT" => 0x2D,
            "HOME" => 0x24,
            "END" => 0x23,
            _ when n.StartsWith("0X") && int.TryParse(n[2..], System.Globalization.NumberStyles.HexNumber, null, out int v) => v,
            _ => 0,
        };
    }
}
