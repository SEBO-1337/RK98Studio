namespace RK98Studio.Core.Model;

/// <summary>
/// Der 128-Byte-Einstellungsblock (Befehl 0x04/0x84). Nur die bekannten Felder werden angefasst,
/// alles andere bleibt byte-genau erhalten (lesen → aendern → zurueckschreiben).
/// </summary>
public sealed class LightingSettings
{
    public const int Length = 128;
    private const int ModeOffset = 33;
    private const int EffectTableOffset = 83; // je Effekt 2 Byte: Helligkeit, (Tempo << 4 | Farbe)

    private readonly byte[] _raw;

    public LightingSettings(byte[] raw)
    {
        if (raw.Length != Length) throw new ArgumentException($"Einstellungsblock muss {Length} Byte lang sein");
        _raw = (byte[])raw.Clone();
    }

    public byte[] ToArray() => (byte[])_raw.Clone();

    /// <summary>Plausibilitaetspruefung: Endmarke 5A A5 vorhanden.</summary>
    public bool LooksValid => _raw[126] == 0x5A && _raw[127] == 0xA5;

    public byte ActiveEffect
    {
        get => _raw[ModeOffset];
        set => _raw[ModeOffset] = value;
    }

    private static int BrightnessOffset(byte effectId) => EffectTableOffset + 2 * effectId;
    private static int SpeedColorOffset(byte effectId) => EffectTableOffset + 2 * effectId + 1;

    private static void CheckId(byte effectId)
    {
        if (SpeedColorOffset(effectId) >= 126) throw new ArgumentOutOfRangeException(nameof(effectId));
    }

    /// <summary>Helligkeitsstufe 0..4 (gespeichert als 0/5/10/15/20).</summary>
    public int GetBrightnessLevel(byte effectId)
    {
        CheckId(effectId);
        var raw = _raw[BrightnessOffset(effectId)];
        var levels = HardwareEffects.BrightnessLevels;
        var best = 0;
        for (var i = 0; i < levels.Length; i++)
            if (Math.Abs(levels[i] - raw) < Math.Abs(levels[best] - raw)) best = i;
        return best;
    }

    public void SetBrightnessLevel(byte effectId, int level)
    {
        CheckId(effectId);
        _raw[BrightnessOffset(effectId)] = HardwareEffects.BrightnessLevels[Math.Clamp(level, 0, 4)];
    }

    public int GetSpeed(byte effectId)
    {
        CheckId(effectId);
        return Math.Min(_raw[SpeedColorOffset(effectId)] >> 4, HardwareEffects.MaxSpeed);
    }

    public void SetSpeed(byte effectId, int speed)
    {
        CheckId(effectId);
        var o = SpeedColorOffset(effectId);
        _raw[o] = (byte)((Math.Clamp(speed, 0, HardwareEffects.MaxSpeed) << 4) | (_raw[o] & 0x0F));
    }

    /// <summary>True = „Farbmix“ (bunte Farben), false = feste Farbe aus dem Effektfarben-Block.</summary>
    public bool GetColorMix(byte effectId)
    {
        CheckId(effectId);
        return (_raw[SpeedColorOffset(effectId)] & 0x0F) == HardwareEffects.ColorMixValue;
    }

    public void SetColorMix(byte effectId, bool mix)
    {
        CheckId(effectId);
        var o = SpeedColorOffset(effectId);
        _raw[o] = (byte)((_raw[o] & 0xF0) | (mix ? HardwareEffects.ColorMixValue : 0));
    }
}

/// <summary>Effektfarben (Befehl 0x0A/0x8A): 20 Effekte à 7 RGB-Tripel; Tripel 0 = gewaehlte Farbe.</summary>
public sealed class EffectColors
{
    public const int Length = 420;
    private const int BytesPerEffect = 21;
    private readonly byte[] _raw;

    public EffectColors(byte[] raw)
    {
        if (raw.Length != Length) throw new ArgumentException($"Effektfarben muessen {Length} Byte lang sein");
        _raw = (byte[])raw.Clone();
    }

    public byte[] ToArray() => (byte[])_raw.Clone();

    public Rgb GetColor(byte effectId)
    {
        var o = effectId * BytesPerEffect;
        return new Rgb(_raw[o], _raw[o + 1], _raw[o + 2]);
    }

    public void SetColor(byte effectId, Rgb c)
    {
        if (effectId >= Length / BytesPerEffect) throw new ArgumentOutOfRangeException(nameof(effectId));
        var o = effectId * BytesPerEffect;
        _raw[o] = c.R;
        _raw[o + 1] = c.G;
        _raw[o + 2] = c.B;
    }
}
