using System.IO;
using System.Text.Json;

namespace ChurchCountdownTimer;

/// <summary>Everything the operator chose, remembered between services.</summary>
public sealed class Settings
{
    // Output screen
    public string? OutputDevice { get; set; }
    public bool Overlay { get; set; }
    public string OverlayPosition { get; set; } = "BottomRight";
    public int OverlayScale { get; set; } = 25;
    public int OverlayOpacity { get; set; } = 80;
    public bool KeepOnTop { get; set; } = true;

    // Look
    public string TextColor { get; set; } = "#FFFFFF";
    public string BackgroundColor { get; set; } = "#000000";
    public string WarningColor { get; set; } = "#FFC107";
    public string DangerColor { get; set; } = "#FF3B30";
    public int WarnSeconds { get; set; } = 120;
    public int DangerSeconds { get; set; } = 30;
    public bool AllowOvertime { get; set; } = true;
    public bool FlashOvertime { get; set; } = true;
    public bool ShowProgressBar { get; set; }
    public bool ShowClock { get; set; }
    public string Label { get; set; } = "";

    // Timer
    public int Mode { get; set; }
    public int DurationSeconds { get; set; } = 300;
    public string UntilTime { get; set; } = "10:30";
    public string Presets { get; set; } = "3, 5, 10, 15, 20, 25, 30, 40, 45, 60";
    public List<string> QuickMessages { get; set; } = new()
    {
        "Please wrap up", "5 minutes left", "Time is up", "Look at the screen", "Mic is off", "Next song please",
    };

    // Phone remote
    public bool RemoteEnabled { get; set; }
    public int RemotePort { get; set; } = 8088;
    public string RemotePin { get; set; } = "";

    // This control window: Dark, Light or System (match Windows). The projector screen is not affected.
    public string Appearance { get; set; } = "Dark";

    private static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ChurchCountdownTimer", "settings.json");

    public static Settings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings();
        }
        catch { /* a damaged settings file must never stop the timer from opening */ }
        return new Settings();
    }

    public void Save()
    {
        if (App.TestMode) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { /* saving preferences is best effort */ }
    }
}
