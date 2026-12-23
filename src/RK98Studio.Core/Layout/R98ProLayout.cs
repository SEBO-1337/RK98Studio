using RK98Studio.Core.Model;

namespace RK98Studio.Core.Layout;

/// <summary>Eine Taste der Tastatur. Index = LED-Index = Platz in der Tastenbelegung.</summary>
/// <param name="X">Position/Groesse in Layout-Einheiten (aus Dev/0215/KB.ini, ca. 0..880 × 0..300)</param>
public sealed record KeyDef(int Index, string Label, double X, double Y, double W, double H, string? Shape = null)
{
    public int Column => Index / 6;
    public int Row => Index % 6;
    public double CenterX => X + W / 2;
    public double CenterY => Y + H / 2;
    public bool IsDrawn => W > 0;
}

/// <summary>Physisches Layout der RK R98Pro DE (ISO), Werksbelegung der Ebenen Default und FN1.</summary>
public static class R98ProLayout
{
    public const int SlotCount = 126;

    public const int KnobPress = 111;
    public const int KnobLeft = 123;
    public const int KnobRight = 125;

    /// <summary>Taste zum Umschalten auf die Fn-Ebene – darf nicht versehentlich verloren gehen.</summary>
    public const int FnKey = 59;

    public static readonly IReadOnlyList<KeyDef> Keys = BuildKeys();

    /// <summary>Drehknopf-Aktionen (keine eigene Taste im Bild).</summary>
    public static readonly IReadOnlyList<KeyDef> Knob =
    [
        new(KnobPress, "Knopf drücken", 0, 0, 0, 0),
        new(KnobLeft, "Knopf links drehen", 0, 0, 0, 0),
        new(KnobRight, "Knopf rechts drehen", 0, 0, 0, 0),
    ];

    private static readonly Dictionary<int, KeyDef> ByIndex = Keys.Concat(Knob).ToDictionary(k => k.Index);

    public static KeyDef? Get(int index) => ByIndex.GetValueOrDefault(index);

    public static string LabelOf(int index) => Get(index)?.Label ?? $"Platz {index}";

    public static double Width => Keys.Max(k => k.X + k.W) + 20;
    public static double Height => Keys.Max(k => k.Y + k.H) + 20;

    /// <summary>Werksbelegung der Ebene Default (aus dem Mitschnitt der RK-Software).</summary>
    public static KeyAction[] DefaultLayer() => Expand(DefaultL0);

    /// <summary>Werksbelegung der Ebene FN1 (aus Dev/0215/KB.ini [FN1] und Mitschnitt).</summary>
    public static KeyAction[] DefaultFnLayer() => Expand(DefaultL1);

    public static KeyAction[] DefaultFor(int layer) => layer switch
    {
        0 => DefaultLayer(),
        1 => DefaultFnLayer(),
        _ => new KeyAction[SlotCount],
    };

    // Lazy: die Werksbelegungs-Tabellen unten werden erst nach diesem Feld initialisiert.
    private static readonly Lazy<Dictionary<(ushort, bool), int>> ScanToIndex = new(BuildScanIndex);

    /// <summary>Ordnet einen Tastendruck aus dem Windows-Hook (Scancode) der LED zu.</summary>
    public static int? IndexFromScanCode(ushort scanCode, bool extended)
    {
        if (ScanToIndex.Value.TryGetValue((scanCode, extended), out var i)) return i;
        return null;
    }

    private static Dictionary<(ushort, bool), int> BuildScanIndex()
    {
        var d = new Dictionary<(ushort, bool), int>();
        var defaults = DefaultLayer();
        foreach (var k in Keys)
        {
            var a = defaults[k.Index];
            if (a.Kind != KeyActionType.Keyboard) continue;
            byte usage = a.C != 0 ? a.C : ModifierUsage(a.Modifiers);
            var hk = HidKeys.Get(usage);
            if (hk != null) d.TryAdd((hk.ScanCode, hk.Extended), k.Index);
        }
        return d;
    }

    private static byte ModifierUsage(KeyModifiers m) => m switch
    {
        KeyModifiers.LeftCtrl => 0xE0,
        KeyModifiers.LeftShift => 0xE1,
        KeyModifiers.LeftAlt => 0xE2,
        KeyModifiers.LeftWin => 0xE3,
        KeyModifiers.RightCtrl => 0xE4,
        KeyModifiers.RightShift => 0xE5,
        KeyModifiers.AltGr => 0xE6,
        KeyModifiers.RightWin => 0xE7,
        _ => 0,
    };

    private static KeyAction[] Expand(IReadOnlyDictionary<int, uint> table)
    {
        var a = new KeyAction[SlotCount];
        foreach (var (i, v) in table) a[i] = KeyAction.FromValue(v);
        return a;
    }

    private static List<KeyDef> BuildKeys()
    {
        var l = new List<KeyDef>();
        // left, top, right, bottom wie in KB.ini
        void K(int i, string label, double x1, double y1, double x2, double y2, string? shape = null) =>
            l.Add(new KeyDef(i, label, x1, y1, x2 - x1, y2 - y1, shape));

        K(0, "Esc", 29, 28, 57, 58);
        K(6, "F1", 83, 28, 111, 58);
        K(12, "F2", 127, 27, 155, 57);
        K(18, "F3", 170, 27, 198, 57);
        K(24, "F4", 213, 27, 241, 57);
        K(30, "F5", 265, 27, 293, 57);
        K(36, "F6", 308, 27, 336, 57);
        K(42, "F7", 352, 27, 380, 57);
        K(48, "F8", 395, 27, 423, 57);
        K(54, "F9", 449, 27, 477, 57);
        K(60, "F10", 492, 27, 520, 57);
        K(66, "F11", 535, 28, 563, 58);
        K(72, "F12", 578, 28, 606, 58);
        K(78, "Entf", 631, 27, 659, 57);
        K(90, "Druck", 693, 27, 721, 57);
        K(96, "Bild↑", 735, 27, 763, 57);
        K(102, "Bild↓", 778, 27, 806, 57);
        K(108, "Ende", 821, 27, 849, 57);

        K(1, "^", 29, 83, 57, 113);
        K(7, "1", 72, 84, 100, 114);
        K(13, "2", 115, 84, 143, 114);
        K(19, "3", 158, 84, 186, 114);
        K(25, "4", 202, 84, 230, 114);
        K(31, "5", 245, 84, 273, 114);
        K(37, "6", 288, 84, 316, 114);
        K(43, "7", 331, 84, 359, 114);
        K(49, "8", 374, 84, 402, 114);
        K(55, "9", 417, 84, 445, 114);
        K(61, "0", 460, 84, 488, 114);
        K(67, "ß", 503, 84, 531, 114);
        K(73, "´", 546, 84, 574, 114);
        K(79, "⟵", 589, 84, 659, 114);
        K(91, "Num", 693, 84, 721, 114);
        K(97, "/", 736, 84, 764, 114);
        K(103, "*", 779, 84, 807, 114);
        K(109, "−", 823, 84, 851, 114);

        K(2, "Tab", 29, 128, 79, 158);
        K(8, "Q", 93, 128, 121, 158);
        K(14, "W", 136, 128, 164, 158);
        K(20, "E", 179, 127, 207, 157);
        K(26, "R", 222, 127, 250, 157);
        K(32, "T", 266, 127, 294, 157);
        K(38, "Z", 309, 127, 337, 157);
        K(44, "U", 352, 127, 380, 157);
        K(50, "I", 395, 127, 423, 157);
        K(56, "O", 438, 127, 466, 157);
        K(62, "P", 481, 127, 509, 157);
        K(68, "Ü", 525, 127, 553, 157);
        K(74, "+", 568, 127, 596, 157);
        K(81, "Enter", 609, 125, 659, 201, "IsoEnter");
        K(92, "7", 693, 127, 721, 157);
        K(98, "8", 736, 127, 764, 157);
        K(104, "9", 779, 127, 807, 157);
        K(110, "+", 822, 127, 850, 200);

        K(3, "Feststell", 29, 169, 89, 199);
        K(9, "A", 105, 170, 133, 200);
        K(15, "S", 147, 170, 175, 200);
        K(21, "D", 191, 170, 219, 200);
        K(27, "F", 234, 170, 262, 200);
        K(33, "G", 277, 170, 305, 200);
        K(39, "H", 320, 170, 348, 200);
        K(45, "J", 363, 170, 391, 200);
        K(51, "K", 406, 170, 434, 200);
        K(57, "L", 449, 170, 477, 200);
        K(63, "Ö", 492, 170, 520, 200);
        K(69, "Ä", 535, 170, 563, 200);
        K(75, "#", 578, 170, 606, 200);
        K(93, "4", 693, 170, 721, 200);
        K(99, "5", 736, 170, 764, 200);
        K(105, "6", 778, 170, 806, 200);

        K(4, "Shift", 30, 213, 68, 243);
        K(10, "<", 82, 213, 110, 243);
        K(16, "Y", 126, 213, 154, 243);
        K(22, "X", 169, 213, 197, 243);
        K(28, "C", 212, 213, 240, 243);
        K(34, "V", 255, 213, 283, 243);
        K(40, "B", 298, 213, 326, 243);
        K(46, "N", 342, 213, 370, 243);
        K(52, "M", 385, 213, 413, 243);
        K(58, ",", 428, 213, 456, 243);
        K(64, ".", 471, 213, 499, 243);
        K(70, "-", 514, 213, 542, 243);
        K(82, "Shift", 557, 214, 617, 244);
        K(88, "↑", 632, 214, 660, 244);
        K(94, "1", 692, 213, 720, 243);
        K(100, "2", 736, 213, 764, 243);
        K(106, "3", 779, 213, 807, 243);
        K(112, "Enter", 822, 213, 850, 288);

        K(5, "Strg", 29, 255, 67, 285);
        K(11, "Win", 84, 256, 122, 286);
        K(17, "Alt", 137, 256, 175, 286);
        K(35, "Leertaste", 191, 256, 445, 286);
        K(53, "AltGr", 461, 255, 499, 285);
        K(59, "Fn", 514, 255, 552, 285);
        K(83, "←", 589, 256, 617, 286);
        K(89, "↓", 632, 256, 660, 286);
        K(95, "→", 675, 257, 703, 287);
        K(101, "0", 737, 256, 765, 286);
        K(107, ",", 780, 256, 808, 286);
        return l;
    }

    private static readonly Dictionary<int, uint> DefaultL0 = new()
    {
        [0] = 0x00000029, [1] = 0x00000035, [2] = 0x0000002B, [3] = 0x00000039, [4] = 0x00020000, [5] = 0x00010000,
        [6] = 0x0000003A, [7] = 0x0000001E, [8] = 0x00000014, [9] = 0x00000004, [10] = 0x00000064, [11] = 0x00080000,
        [12] = 0x0000003B, [13] = 0x0000001F, [14] = 0x0000001A, [15] = 0x00000016, [16] = 0x0000001D, [17] = 0x00040000,
        [18] = 0x0000003C, [19] = 0x00000020, [20] = 0x00000008, [21] = 0x00000007, [22] = 0x0000001B,
        [24] = 0x0000003D, [25] = 0x00000021, [26] = 0x00000015, [27] = 0x00000009, [28] = 0x00000006,
        [30] = 0x0000003E, [31] = 0x00000022, [32] = 0x00000017, [33] = 0x0000000A, [34] = 0x00000019, [35] = 0x0000002C,
        [36] = 0x0000003F, [37] = 0x00000023, [38] = 0x0000001C, [39] = 0x0000000B, [40] = 0x00000005,
        [42] = 0x00000040, [43] = 0x00000024, [44] = 0x00000018, [45] = 0x0000000D, [46] = 0x00000011,
        [48] = 0x00000041, [49] = 0x00000025, [50] = 0x0000000C, [51] = 0x0000000E, [52] = 0x00000010, [53] = 0x00400000,
        [54] = 0x00000042, [55] = 0x00000026, [56] = 0x00000012, [57] = 0x0000000F, [58] = 0x00000036, [59] = 0x0D000000,
        [60] = 0x00000043, [61] = 0x00000027, [62] = 0x00000013, [63] = 0x00000033, [64] = 0x00000037,
        [66] = 0x00000044, [67] = 0x0000002D, [68] = 0x0000002F, [69] = 0x00000034, [70] = 0x00000038,
        [72] = 0x00000045, [73] = 0x0000002E, [74] = 0x00000030, [75] = 0x00000031,
        [78] = 0x0000004C, [79] = 0x0000002A, [81] = 0x00000028, [82] = 0x00200000, [83] = 0x00000050,
        [88] = 0x00000052, [89] = 0x00000051, [90] = 0x00000046, [91] = 0x00000053, [92] = 0x0000005F, [93] = 0x0000005C,
        [94] = 0x00000059, [95] = 0x0000004F, [96] = 0x0000004B, [97] = 0x00000054, [98] = 0x00000060, [99] = 0x0000005D,
        [100] = 0x0000005A, [101] = 0x00000062, [102] = 0x0000004E, [103] = 0x00000055, [104] = 0x00000061,
        [105] = 0x0000005E, [106] = 0x0000005B, [107] = 0x00000063, [108] = 0x0000004D, [109] = 0x00000056,
        [110] = 0x00000057, [111] = 0x020000E2, [112] = 0x00000058, [123] = 0x020000EA, [125] = 0x020000E9,
    };

    private static readonly Dictionary<int, uint> DefaultL1 = new()
    {
        [6] = 0x02000194, [7] = 0x08091300, [9] = 0x07000020, [11] = 0x07000001, [12] = 0x02000223, [13] = 0x08091000,
        [15] = 0x07000021, [18] = 0x0200018A, [19] = 0x08091100, [24] = 0x02000192, [30] = 0x02000183, [33] = 0x0700000A,
        [35] = 0x08FF0000, [36] = 0x020000B7, [42] = 0x020000B6, [48] = 0x020000CD, [54] = 0x020000B5, [56] = 0x07000012,
        [57] = 0x0700000F, [58] = 0x08020000, [60] = 0x020000E2, [66] = 0x020000EA, [72] = 0x020000E9, [75] = 0x08000000,
        [78] = 0x00000047, [79] = 0x08070000, [83] = 0x08040200, [88] = 0x08030100, [89] = 0x08030200, [90] = 0x0000004A,
        [95] = 0x08040100, [96] = 0x00000048, [102] = 0x00000049, [111] = 0x0000004D,
    };
}
