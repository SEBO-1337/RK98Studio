using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using RK98Studio.Core.Layout;
using RK98Studio.Core.Model;

namespace RK98Studio.App.Controls;

/// <summary>
/// Zeichnet die R98Pro als Vektorgrafik. Tasten koennen eingefaerbt, beschriftet, markiert und angeklickt werden.
/// Ziehen mit gedrueckter Maus meldet jede ueberstrichene Taste (zum Malen von Farben).
/// </summary>
public sealed class KeyboardView : FrameworkElement
{
    private static readonly Typeface LabelFace = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    private static readonly Brush Plate = Freeze(new SolidColorBrush(Color.FromRgb(0x16, 0x19, 0x1E)));
    private static readonly Pen PlatePen = Freeze(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(0x2C, 0x31, 0x39))), 1));
    private static readonly Color Keycap = Color.FromRgb(0x27, 0x2C, 0x34);
    private static readonly Pen KeyPen = Freeze(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(0x38, 0x3E, 0x48))), 1));
    private static readonly Pen HoverPen = Freeze(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(0x8A, 0x93, 0xA0))), 1.5));
    private static readonly Brush LightText = Freeze(new SolidColorBrush(Color.FromRgb(0xE8, 0xEA, 0xED)));
    private static readonly Brush DimText = Freeze(new SolidColorBrush(Color.FromRgb(0x9A, 0xA3, 0xAE)));
    private static readonly Brush DarkText = Freeze(new SolidColorBrush(Color.FromRgb(0x10, 0x12, 0x15)));

    private readonly Dictionary<(string, double, Brush), FormattedText> _textCache = [];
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

    /// <summary>Beschriftung je Taste; null = Standardbeschriftung aus dem Layout.</summary>
    public Func<int, string?>? LabelProvider { get; set; }

    /// <summary>Tasten mit geaenderter Belegung (werden in Akzentfarbe beschriftet).</summary>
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
        var lw = R98ProLayout.Width;
        var lh = R98ProLayout.Height;
        var s = Math.Min(ActualWidth / lw, ActualHeight / lh);
        if (s <= 0 || double.IsInfinity(s)) s = 1;
        return (s, (ActualWidth - lw * s) / 2, (ActualHeight - lh * s) / 2);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var ratio = R98ProLayout.Height / R98ProLayout.Width;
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
        var minX = R98ProLayout.Keys.Min(k => k.X) - 12;
        var minY = R98ProLayout.Keys.Min(k => k.Y) - 12;
        var plate = new Rect(ox + minX * s, oy + minY * s, (R98ProLayout.Width - minX - 8) * s, (R98ProLayout.Height - minY - 8) * s);
        dc.DrawRoundedRectangle(Plate, PlatePen, plate, 14 * s, 14 * s);

        foreach (var k in R98ProLayout.Keys)
        {
            var color = _colors != null && k.Index < _colors.Length ? _colors[k.Index] : Rgb.Black;
            var lit = !color.IsBlack;
            var geo = KeyGeometry(k, s, ox, oy, 1.6);

            if (lit)
            {
                // Leuchten: weicher Schein hinter der Taste
                var glow = new SolidColorBrush(Color.FromArgb(70, color.R, color.G, color.B));
                glow.Freeze();
                dc.DrawGeometry(glow, null, KeyGeometry(k, s, ox, oy, -1.2));
            }

            var fill = lit ? Blend(Keycap, color, 0.62) : Keycap;
            var fillBrush = new SolidColorBrush(fill);
            fillBrush.Freeze();
            Pen pen = Selected.Contains(k.Index) ? selectPen : k.Index == _hover ? HoverPen : KeyPen;
            dc.DrawGeometry(fillBrush, pen, geo);

            var label = LabelProvider?.Invoke(k.Index) ?? k.Label;
            if (string.IsNullOrEmpty(label) || k.Index == 35 && LabelProvider == null) continue;
            var bright = lit && (0.299 * fill.R + 0.587 * fill.G + 0.114 * fill.B) > 150;
            Brush textBrush = bright ? DarkText : Highlighted.Contains(k.Index) ? accentText : lit ? LightText : DimText;
            var size = Math.Max(7, (label.Length > 3 ? 8.2 : 10.5) * s);
            var maxW = Math.Max(1, k.W * s - 4);
            var ft = Text(label, size, textBrush, maxW);
            var cx = ox + k.CenterX * s;
            var cy = oy + (k.Shape == "IsoEnter" ? k.Y + 16 : k.CenterY) * s;
            // Zentrierter Text: Ursprung ist die linke Kante der Textbreite (MaxTextWidth), nicht des Textes
            dc.DrawText(ft, new Point(cx - maxW / 2, cy - ft.Height / 2));
        }
    }

    private FormattedText Text(string label, double size, Brush brush, double maxWidth)
    {
        var key = (label + "|" + Math.Round(maxWidth), Math.Round(size, 1), brush);
        if (_textCache.TryGetValue(key, out var ft)) return ft;
        ft = new FormattedText(label, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, LabelFace, size, brush,
            VisualTreeHelper.GetDpi(this).PixelsPerDip)
        {
            MaxTextWidth = maxWidth,
            MaxLineCount = 2,
            Trimming = TextTrimming.CharacterEllipsis,
            TextAlignment = TextAlignment.Center,
        };
        if (_textCache.Count > 2000) _textCache.Clear();
        _textCache[key] = ft;
        return ft;
    }

    private static Geometry KeyGeometry(KeyDef k, double s, double ox, double oy, double inset)
    {
        var r = 4 * s;
        if (k.Shape == "IsoEnter")
        {
            // L-foermiges ISO-Enter: oben breit, unten schmaler (Polygon aus KB.ini UnRectKey)
            double x1 = ox + (k.X + inset) * s, x2 = ox + (k.X + k.W - inset) * s, xm = ox + (k.X + 11 + inset) * s;
            double y1 = oy + (k.Y + inset) * s, ym = oy + (k.Y + 33) * s, y2 = oy + (k.Y + k.H - inset) * s;
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(new Point(x1, y1), true, true);
                c.LineTo(new Point(x2, y1), true, true);
                c.LineTo(new Point(x2, y2), true, true);
                c.LineTo(new Point(xm, y2), true, true);
                c.LineTo(new Point(xm, ym), true, true);
                c.LineTo(new Point(x1, ym), true, true);
            }
            g.Freeze();
            return g;
        }
        var rect = new Rect(ox + (k.X + inset) * s, oy + (k.Y + inset) * s, Math.Max(1, (k.W - 2 * inset) * s),
            Math.Max(1, (k.H - 2 * inset) * s));
        var rg = new RectangleGeometry(rect, r, r);
        rg.Freeze();
        return rg;
    }

    private int HitTest(Point p)
    {
        var (s, ox, oy) = Transform();
        foreach (var k in R98ProLayout.Keys)
            if (KeyGeometry(k, s, ox, oy, 0).FillContains(p)) return k.Index;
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

    private static Color Blend(Color a, Rgb b, double t) => Color.FromRgb(
        (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

    private static T Freeze<T>(T f) where T : Freezable
    {
        f.Freeze();
        return f;
    }
}
