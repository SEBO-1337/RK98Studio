namespace RK98Studio.Core.Model;

/// <summary>Eine Taste aus der HID-Tastatur-Page (0x07) mit deutscher Beschriftung.</summary>
public sealed record HidKey(byte Usage, string Label, string Group, ushort ScanCode, bool Extended);

/// <summary>
/// Katalog der HID-Tastencodes. Beschriftung fuer deutsches Windows-Layout (QWERTZ):
/// HID 0x1C ist physisch die Taste rechts neben T und erzeugt unter deutschem Layout ein „Z“.
/// Scancodes (Set 1) dienen dazu, Tastendruecke aus dem Windows-Hook einer LED zuzuordnen.
/// </summary>
public static class HidKeys
{
    public const string Letters = "Buchstaben";
    public const string Digits = "Ziffern";
    public const string Function = "F-Tasten";
    public const string Navigation = "Navigation";
    public const string Numpad = "Ziffernblock";
    public const string Modifiers = "Modifier";
    public const string Symbols = "Zeichen";
    public const string Control = "Steuerung";

    public static readonly IReadOnlyList<HidKey> All = Build();
    private static readonly Dictionary<byte, HidKey> ByUsage = All.ToDictionary(k => k.Usage);
    private static readonly Dictionary<(ushort, bool), HidKey> ByScan = BuildScanIndex();

    public static HidKey? Get(byte usage) => ByUsage.GetValueOrDefault(usage);

    public static string LabelOf(byte usage) => Get(usage)?.Label ?? $"HID 0x{usage:X2}";

    /// <summary>Findet den HID-Code zu einem Scancode aus dem Low-Level-Hook.</summary>
    public static HidKey? FromScanCode(ushort scanCode, bool extended) =>
        ByScan.GetValueOrDefault((scanCode, extended)) ?? (extended ? null : ByScan.GetValueOrDefault((scanCode, true)));

    private static Dictionary<(ushort, bool), HidKey> BuildScanIndex()
    {
        var d = new Dictionary<(ushort, bool), HidKey>();
        foreach (var k in All)
            d.TryAdd((k.ScanCode, k.Extended), k);
        return d;
    }

    private static List<HidKey> Build()
    {
        var l = new List<HidKey>();
        void A(byte u, string label, string group, ushort sc, bool ext = false) => l.Add(new HidKey(u, label, group, sc, ext));

        // Buchstaben (HID 0x04..0x1D), Beschriftung QWERTZ
        string letters = "ABCDEFGHIJKLMNOPQRSTUVWXZY"; // 0x1C -> Z, 0x1D -> Y (deutsches Layout)
        ushort[] letterScan = [0x1E, 0x30, 0x2E, 0x20, 0x12, 0x21, 0x22, 0x23, 0x17, 0x24, 0x25, 0x26, 0x32, 0x31, 0x18, 0x19,
            0x10, 0x13, 0x1F, 0x14, 0x16, 0x2F, 0x11, 0x2D, 0x15, 0x2C];
        for (var i = 0; i < 26; i++) A((byte)(0x04 + i), letters[i].ToString(), Letters, letterScan[i]);

        for (var i = 0; i < 9; i++) A((byte)(0x1E + i), (i + 1).ToString(), Digits, (ushort)(0x02 + i));
        A(0x27, "0", Digits, 0x0B);

        A(0x28, "Enter", Control, 0x1C);
        A(0x29, "Esc", Control, 0x01);
        A(0x2A, "Rücktaste", Control, 0x0E);
        A(0x2B, "Tab", Control, 0x0F);
        A(0x2C, "Leertaste", Control, 0x39);
        A(0x2D, "ß", Symbols, 0x0C);
        A(0x2E, "´", Symbols, 0x0D);
        A(0x2F, "Ü", Symbols, 0x1A);
        A(0x30, "+", Symbols, 0x1B);
        A(0x31, "#", Symbols, 0x2B);
        A(0x32, "# (ISO)", Symbols, 0x2B);
        A(0x33, "Ö", Symbols, 0x27);
        A(0x34, "Ä", Symbols, 0x28);
        A(0x35, "^", Symbols, 0x29);
        A(0x36, ",", Symbols, 0x33);
        A(0x37, ".", Symbols, 0x34);
        A(0x38, "-", Symbols, 0x35);
        A(0x39, "Feststell", Control, 0x3A);

        for (var i = 0; i < 10; i++) A((byte)(0x3A + i), $"F{i + 1}", Function, (ushort)(0x3B + i));
        A(0x44, "F11", Function, 0x57);
        A(0x45, "F12", Function, 0x58);

        A(0x46, "Druck", Navigation, 0x37, true);
        A(0x47, "Rollen", Navigation, 0x46);
        A(0x48, "Pause", Navigation, 0x45);
        A(0x49, "Einfg", Navigation, 0x52, true);
        A(0x4A, "Pos1", Navigation, 0x47, true);
        A(0x4B, "Bild ↑", Navigation, 0x49, true);
        A(0x4C, "Entf", Navigation, 0x53, true);
        A(0x4D, "Ende", Navigation, 0x4F, true);
        A(0x4E, "Bild ↓", Navigation, 0x51, true);
        A(0x4F, "→", Navigation, 0x4D, true);
        A(0x50, "←", Navigation, 0x4B, true);
        A(0x51, "↓", Navigation, 0x50, true);
        A(0x52, "↑", Navigation, 0x48, true);

        A(0x53, "Num", Numpad, 0x45, true);
        A(0x54, "Num /", Numpad, 0x35, true);
        A(0x55, "Num *", Numpad, 0x37);
        A(0x56, "Num -", Numpad, 0x4A);
        A(0x57, "Num +", Numpad, 0x4E);
        A(0x58, "Num Enter", Numpad, 0x1C, true);
        A(0x59, "Num 1", Numpad, 0x4F);
        A(0x5A, "Num 2", Numpad, 0x50);
        A(0x5B, "Num 3", Numpad, 0x51);
        A(0x5C, "Num 4", Numpad, 0x4B);
        A(0x5D, "Num 5", Numpad, 0x4C);
        A(0x5E, "Num 6", Numpad, 0x4D);
        A(0x5F, "Num 7", Numpad, 0x47);
        A(0x60, "Num 8", Numpad, 0x48);
        A(0x61, "Num 9", Numpad, 0x49);
        A(0x62, "Num 0", Numpad, 0x52);
        A(0x63, "Num ,", Numpad, 0x53);
        A(0x64, "<", Symbols, 0x56);
        A(0x65, "Menü", Control, 0x5D, true);

        A(0x68, "F13", Function, 0x64);
        A(0x69, "F14", Function, 0x65);
        A(0x6A, "F15", Function, 0x66);
        A(0x6B, "F16", Function, 0x67);
        A(0x6C, "F17", Function, 0x68);
        A(0x6D, "F18", Function, 0x69);
        A(0x6E, "F19", Function, 0x6A);
        A(0x6F, "F20", Function, 0x6B);
        A(0x70, "F21", Function, 0x6C);
        A(0x71, "F22", Function, 0x6D);
        A(0x72, "F23", Function, 0x6E);
        A(0x73, "F24", Function, 0x76);

        A(0xE0, "Strg links", Modifiers, 0x1D);
        A(0xE1, "Shift links", Modifiers, 0x2A);
        A(0xE2, "Alt", Modifiers, 0x38);
        A(0xE3, "Win links", Modifiers, 0x5B, true);
        A(0xE4, "Strg rechts", Modifiers, 0x1D, true);
        A(0xE5, "Shift rechts", Modifiers, 0x36);
        A(0xE6, "AltGr", Modifiers, 0x38, true);
        A(0xE7, "Win rechts", Modifiers, 0x5C, true);
        return l;
    }
}
