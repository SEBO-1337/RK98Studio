namespace RK98Studio.Core.Model;

/// <summary>Ein in der Tastatur eingebauter Lichteffekt.</summary>
/// <param name="Id">Effekt-ID im Einstellungsblock (Byte 33)</param>
/// <param name="Name">Deutscher Name</param>
/// <param name="RkName">Name in der offiziellen RK-Software, zum Wiedererkennen</param>
public sealed record HardwareEffect(byte Id, string Name, string RkName, bool HasSpeed, bool HasColor, bool HasBrightness = true);

public static class HardwareEffects
{
    public const byte OffId = 0;
    public const byte CustomId = 19;

    // Faehigkeiten aus Dev/0215/KB.ini (LedOpt: hw, speed, light, direct, random, colornum)
    public static readonly IReadOnlyList<HardwareEffect> All =
    [
        new(1, "Static", "Fixed_on", false, true),
        new(2, "Breathing", "Respire", true, true),
        new(3, "Rainbow", "Rainbow", true, false),
        new(4, "Flash", "Flash_away", true, true),
        new(5, "Raindrops", "Raindrops", true, true),
        new(6, "Rainbow wheel", "Rainbow_wheel", true, true),
        new(7, "Ripples", "Ripples_shining", true, true),
        new(8, "Starry sky", "Stars_twinkle", true, true),
        new(9, "Retro snake", "Retro_snake", true, true),
        new(10, "Neon stream", "Neon_stream", true, true),
        new(11, "Reaction", "Reaction", true, true),
        new(12, "Sine wave", "Sine_wave", true, true),
        new(13, "Windmill", "Rotating windmill", true, false),
        new(14, "Color waterfall", "Colorful waterfall", true, false),
        new(15, "Blossom", "Blossoming", true, false),
        new(CustomId, "Custom colors", "Self-define", false, false),
        new(OffId, "Off", "OFF", false, false, false),
    ];

    public static HardwareEffect? Get(byte id) => All.FirstOrDefault(e => e.Id == id);

    /// <summary>Helligkeitsstufen, wie die Tastatur sie speichert (Stufe 0..4).</summary>
    public static readonly byte[] BrightnessLevels = [0, 5, 10, 15, 20];

    public const int MaxSpeed = 4;
    public const int ColorMixValue = 7;

    /// <summary>Vorgaben der Farbfelder (wie in der RK-Software).</summary>
    public static readonly Rgb[] Swatches =
    [
        new(255, 0, 0), new(255, 128, 0), new(255, 255, 0), new(0, 255, 0),
        new(0, 0, 255), new(0, 255, 255), new(255, 0, 255), new(255, 255, 255),
    ];
}
