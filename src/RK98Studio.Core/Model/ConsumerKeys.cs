namespace RK98Studio.Core.Model;

/// <summary>Medien- und Systemfunktionen aus der HID-Consumer-Page (0x0C).</summary>
public sealed record ConsumerKey(ushort Usage, string Label);

public static class ConsumerKeys
{
    public static readonly IReadOnlyList<ConsumerKey> All =
    [
        new(0x00CD, "Wiedergabe/Pause"),
        new(0x00B5, "Nächster Titel"),
        new(0x00B6, "Vorheriger Titel"),
        new(0x00B7, "Stopp"),
        new(0x00E9, "Lauter"),
        new(0x00EA, "Leiser"),
        new(0x00E2, "Stumm"),
        new(0x0183, "Mediaplayer"),
        new(0x018A, "E-Mail"),
        new(0x0192, "Rechner"),
        new(0x0194, "Explorer"),
        new(0x0223, "Browser-Startseite"),
        new(0x0221, "Suche"),
        new(0x0224, "Browser zurück"),
        new(0x0225, "Browser vor"),
        new(0x0227, "Browser neu laden"),
        new(0x022A, "Favoriten"),
        new(0x006F, "Bildschirm heller"),
        new(0x0070, "Bildschirm dunkler"),
    ];

    private static readonly Dictionary<ushort, ConsumerKey> ByUsage = All.ToDictionary(k => k.Usage);

    public static string LabelOf(ushort usage) => ByUsage.TryGetValue(usage, out var k) ? k.Label : $"Medien 0x{usage:X4}";
}
