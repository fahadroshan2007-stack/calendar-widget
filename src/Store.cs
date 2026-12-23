using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CalendarWidget;

class State
{
    public const double MaxTransparency = 90, MinWidth = 380, MinHeight = 260;

    public string View { get; set; } = "week";
    public double Transparency { get; set; } = 15;
    public double? Left { get; set; }
    public double? Top { get; set; }
    public double Width { get; set; } = 760;
    public double Height { get; set; } = 520;
    public bool Locked { get; set; }

    /// <summary>A hand-edited or old file must never make the widget invisible or unusable.</summary>
    public State Sane()
    {
        if (!Address.IsView(View)) View = "week";
        Transparency = Math.Clamp(Transparency, 0, MaxTransparency);
        Width = Math.Clamp(Width, MinWidth, 10000);
        Height = Math.Clamp(Height, MinHeight, 10000);
        return this;
    }

    [JsonIgnore] public byte Alpha => (byte)Math.Round(255 * (1 - Math.Clamp(Transparency, 0, MaxTransparency) / 100));

    /// <summary>Pull a saved position back on screen if a monitor or resolution changed.</summary>
    public static double Fit(double pos, double size, double start, double length) =>
        Math.Max(start, Math.Min(pos, start + length - size));
}

class Store(string dir)
{
    public string Dir => dir;
    string Main => Path.Combine(dir, "settings.json");
    string Backup => Path.Combine(dir, "settings.bak.json");
    static readonly JsonSerializerOptions Opt = new() { WriteIndented = true };

    public State Load()
    {
        foreach (var f in new[] { Main, Backup })
        {
            if (Read(f) is not { } text) continue;
            try { if (JsonSerializer.Deserialize<State>(text) is { } s) return s.Sane(); }
            catch (JsonException) { }
            // Damaged: keep it aside instead of overwriting it.
            try { File.Move(f, Path.Combine(dir, $"unreadable-{DateTime.Now:yyyyMMdd-HHmmss}-{Path.GetFileName(f)}"), true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return new State();
    }

    // Another program (antivirus, backup) may hold the file for a moment. Wait briefly, then carry on without it.
    static string? Read(string f)
    {
        for (int i = 0; i < 5; i++)
        {
            try { return File.ReadAllText(f); }
            catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { return null; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Thread.Sleep(100); }
        }
        return null;
    }

    /// <summary>False if the file could not be written; the caller tries again later.</summary>
    public bool Save(State s)
    {
        try
        {
            Directory.CreateDirectory(dir);
            var tmp = Main + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(s, Opt));
            if (File.Exists(Main)) File.Replace(tmp, Main, Backup);
            else File.Move(tmp, Main);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }
}
