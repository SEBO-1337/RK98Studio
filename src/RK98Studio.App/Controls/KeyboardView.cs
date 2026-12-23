using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using RK98Studio.Core.Layout;
using RK98Studio.Core.Model;

namespace RK98Studio.App.Controls;

/// <summary>
/// Zeichnet die R98Pro als Vektorgrafik nach dem Vorbild der echten Tastatur. Tasten koennen eingefaerbt, beschriftet, markiert und angeklickt werden.
/// Ziehen mit gedrueckter Maus meldet jede ueberstrichene Taste (zum Malen von Farben).
/// </summary>
public sealed class KeyboardView : FrameworkElement
{
    private const double WordSize = 0.215;   // Schriftgroesse der Woerter in Tasteneinheiten
    private const double CaseMargin = 0.42; // Gehaeuserand in Tasteneinheiten

    private static readonly Typeface PrintFace = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);

    private static readonly Brush CaseBrush = Vertical(0x5C5D60, 0x3E3F42);
    private static readonly Pen CasePen = Freeze(new Pen(Solid(0x74767A), 1));
    private static readonly Brush WellBrush = Solid(0x161618);
    private static readonly Brush DotBrush = Solid(0xD8D8D8);
    private static readonly Pen HoverPen = Freeze(new Pen(Solid(0xF2F2F2), 1.5));
    private static readonly Pen MarkPen = Freeze(new Pen(Solid(0x101215), 1));

    /// <summary>Seitenflaeche und Oberseite je Kappenfarbe.</summary>
    private static readonly Dictionary<CapColor, (Brush Side, Brush Top)> Caps = new()
    {
        [CapColor.Dark] = (Vertical(0x353538, 0x232325), Vertical(0x48484B, 0x3C3C3F)),
        [CapColor.Gray] = (Vertical(0x5E5F62, 0x48494C), Vertical(0x7A7B7E, 0x6A6B6E)),
        [CapColor.Cream] = (Vertical(0xC3B5A0, 0xA39580), Vertical(0xE6DACA, 0xD9CBB7)),
    };

    private static readonly Dictionary<PrintColor, Brush> Prints = new()
    {
        [PrintColor.Orange] = Solid(0xF5CE95),
        [PrintColor.White] = Solid(0xF4F4F4),
        [PrintColor.Black] = Solid(0x1A1A1A),
    };

    /// <summary>Fertige Umrisse einer Taste fuer die aktuelle Groesse.</summary>
    private sealed record Shapes(KeyLook Look, Geometry Cell, Geometry Glow, Geometry Side, Geometry Top, Rect TopRect);

    private readonly Dictionary<(string, double, Brush, double), FormattedText> _textCache = [];
    private List<Shapes> _shapes = [];
    private (double, double, double) _shapesFor;
    private Drawing? _printLayer;
    private Rgb[]? _colors;
    private int _hover = -1;
    private int _lastDrag = -1;
    private bool _dragging;

    public KeyboardView()
    {
        Focusable = false;
        SnapsToDevicePixels = true;
        Cursor = Cursors.Hand;
    }

    /// <summary>Farbe je LED-Index (126). null = alle Tasten neutral.</summary>
    public Rgb[]? Colors
    {
        get => _colors;
        set
        {
            _colors = value;
            InvalidateVisual();
        }
    }

    /// <summary>Beschriftung je Taste; null = Aufdruck der echten Tastatur, leer = unbeschriftet.</summary>
    public Func<int, string?>? LabelProvider { get; set; }

    /// <summary>Tasten mit geaenderter Belegung (bekommen einen Punkt in Akzentfarbe).</summary>
    public ISet<int> Highlighted { get; } = new HashSet<int>();

    /// <summary>Ausgewaehlte Tasten (Rahmen in Akzentfarbe).</summary>
    public ISet<int> Selected { get; } = new HashSet<int>();

    /// <summary>Wenn true, meldet Ziehen mit gedrueckter Maus jede ueberstrichene Taste.</summary>
    public bool PaintMode { get; set; }

    public event Action<int, ModifierKeys>? KeyClicked;
    public event Action<int>? KeyPainted;

    public void Refresh()
    {
        _textCache.Clear();
        InvalidateVisual();
    }

    private (double Scale, double Ox, double Oy) Transform()
    {
        const double lw = R98ProLook.Width + 2 * CaseMargin, lh = R98ProLook.Height + 2 * CaseMargin;
        var s = Math.Min(ActualWidth / lw, ActualHeight / lh);
        if (s <= 0 || double.IsInfinity(s)) s = 1;
        return (s, (ActualWidth - lw * s) / 2 + CaseMargin * s, (ActualHeight - lh * s) / 2 + CaseMargin * s);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        const double ratio = (R98ProLook.Height + 2 * CaseMargin) / (R98ProLook.Width + 2 * CaseMargin);
        var w = double.IsInfinity(availableSize.Width) ? 900 : availableSize.Width;
        var h = w * ratio;
        if (!double.IsInfinity(availableSize.Height) && h > availableSize.Height)
        {
            h = availableSize.Height;
            w = h / ratio;
        }
        return new Size(w, h);
    }

    protected override void OnRender(DrawingContext dc)
    {
        // Akzentfarbe aus den App-Ressourcen (folgt der Windows-Akzentfarbe)
        var accentText = TryFindResource("AccentBrush") as Brush ?? Brushes.DeepSkyBlue;
        var selectPen = new Pen(accentText, 2.5);
        selectPen.Freeze();
        var (s, ox, oy) = Transform();
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));

        Rect R(double x, double y, double w, double h) => new(ox + x * s, oy + y * s, Math.Max(1, w * s), Math.Max(1, h * s));
        const double m = CaseMargin - 0.04;
        dc.DrawRoundedRectangle(CaseBrush, CasePen, R(-m, -m, R98ProLook.Width + 2 * m, R98ProLook.Height + 2 * m), 0.3 * s, 0.3 * s);
        foreach (var (x, y, w, h) in R98ProLook.Wells)
            dc.DrawRoundedRectangle(WellBrush, null, R(x - 0.05, y - 0.05, w + 0.1, h + 0.1), 0.1 * s, 0.1 * s);
        foreach (var (x, y) in R98ProLook.Dots)
            dc.DrawEllipse(DotBrush, null, new Point(ox + x * s, oy + y * s), 0.045 * s, 0.045 * s);

        var shapes = GetShapes(s, ox, oy);
        Rgb ColorOf(int i) => _colors != null && i < _colors.Length ? _colors[i] : Rgb.Black;

        // Licht zuerst, damit es wie bei der echten Tastatur zwischen den Kappen durchscheint
        foreach (var k in shapes)
        {
            var c = ColorOf(k.Look.Index);
            if (c.IsBlack) continue;
            dc.DrawGeometry(Tint(c, 90), null, k.Glow);
            dc.DrawGeometry(Tint(c, 255), null, k.Cell);
        }

        foreach (var k in shapes)
        {
            var i = k.Look.Index;
            var c = ColorOf(i);
            var (side, top) = Caps[k.Look.Cap];
            dc.DrawGeometry(side, null, k.Side);
            if (!c.IsBlack) dc.DrawGeometry(Tint(c, 120), null, k.Side);
            dc.DrawGeometry(top, null, k.Top);
            if (!c.IsBlack) dc.DrawGeometry(Tint(c, 80), null, k.Top);

            var print = Prints[k.Look.Print];
            if (LabelProvider != null)
            {
                if (LabelProvider(i) is { } label) DrawLabel(dc, k, label, print, s);
                else DrawPrint(dc, k, print, s);
            }

            if (Highlighted.Contains(i))
                dc.DrawEllipse(accentText, MarkPen, new Point(k.TopRect.Right - 0.09 * s, k.TopRect.Top + 0.09 * s), 0.085 * s, 0.085 * s);
            if (Selected.Contains(i)) dc.DrawGeometry(null, selectPen, k.Side);
            else if (i == _hover) dc.DrawGeometry(null, HoverPen, k.Side);
        }

        if (LabelProvider == null) dc.DrawDrawing(_printLayer ??= PrintLayer(shapes, s));
    }

    /// <summary>Der komplette Aufdruck als fertige Zeichnung: Er aendert sich waehrend der Live-Effekte nie.</summary>
    private Drawing PrintLayer(List<Shapes> shapes, double s)
    {
        var g = new DrawingGroup();
        using (var dc = g.Open())
            foreach (var k in shapes) DrawPrint(dc, k, Prints[k.Look.Print], s);
        return Freeze(g);
    }

    /// <summary>Eigene Beschriftung (geaenderte Belegung, Fn-Ebene): klein und mittig, bis zu zwei Zeilen.</summary>
    private void DrawLabel(DrawingContext dc, Shapes k, string label, Brush brush, double s)
    {
        if (label.Length == 0) return;
        var r = k.TopRect;
        var ft = Text(label, Math.Max(6.5, (label.Length > 6 ? 0.165 : label.Length > 3 ? 0.19 : 0.27) * s), brush, r.Width + 0.08 * s);
        dc.DrawText(ft, new Point(r.X - 0.04 * s, r.Y + (r.Height - ft.Height) / 2));
    }

    /// <summary>Aufdruck wie auf der echten Taste.</summary>
    private void DrawPrint(DrawingContext dc, Shapes k, Brush brush, double s)
    {
        var (look, r) = (k.Look, k.TopRect);
        void At(string t, double size, double x, double y)
        {
            if (t.Length > 0) dc.DrawText(Text(t, size * s, brush, 0), new Point(r.X + x * s, r.Y + y * s));
        }

        var pen = new Pen(brush, 0.05 * s);
        pen.Freeze();
        void Line(double x1, double y1, double x2, double y2) =>
            dc.DrawLine(pen, new Point(r.X + x1 * s, r.Y + y1 * s), new Point(r.X + x2 * s, r.Y + y2 * s));
        // waagerechter Pfeil mit Spitze bei (x2, y)
        void Arrow(double x1, double x2, double y)
        {
            var d = x2 < x1 ? 0.08 : -0.08;
            Line(x1, y, x2, y);
            Line(x2, y, x2 + d, y - 0.07);
            Line(x2, y, x2 + d, y + 0.07);
        }

        switch (look.Style)
        {
            case PrintStyle.Bar:
                dc.DrawRoundedRectangle(brush, null, new Rect(r.X + r.Width / 2 - 0.33 * s, r.Y + 0.1 * s, 0.66 * s, 0.06 * s), 0.03 * s, 0.03 * s);
                break;
            case PrintStyle.Symbol:
                var sym = Text(look.Main, 0.42 * s, brush, 0);
                // auf einfachen Tasten etwas ueber der Mitte, auf der hohen Plus-Taste genau mittig
                dc.DrawText(sym, new Point(r.X + (r.Width - sym.Width) / 2, r.Y + (r.Height - sym.Height) / 2 - (look.H > 1 ? 0 : 0.07 * s)));
                break;
            case PrintStyle.Word:
                At(look.Main, WordSize, 0.08, 0.08);
                break;
            case PrintStyle.Enter:
                var word = Text(look.Main, WordSize * s, brush, 0);
                var cx = r.Width / s / 2 + look.Notch / 2; // Mitte des unteren, schmaleren Teils
                var cy = r.Height / s / 2;
                dc.DrawText(word, new Point(r.X + cx * s - word.Width / 2, r.Y + cy * s - word.Height));
                Arrow(cx + 0.2, cx - 0.2, cy + 0.15);
                Line(cx + 0.2, cy + 0.175, cx + 0.2, cy + 0.04);
                break;
            case PrintStyle.Tab:
                At(look.Main, WordSize, 0.08, 0.19);
                Line(0.09, 0.05, 0.09, 0.19);
                Arrow(0.4, 0.12, 0.12);
                Line(0.4, 0.52, 0.4, 0.66);
                Arrow(0.09, 0.37, 0.59);
                break;
            case PrintStyle.Backspace:
                Arrow(0.34, 0.1, 0.23);
                At(look.Main, WordSize, 0.42, 0.08);
                break;
            case PrintStyle.Shift:
                (double X, double Y)[] p = [(0.24, 0.06), (0.4, 0.23), (0.31, 0.23), (0.31, 0.38), (0.17, 0.38), (0.17, 0.23), (0.08, 0.23)];
                for (var n = 0; n < p.Length; n++) Line(p[n].X, p[n].Y, p[(n + 1) % p.Length].X, p[(n + 1) % p.Length].Y);
                At(look.Main, WordSize, 0.48, 0.08);
                break;
            default:
                var single = look.Bottom.Length + look.TopRight.Length == 0;
                At(look.Main, single ? 0.33 : 0.26, 0.09, single ? -0.01 : 0);
                At(look.Bottom, 0.26, 0.09, 0.33);
                At(look.Right, 0.22, 0.47, 0.38);
                At(look.TopRight, 0.26, 0.45, 0);
                break;
        }
    }

    /// <param name="maxWidth">0 = einzeilig ohne Begrenzung, sonst mittig in dieser Breite</param>
    private FormattedText Text(string label, double size, Brush brush, double maxWidth)
    {
        var key = (label, Math.Round(size, 1), brush, Math.Round(maxWidth));
        if (_textCache.TryGetValue(key, out var ft)) return ft;
        ft = new FormattedText(label, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, PrintFace, Math.Max(1, size), brush,
            VisualTreeHelper.GetDpi(this).PixelsPerDip);
        if (maxWidth > 0)
        {
            ft.MaxTextWidth = maxWidth;
            ft.MaxLineCount = 2;
            ft.Trimming = TextTrimming.CharacterEllipsis;
            ft.TextAlignment = TextAlignment.Center;
        }
        if (_textCache.Count > 2000) _textCache.Clear();
        _textCache[key] = ft;
        return ft;
    }

    /// <summary>Umrisse nur neu berechnen, wenn sich die Groesse aendert – Live-Effekte zeichnen 30-mal pro Sekunde.</summary>
    private List<Shapes> GetShapes(double s, double ox, double oy)
    {
        if (_shapes.Count > 0 && _shapesFor == (s, ox, oy)) return _shapes;
        _shapesFor = (s, ox, oy);
        _printLayer = null;
        return _shapes = R98ProLook.Keys.Select(k => new Shapes(k,
            Outline(k, 0, 0, 0, 0.08), Outline(k, -0.1, -0.1, -0.1, 0.16), Outline(k, 0.045, 0.045, 0.045, 0.1),
            Outline(k, 0.12, 0.07, 0.19, 0.1),
            new Rect(ox + (k.X + 0.12) * s, oy + (k.Y + 0.07) * s, (k.W - 0.24) * s, (k.H - 0.26) * s))).ToList();

        // Einzug seitlich, oben und unten in Tasteneinheiten
        Geometry Outline(KeyLook k, double dx, double top, double bottom, double radius)
        {
            Geometry Box(double x, double y, double w, double h) => new RectangleGeometry(
                new Rect(ox + (x + dx) * s, oy + (y + top) * s, Math.Max(1, (w - 2 * dx) * s), Math.Max(1, (h - top - bottom) * s)),
                radius * s, radius * s);
            var g = k.Notch > 0
                ? Geometry.Combine(Box(k.X, k.Y, k.W, k.H / 2 + top + bottom), Box(k.X + k.Notch, k.Y, k.W - k.Notch, k.H), GeometryCombineMode.Union, null)
                : Box(k.X, k.Y, k.W, k.H);
            return Freeze(g);
        }
    }

    private int HitTest(Point p)
    {
        var (s, ox, oy) = Transform();
        foreach (var k in GetShapes(s, ox, oy))
            if (k.Cell.FillContains(p)) return k.Look.Index;
        return -1;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var i = HitTest(e.GetPosition(this));
        if (i != _hover)
        {
            _hover = i;
            InvalidateVisual();
        }
        if (_dragging && PaintMode && i >= 0 && i != _lastDrag && e.LeftButton == MouseButtonState.Pressed)
        {
            _lastDrag = i;
            KeyPainted?.Invoke(i);
        }
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        _hover = -1;
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        var i = HitTest(e.GetPosition(this));
        if (i < 0) return;
        _dragging = true;
        _lastDrag = i;
        CaptureMouse();
        KeyClicked?.Invoke(i, Keyboard.Modifiers);
        if (PaintMode) KeyPainted?.Invoke(i);
        e.Handled = true;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        _dragging = false;
        _lastDrag = -1;
        ReleaseMouseCapture();
    }

    private static Brush Tint(Rgb c, byte alpha) => Freeze(new SolidColorBrush(Color.FromArgb(alpha, c.R, c.G, c.B)));

    private static Color Hex(int rgb) => Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
    private static Brush Solid(int rgb) => Freeze(new SolidColorBrush(Hex(rgb)));
    private static Brush Vertical(int top, int bottom) => Freeze(new LinearGradientBrush(Hex(top), Hex(bottom), 90));

    private static T Freeze<T>(T f) where T : Freezable
    {
        f.Freeze();
        return f;
    }
}
