namespace RK98Studio.Core.Layout;

/// <summary>Farbe einer Tastenkappe der echten R98Pro.</summary>
public enum CapColor { Dark, Gray, Cream }

/// <summary>Farbe des Aufdrucks.</summary>
public enum PrintColor { Orange, White, Black }

public enum PrintStyle
{
    /// <summary>Zeichen oben links, optional weitere in den anderen Ecken.</summary>
    Character,
    /// <summary>Kleines Wort oben links.</summary>
    Word,
    /// <summary>Grosses Symbol, waagerecht mittig (Pfeile, Rechenzeichen).</summary>
    Symbol,
    /// <summary>Wort in der Mitte, darunter der Enter-Pfeil.</summary>
    Enter,
    /// <summary>Wort zwischen den beiden Tabulator-Pfeilen.</summary>
    Tab,
    /// <summary>Pfeil nach links, dahinter das Wort.</summary>
    Backspace,
    /// <summary>Hohler Pfeil nach oben, dahinter das Wort.</summary>
    Shift,
    /// <summary>Kurzer Strich wie auf der Leertaste.</summary>
    Bar,
}

/// <summary>Aussehen einer Taste. Masse in Tasteneinheiten (1 = Abstand zweier Buchstabentasten).</summary>
/// <param name="Main">Aufdruck oben links</param>
/// <param name="Bottom">Aufdruck unten links</param>
/// <param name="Right">Aufdruck unten rechts</param>
/// <param name="TopRight">Aufdruck oben rechts</param>
public sealed record KeyLook(int Index, double X, double Y, double W, double H, CapColor Cap, PrintColor Print,
    PrintStyle Style, string Main, string Bottom = "", string Right = "", string TopRight = "")
{
    /// <summary>ISO-Enter: Die untere Haelfte beginnt weiter rechts.</summary>
    public double Notch { get; init; }
}

/// <summary>
/// Aussehen der echten R98Pro DE, nur zum Zeichnen: Masse, Kappenfarben und Aufdruck. Bewusst getrennt von
/// <see cref="R98ProLayout"/>, denn dessen Koordinaten benutzen auch die Live-Effekte.
/// </summary>
public static class R98ProLook
{
    private const double NumX = 15.45; // Beginn des Ziffernblocks
    private const double TopY = 1.35;  // Beginn der Ziffernreihe

    public const double Width = NumX + 4;
    public const double Height = TopY + 5;

    /// <summary>Vier Punkte zwischen Hauptfeld und Ziffernblock.</summary>
    public static readonly IReadOnlyList<(double X, double Y)> Dots = [(15.225, 1.5), (15.225, 2.3), (15.225, 3.1), (15.225, 3.9)];

    /// <summary>Vertiefungen im Gehaeuse, in denen die Tastenbloecke sitzen.</summary>
    public static readonly IReadOnlyList<(double X, double Y, double W, double H)> Wells =
    [
        (0, 0, 1, 1), (1.25, 0, 4, 1), (5.5, 0, 4, 1), (9.75, 0, 4, 1), (14, 0, 1, 1), (NumX, 0, 4, 1),
        (0, TopY, 15, 4), (0, TopY + 4, 12.5, 1), (13, TopY + 4, 3, 1), (NumX, TopY, 4, 4), (NumX + 1, TopY + 4, 3, 1),
    ];

    public static readonly IReadOnlyList<KeyLook> Keys = Build();

    private static readonly Dictionary<int, KeyLook> ByIndex = Keys.ToDictionary(k => k.Index);

    public static KeyLook? Get(int index) => ByIndex.GetValueOrDefault(index);

    private static List<KeyLook> Build()
    {
        var l = new List<KeyLook>();

        void Char(int i, double x, int row, string main, string bottom = "", string right = "", string topRight = "") =>
            l.Add(new KeyLook(i, x, TopY + row, 1, 1, CapColor.Dark, PrintColor.Orange, PrintStyle.Character, main, bottom, right, topRight));
        void Word(int i, double x, double y, string text, double w = 1, double h = 1, CapColor cap = CapColor.Gray,
            PrintColor? print = null, PrintStyle style = PrintStyle.Word) =>
            l.Add(new KeyLook(i, x, y, w, h, cap, print ?? (cap == CapColor.Cream ? PrintColor.Black : PrintColor.White), style, text));
        void Sym(int i, double x, double y, string text, double h = 1, CapColor cap = CapColor.Gray) =>
            l.Add(new KeyLook(i, x, y, 1, h, cap, cap == CapColor.Cream ? PrintColor.Black : PrintColor.White, PrintStyle.Symbol, text));

        // F-Reihe
        Word(0, 0, 0, "Esc", cap: CapColor.Cream);
        for (var n = 0; n < 12; n++)
        {
            var middle = n is >= 4 and < 8; // F5–F8 sind grau
            Word(6 + 6 * n, 1.25 + n + n / 4 * 0.25, 0, $"F{n + 1}", cap: middle ? CapColor.Gray : CapColor.Dark,
                print: middle ? PrintColor.White : PrintColor.Orange);
        }
        Word(78, 14, 0, "Entf");
        Word(90, NumX, 0, "Druck");
        Word(96, NumX + 1, 0, "Bild ↑");
        Word(102, NumX + 2, 0, "Bild ↓");
        Word(108, NumX + 3, 0, "Ende");

        // Ziffernreihe
        Char(1, 0, 0, "^", topRight: "°");
        Char(7, 1, 0, "!", "1");
        Char(13, 2, 0, "\"", "2", "²");
        Char(19, 3, 0, "§", "3", "³");
        Char(25, 4, 0, "$", "4");
        Char(31, 5, 0, "%", "5");
        Char(37, 6, 0, "&", "6");
        Char(43, 7, 0, "/", "7", "{");
        Char(49, 8, 0, "(", "8", "[");
        Char(55, 9, 0, ")", "9", "]");
        Char(61, 10, 0, "=", "0", "}");
        Char(67, 11, 0, "?", "ß", "\\");
        Char(73, 12, 0, "´", topRight: "`");
        Word(79, 13, TopY, "Backspace", 2, style: PrintStyle.Backspace);
        Word(91, NumX, TopY, "Num");
        Sym(97, NumX + 1, TopY, "÷");
        Sym(103, NumX + 2, TopY, "×");
        Sym(109, NumX + 3, TopY, "−");

        // Q-Reihe
        Word(2, 0, TopY + 1, "Tab", 1.5, style: PrintStyle.Tab);
        int[] q = [8, 14, 20, 26, 32, 38, 44, 50, 56, 62, 68];
        for (var n = 0; n < q.Length; n++) Char(q[n], 1.5 + n, 1, "QWERTZUIOPÜ"[n].ToString(), right: n == 0 ? "@" : n == 2 ? "€" : "");
        Char(74, 12.5, 1, "+", "~", topRight: "*");
        l.Add(new KeyLook(81, 13.5, TopY + 1, 1.5, 2, CapColor.Cream, PrintColor.Black, PrintStyle.Enter, "Enter") { Notch = 0.25 });
        Sym(110, NumX + 3, TopY + 1, "+", 2);

        // A-Reihe
        Word(3, 0, TopY + 2, "Caps Lock", 1.75);
        int[] a = [9, 15, 21, 27, 33, 39, 45, 51, 57, 63, 69];
        for (var n = 0; n < a.Length; n++) Char(a[n], 1.75 + n, 2, "ASDFGHJKLÖÄ"[n].ToString());
        Char(75, 12.75, 2, "#", "'");

        // Y-Reihe
        Word(4, 0, TopY + 3, "Shift", 1.25);
        Char(10, 1.25, 3, "<", ">", "|");
        int[] y = [16, 22, 28, 34, 40, 46, 52];
        for (var n = 0; n < y.Length; n++) Char(y[n], 2.25 + n, 3, "YXCVBNM"[n].ToString(), right: n == 6 ? "µ" : "");
        Char(58, 9.25, 3, ",", ";");
        Char(64, 10.25, 3, ".", ":");
        Char(70, 11.25, 3, "-", "_");
        Word(82, 12.25, TopY + 3, "Shift", 1.75, print: PrintColor.Orange, style: PrintStyle.Shift);
        Sym(88, 14, TopY + 3, "↑", cap: CapColor.Cream);
        Word(112, NumX + 3, TopY + 3, "Enter", h: 2, cap: CapColor.Cream, style: PrintStyle.Enter);

        // Leertastenreihe
        Word(5, 0, TopY + 4, "Strg", 1.25);
        Word(11, 1.25, TopY + 4, "Win", 1.25);
        Word(17, 2.5, TopY + 4, "Alt", 1.25);
        l.Add(new KeyLook(35, 3.75, TopY + 4, 6.25, 1, CapColor.Cream, PrintColor.Black, PrintStyle.Bar, ""));
        Word(53, 10, TopY + 4, "Alt Gr", 1.25, print: PrintColor.Orange);
        Word(59, 11.25, TopY + 4, "Fn", 1.25, print: PrintColor.Orange);
        Sym(83, 13, TopY + 4, "←", cap: CapColor.Cream);
        Sym(89, 14, TopY + 4, "↓", cap: CapColor.Cream);
        Sym(95, 15, TopY + 4, "→", cap: CapColor.Cream);

        // Ziffernblock
        int[] num = [92, 98, 104, 93, 99, 105, 94, 100, 106];
        for (var n = 0; n < num.Length; n++) Char(num[n], NumX + n % 3, 1 + n / 3, "789456123"[n].ToString());
        Char(101, NumX + 1, 4, "0");
        Char(107, NumX + 2, 4, ".");
        return l;
    }
}
