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
        new(1, "Dauerlicht", "Fixed_on", false, true),
        new(2, "Atmen", "Respire", true, true),
        new(3, "Regenbogen", "Rainbow", true, false),
        new(4, "Aufblitzen", "Flash_away", true, true),
        new(5, "Regentropfen", "Raindrops", true, true),
        new(6, "Regenbogenrad", "Rainbow_wheel", true, true),
        new(7, "Wellenringe", "Ripples_shining", true, true),
        new(8, "Sternenhimmel", "Stars_twinkle", true, true),
        new(9, "Retro-Schlange", "Retro_snake", true, true),
        new(10, "Neonstrom", "Neon_stream", true, true),
        new(11, "Reaktion", "Reaction", true, true),
        new(12, "Sinuswelle", "Sine_wave", true, true),
        new(13, "Windmühle", "Rotating windmill", true, false),
        new(14, "Farbwasserfall", "Colorful waterfall", true, false),
        new(15, "Aufblühen", "Blossoming", true, false),
        new(CustomId, "Eigene Farben", "Self-define", false, false),
        new(OffId, "Aus", "OFF", false, false, false),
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
