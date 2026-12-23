using System.Text;

namespace RK98Studio.Core.Model;

/// <summary>Art einer Tastenfunktion (erstes Byte eines 4-Byte-Eintrags der Tastenbelegung).</summary>
public enum KeyActionType : byte
{
    Keyboard = 0x00,
    Consumer = 0x02,
    Macro = 0x03,
    Special = 0x07,
    Device = 0x08,
    Fn = 0x0D,
}

/// <summary>Wiederholungsart eines Makros auf einer Taste.</summary>
public enum MacroRepeatMode : byte
{
    /// <summary>Feste Anzahl Durchlaeufe.</summary>
    Count = 0x01,
    /// <summary>Wiederholen bis die Taste erneut gedrueckt wird.</summary>
    UntilPressedAgain = 0x02,
    /// <summary>Wiederholen solange die Taste gehalten wird.</summary>
    WhileHeld = 0x04,
}

[Flags]
public enum KeyModifiers : byte
{
    None = 0,
    LeftCtrl = 0x01,
    LeftShift = 0x02,
    LeftAlt = 0x04,
    LeftWin = 0x08,
    RightCtrl = 0x10,
    RightShift = 0x20,
    AltGr = 0x40,
    RightWin = 0x80,
}

/// <summary>
/// Eine Tastenfunktion, wie sie die R98Pro speichert: 4 Byte [Typ, A, B, C].
/// Tastatur: A = Modifier, C = HID-Code. Medien: B,C = Consumer-Usage. Makro: A = Modus, B = Anzahl, C = Nummer.
/// </summary>
public readonly record struct KeyAction(byte Type, byte A, byte B, byte C)
{
    public static readonly KeyAction None = new(0, 0, 0, 0);

    /// <summary>
    /// Oeffnet das Knopf-Menue der App: Strg+Alt+F11. Bewusst nicht F13–F24 – die stehen im NKRO-Report
    /// der R98Pro nicht (nur Usages 00..67), koennten also je nach Modus verloren gehen.
    /// </summary>
    public static readonly KeyAction OpenKnobMenu = Key(0x44, KeyModifiers.LeftCtrl | KeyModifiers.LeftAlt);

    public uint Value => (uint)(Type << 24 | A << 16 | B << 8 | C);

    public bool IsNone => Type == 0 && A == 0 && B == 0 && C == 0;
    public KeyActionType Kind => (KeyActionType)Type;

    public static KeyAction FromValue(uint v) => new((byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v);

    public static KeyAction Key(byte usage, KeyModifiers mods = KeyModifiers.None) => new(0x00, (byte)mods, 0, usage);
    public static KeyAction Modifier(KeyModifiers mods) => new(0x00, (byte)mods, 0, 0);
    public static KeyAction Consumer(ushort usage) => new(0x02, 0, (byte)(usage >> 8), (byte)usage);

    public static KeyAction Macro(int index, MacroRepeatMode mode, int count = 1) =>
        new(0x03, (byte)mode, (byte)Math.Clamp(mode == MacroRepeatMode.Count ? count : 1, 1, 255), (byte)index);

    public KeyModifiers Modifiers => (KeyModifiers)A;
    public byte Usage => C;
    public ushort ConsumerUsage => (ushort)(B << 8 | C);
    public int MacroIndex => C;
    public MacroRepeatMode MacroMode => (MacroRepeatMode)A;
    public int MacroCount => B;

    public void WriteTo(Span<byte> dst)
    {
        dst[0] = Type;
        dst[1] = A;
        dst[2] = B;
        dst[3] = C;
    }

    public static KeyAction ReadFrom(ReadOnlySpan<byte> src) => new(src[0], src[1], src[2], src[3]);

    /// <summary>Kurzbeschriftung fuer die Tastaturansicht.</summary>
    public string ShortLabel(Func<int, string?>? macroName = null) => Kind switch
    {
        _ when IsNone => "–",
        _ when this == OpenKnobMenu => "☰ Menü",
        KeyActionType.Keyboard when C == 0 => ModifierText(Modifiers, true),
        KeyActionType.Keyboard when A == 0 => HidKeys.LabelOf(C),
        KeyActionType.Keyboard => ModifierText(Modifiers, true) + "+" + HidKeys.LabelOf(C),
        KeyActionType.Consumer => ConsumerKeys.LabelOf(ConsumerUsage),
        KeyActionType.Macro => "⏵ " + (macroName?.Invoke(MacroIndex) ?? $"Makro {MacroIndex + 1}"),
        KeyActionType.Fn => "Fn",
        _ => "★",
    };

    /// <summary>Ausfuehrliche Beschreibung fuer das Detailfeld.</summary>
    public string Describe(Func<int, string?>? macroName = null) => Kind switch
    {
        _ when IsNone => "Keine Funktion",
        _ when this == OpenKnobMenu => "Knopf-Menü von RK98 Studio (Strg+Alt+F11)",
        KeyActionType.Keyboard when C == 0 => "Modifier: " + ModifierText(Modifiers, false),
        KeyActionType.Keyboard when A == 0 => "Taste: " + HidKeys.LabelOf(C),
        KeyActionType.Keyboard => "Tastenkombination: " + ModifierText(Modifiers, false) + " + " + HidKeys.LabelOf(C),
        KeyActionType.Consumer => "Medien: " + ConsumerKeys.LabelOf(ConsumerUsage),
        KeyActionType.Macro => "Makro „" + (macroName?.Invoke(MacroIndex) ?? $"Nr. {MacroIndex + 1}") + "“, " + MacroModeText(),
        KeyActionType.Fn => "Fn-Taste (schaltet auf die Fn-Ebene)",
        KeyActionType.Special => SpecialText(),
        KeyActionType.Device => DeviceText(),
        _ => $"Unbekannte Funktion {Value:X8}",
    };

    private string MacroModeText() => MacroMode switch
    {
        MacroRepeatMode.Count => MacroCount == 1 ? "einmal" : $"{MacroCount}× abspielen",
        MacroRepeatMode.WhileHeld => "wiederholen solange gedrückt",
        MacroRepeatMode.UntilPressedAgain => "wiederholen bis zum nächsten Druck",
        _ => $"Modus {A:X2}",
    };

    // Bekannte Werksfunktionen der Fn-Ebene. Unbekannte bleiben mit ihrem Rohwert sichtbar.
    private string SpecialText() => Value switch
    {
        0x07000001 => "Werksfunktion: Windows-Taste sperren",
        _ => $"Werksfunktion (07 {A:X2} {B:X2} {C:X2})",
    };

    private string DeviceText() => Value switch
    {
        0x08030100 => "Licht: Helligkeit +",
        0x08030200 => "Licht: Helligkeit −",
        0x08040100 => "Licht: Tempo +",
        0x08040200 => "Licht: Tempo −",
        0x08091300 or 0x08091000 or 0x08091100 => $"Gerätefunktion (Funkkanal?) 08 {A:X2} {B:X2} {C:X2}",
        _ => $"Gerätefunktion (08 {A:X2} {B:X2} {C:X2})",
    };

    public static string ModifierText(KeyModifiers m, bool compact)
    {
        var sb = new StringBuilder();
        void Add(KeyModifiers f, string longName, string shortName)
        {
            if (!m.HasFlag(f)) return;
            if (sb.Length > 0) sb.Append('+');
            sb.Append(compact ? shortName : longName);
        }
        Add(KeyModifiers.LeftCtrl, "Strg", "Strg");
        Add(KeyModifiers.RightCtrl, "Strg rechts", "Strg");
        Add(KeyModifiers.LeftShift, "Shift", "⇧");
        Add(KeyModifiers.RightShift, "Shift rechts", "⇧");
        Add(KeyModifiers.LeftAlt, "Alt", "Alt");
        Add(KeyModifiers.AltGr, "AltGr", "AltGr");
        Add(KeyModifiers.LeftWin, "Win", "Win");
        Add(KeyModifiers.RightWin, "Win rechts", "Win");
        return sb.Length == 0 ? "–" : sb.ToString();
    }

    public override string ToString() => $"{Type:X2} {A:X2} {B:X2} {C:X2}";
}
