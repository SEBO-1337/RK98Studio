namespace RK98Studio.Core.Model;

/// <summary>Medien- und Systemfunktionen aus der HID-Consumer-Page (0x0C).</summary>
public sealed record ConsumerKey(ushort Usage, string Label);

public static class ConsumerKeys
{
    public static readonly IReadOnlyList<ConsumerKey> All =
    [
        new(0x00CD, "Play/Pause"),
        new(0x00B5, "Next track"),
        new(0x00B6, "Previous track"),
        new(0x00B7, "Stop"),
        new(0x00E9, "Volume up"),
        new(0x00EA, "Volume down"),
        new(0x00E2, "Mute"),
        new(0x0183, "Media player"),
        new(0x018A, "Email"),
        new(0x0192, "Calculator"),
        new(0x0194, "Explorer"),
        new(0x0223, "Browser home"),
        new(0x0221, "Search"),
        new(0x0224, "Browser back"),
        new(0x0225, "Browser forward"),
        new(0x0227, "Browser refresh"),
        new(0x022A, "Favorites"),
        new(0x006F, "Screen brighter"),
        new(0x0070, "Screen dimmer"),
    ];

    private static readonly Dictionary<ushort, ConsumerKey> ByUsage = All.ToDictionary(k => k.Usage);

    public static string LabelOf(ushort usage) => ByUsage.TryGetValue(usage, out var k) ? k.Label : $"Media 0x{usage:X4}";
}
