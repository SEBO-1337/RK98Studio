using System.IO;
using System.Text.Json;
using Microsoft.Win32;
using RK98Studio.Core.Live;
using RK98Studio.Core.Menu;

namespace RK98Studio.App.Services;

/// <summary>Einstellungen der App (nicht der Tastatur), gespeichert unter %APPDATA%\RK98Studio\settings.json.</summary>
public sealed class AppSettings
{
    public bool CloseToTray { get; set; } = true;
    public bool AskedCloseToTray { get; set; }

    /// <summary>Name des Live-Effekts, der beim Programmstart automatisch laeuft (null = keiner).</summary>
    public string? AutoStartLiveEffect { get; set; }

    public string LastLiveEffect { get; set; } = "Fire";
    public double LiveBrightness { get; set; } = 1.0;

    public double FireIntensity { get; set; } = 0.6;
    public double FireSpeed { get; set; } = 14;
    public string FirePalette { get; set; } = "Fire";
    public double WaveSpeed { get; set; } = 0.35;
    public double WaveSpread { get; set; } = 1.0;
    public bool WaveReverse { get; set; }
    public bool WaveDiagonal { get; set; }
    public bool ReactiveRainbow { get; set; } = true;
    public string ReactiveColor { get; set; } = "#00C8FF";
    public string ReactiveBackground { get; set; } = "#000A19";
    public double ReactiveLifetime { get; set; } = 0.9;
    public double AudioSensitivity { get; set; } = 1.0;
    public bool AudioRainbow { get; set; }

    /// <summary>Liegt das Knopf-Menue auf einer Taste? Zuletzt gelesener Stand, damit es auch im Funkmodus geht.</summary>
    public bool KnobMenuActive { get; set; }

    /// <summary>Was vor dem Menue auf dem Knopf lag (4-Byte-Wert), zum Wiederherstellen.</summary>
    public uint? KnobPreviousAction { get; set; }

    /// <summary>Eintraege des Knopf-Menues; null = Vorgabe.</summary>
    public List<MenuItemConfig>? KnobMenuItems { get; set; }

    /// <summary>Programmtasten: Platz (0 = Strg+Alt+Shift+F1 … 11 = F12) → was die Taste startet.</summary>
    public Dictionary<int, MenuItemConfig>? ProgramKeys { get; set; }

    /// <summary>Plaetze, die zuletzt auf einer Taste lagen (damit es auch ohne Kabel geht).</summary>
    public List<int>? ProgramKeySlotsInUse { get; set; }

    /// <summary>Pruefmodus: nichts laden und nichts speichern.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool ReadOnly { get; init; }

    private static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RK98Studio");
    private static string FilePath => Path.Combine(Dir, "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return (JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new AppSettings()).UpgradeNames();
        }
        catch
        {
            // kaputte Datei: mit Standardwerten weitermachen
        }
        return new AppSettings();
    }

    /// <summary>Deutsche Effektnamen aus Version 0.1.0 uebernehmen.</summary>
    private AppSettings UpgradeNames()
    {
        LastLiveEffect = LiveEffectNames.Upgrade(LastLiveEffect);
        if (AutoStartLiveEffect != null) AutoStartLiveEffect = LiveEffectNames.Upgrade(AutoStartLiveEffect);
        KnobMenuItems = KnobMenuItems?
            .Select(i => i.Kind == MenuItemKind.LiveEffect ? i with { Arg = LiveEffectNames.Upgrade(i.Arg) } : i).ToList();
        return this;
    }

    public void Save()
    {
        if (ReadOnly) return;
        try
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch
        {
            // Einstellungen sind nicht kritisch
        }
    }
}

/// <summary>Autostart ueber HKCU\Software\Microsoft\Windows\CurrentVersion\Run.</summary>
public static class Autostart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "RK98Studio";

    public static bool IsEnabled
    {
        get
        {
            using var k = Registry.CurrentUser.OpenSubKey(RunKey);
            return k?.GetValue(ValueName) is string s && s.Contains(Environment.ProcessPath ?? "\u0000", StringComparison.OrdinalIgnoreCase);
        }
    }

    public static void Set(bool enabled)
    {
        using var k = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled) k.SetValue(ValueName, $"\"{Environment.ProcessPath}\" --tray");
        else k.DeleteValue(ValueName, false);
    }
}
