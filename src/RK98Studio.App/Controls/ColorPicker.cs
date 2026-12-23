using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using RK98Studio.Core.Model;

namespace RK98Studio.App.Controls;

/// <summary>
/// Farbwaehler: links die gewaehlte Farbe, rechts das Feld fuer Saettigung und Helligkeit, darunter der Farbton-Balken,
/// Hex-Eingabe und Schnellfarben. Haelt den Farbton selbst, damit er bei Weiss, Grau und Schwarz nicht verloren geht.
/// </summary>
public sealed class ColorPicker : UserControl
{
    private const double Corner = 10;

    private readonly Border _preview = new() { CornerRadius = new CornerRadius(Corner, 0, 0, Corner) };
    private readonly SatValField _field = new(Corner) { Focusable = true };
    private readonly HueBar _hueBar = new() { Focusable = true, Height = 18, Margin = new Thickness(0, 12, 0, 12) };
    private readonly TextBox _hex = new() { Width = 84, Height = 32, Margin = new Thickness(0, 0, 10, 6), VerticalContentAlignment = VerticalAlignment.Center };
    private readonly WrapPanel _row = new();
    private readonly Grid _top = new() { Height = 130 };
    private double _h, _s = 1, _v = 1;
    private Rgb _color = new(255, 0, 0);

    public ColorPicker()
    {
        Focusable = false;
        IsTabStop = false;
        // Aufteilung wie bei gaengigen Farbwaehlern: gut ein Drittel Vorschau, der Rest Farbfeld
        _top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(37, GridUnitType.Star) });
        _top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(63, GridUnitType.Star) });
        Grid.SetColumn(_field, 1);
        _top.Children.Add(_preview);
        _top.Children.Add(_field);
        _row.Children.Add(_hex);
        AddSwatches(HardwareEffects.Swatches);

        var root = new StackPanel { UseLayoutRounding = true };
        root.Children.Add(_top);
        root.Children.Add(_hueBar);
        root.Children.Add(_row);
        Content = root;

        AutomationProperties.SetName(_hex, "Farbe als Hex-Wert");
        _field.ToolTip = "Sättigung und Helligkeit";
        _hueBar.ToolTip = "Farbton";
        _field.Picked += (s, v) => PickHsv(_h, s, v);
        _hueBar.Picked += h => PickHsv(h, _s, _v);
        _hex.LostFocus += (_, _) => CommitHex();
        _hex.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) CommitHex();
        };
        Refresh();
    }

    /// <summary>Der Nutzer hat eine andere Farbe gewaehlt (beim Ziehen fortlaufend). Setzen von <see cref="Color"/> meldet nichts.</summary>
    public event Action<Rgb>? ColorPicked;

    /// <summary>Wird gerade im Farbfeld oder am Farbton-Balken gezogen?</summary>
    public bool IsDragging => _field.IsMouseCaptured || _hueBar.IsMouseCaptured;

    /// <summary>Hoehe des Farbfelds.</summary>
    public double FieldHeight
    {
        get => _top.Height;
        set => _top.Height = value;
    }

    public Rgb Color
    {
        get => _color;
        set
        {
            if (value != _color)
            {
                var (h, s, v) = value.ToHsv();
                // Schwarz hat weder Farbton noch Saettigung, Grau keinen Farbton: bisherige Werte behalten
                if (v > 0)
                {
                    if (s > 0) _h = h;
                    _s = s;
                }
                _v = v;
                _color = value;
            }
            Refresh();
        }
    }

    /// <summary>Haengt Schnellfarben hinter die vorhandenen an.</summary>
    public void AddSwatches(params Rgb[] colors)
    {
        foreach (var c in colors)
        {
            var b = new Button
            {
                Style = (Style)Application.Current.FindResource("Swatch"),
                Background = Solid(c),
                Width = 24,
                Height = 24,
                Margin = new Thickness(0, 4, 6, 6),
                ToolTip = c.Hex,
            };
            AutomationProperties.SetName(b, "Farbe " + c.Hex);
            b.Click += (_, _) => Pick(c);
            _row.Children.Add(b);
        }
    }

    private void Pick(Rgb c)
    {
        var changed = c != _color;
        Color = c;
        if (changed) ColorPicked?.Invoke(c);
    }

    private void PickHsv(double h, double s, double v)
    {
        (_h, _s, _v) = (h, s, v);
        var c = Rgb.FromHsv(h, s, v);
        var changed = c != _color;
        _color = c;
        Refresh();
        if (changed) ColorPicked?.Invoke(c);
    }

    private void CommitHex()
    {
        if (Rgb.TryParseHex(_hex.Text, out var c)) Pick(c);
        else _hex.Text = _color.Hex;
    }

    private void Refresh()
    {
        _preview.Background = Solid(_color);
        _hex.Text = _color.Hex;
        _field.Show(_h, _s, _v);
        _hueBar.Show(_h);
    }

    private static SolidColorBrush Solid(Rgb c) => Freeze(new SolidColorBrush(System.Windows.Media.Color.FromRgb(c.R, c.G, c.B)));

    private static T Freeze<T>(T f) where T : Freezable
    {
        f.Freeze();
        return f;
    }

    // ---------- Gemeinsames von Farbfeld und Farbton-Balken ----------

    /// <summary>Flaeche, auf der ein Ring per Maus oder Pfeiltasten verschoben wird.</summary>
    private abstract class DragSurface : FrameworkElement
    {
        // Dunkler Ring wie gewuenscht; der duenne helle Rand haelt ihn auch auf Schwarz sichtbar
        private static readonly Pen RingPen = Freeze(new Pen(Freeze(new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x33, 0x38, 0x3E))), 3));
        private static readonly Pen HaloPen = Freeze(new Pen(Freeze(new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x90, 0xFF, 0xFF, 0xFF))), 1));

        protected abstract void MoveTo(Point p);

        /// <summary>Pfeiltaste: dx/dy in Schritten (rechts und oben positiv).</summary>
        protected abstract void Step(int dx, int dy);

        protected static void DrawRing(DrawingContext dc, Point at, double radius, Rgb fill)
        {
            dc.DrawEllipse(Solid(fill), RingPen, at, radius, radius);
            dc.DrawEllipse(null, HaloPen, at, radius + 2, radius + 2);
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            // Fokus zuerst: eine angefangene Hex-Eingabe wird dadurch noch vor dem Klick uebernommen
            Focus();
            CaptureMouse();
            MoveTo(e.GetPosition(this));
            e.Handled = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (IsMouseCaptured) MoveTo(e.GetPosition(this));
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if (!IsMouseCaptured) return;
            ReleaseMouseCapture();
            e.Handled = true;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            var (dx, dy) = e.Key switch
            {
                Key.Left => (-1, 0),
                Key.Right => (1, 0),
                Key.Up => (0, 1),
                Key.Down => (0, -1),
                _ => (0, 0),
            };
            if (dx == 0 && dy == 0) return;
            Step(dx, dy);
            e.Handled = true;
        }
    }

    /// <summary>Saettigung (waagerecht) und Helligkeit (senkrecht) zum aktuellen Farbton.</summary>
    private sealed class SatValField : DragSurface
    {
        private const double RingRadius = 8;
        private const double KeyStep = 0.02;
        private static readonly Brush White = Freeze(new LinearGradientBrush(
            System.Windows.Media.Color.FromArgb(255, 255, 255, 255), System.Windows.Media.Color.FromArgb(0, 255, 255, 255), 0));
        private static readonly Brush Black = Freeze(new LinearGradientBrush(
            System.Windows.Media.Color.FromArgb(0, 0, 0, 0), System.Windows.Media.Color.FromArgb(255, 0, 0, 0), 90));

        private readonly double _corner;
        private double _h, _s, _v;

        public SatValField(double corner)
        {
            _corner = corner;
            Cursor = Cursors.Cross;
        }

        public event Action<double, double>? Picked;

        public void Show(double h, double s, double v)
        {
            (_h, _s, _v) = (h, s, v);
            InvalidateVisual();
        }

        protected override void MoveTo(Point p)
        {
            if (ActualWidth <= 0 || ActualHeight <= 0) return;
            Picked?.Invoke(Math.Clamp(p.X / ActualWidth, 0, 1), 1 - Math.Clamp(p.Y / ActualHeight, 0, 1));
        }

        protected override void Step(int dx, int dy) =>
            Picked?.Invoke(Math.Clamp(_s + dx * KeyStep, 0, 1), Math.Clamp(_v + dy * KeyStep, 0, 1));

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w <= _corner || h <= 2 * _corner) return;
            var r = new Size(_corner, _corner);
            var shape = new StreamGeometry();
            using (var g = shape.Open())
            {
                g.BeginFigure(new Point(0, 0), true, true);
                g.LineTo(new Point(w - _corner, 0), false, false);
                g.ArcTo(new Point(w, _corner), r, 0, false, SweepDirection.Clockwise, false, false);
                g.LineTo(new Point(w, h - _corner), false, false);
                g.ArcTo(new Point(w - _corner, h), r, 0, false, SweepDirection.Clockwise, false, false);
                g.LineTo(new Point(0, h), false, false);
            }
            shape.Freeze();
            var all = new Rect(0, 0, w, h);
            dc.PushClip(shape);
            dc.DrawRectangle(Solid(Rgb.FromHsv(_h, 1, 1)), null, all);
            dc.DrawRectangle(White, null, all);
            dc.DrawRectangle(Black, null, all);
            dc.Pop();
            DrawRing(dc, new Point(_s * w, (1 - _v) * h), RingRadius, Rgb.FromHsv(_h, _s, _v));
        }
    }

    /// <summary>Farbton 0..360 Grad als Regenbogen-Balken.</summary>
    private sealed class HueBar : DragSurface
    {
        private const double RingRadius = 11;
        // Ringradius plus Strichstaerke, damit der Ring am Ende nicht abgeschnitten wird
        private const double Inset = 14;
        private const double KeyStep = 2;
        private double _h;

        public HueBar() => Cursor = Cursors.Hand;

        public event Action<double>? Picked;

        public void Show(double h)
        {
            _h = h;
            InvalidateVisual();
        }

        // Der Ring bleibt innerhalb des Balkens; der Verlauf beginnt und endet deshalb ebenso eingerueckt
        private double Travel => Math.Max(1, ActualWidth - 2 * Inset);

        protected override void MoveTo(Point p) => Picked?.Invoke(Math.Clamp((p.X - Inset) / Travel, 0, 1) * 360);

        protected override void Step(int dx, int dy) => Picked?.Invoke(Math.Clamp(_h + (dx + dy) * KeyStep, 0, 360));

        protected override void OnRender(DrawingContext dc)
        {
            var stops = new GradientStopCollection();
            for (var i = 0; i <= 6; i++)
            {
                var c = Rgb.FromHsv(i * 60, 1, 1);
                stops.Add(new GradientStop(System.Windows.Media.Color.FromRgb(c.R, c.G, c.B), i / 6.0));
            }
            var rainbow = Freeze(new LinearGradientBrush(stops, new Point(Inset, 0), new Point(Inset + Travel, 0))
            {
                MappingMode = BrushMappingMode.Absolute,
            });
            var r = ActualHeight / 2;
            dc.DrawRoundedRectangle(rainbow, null, new Rect(0, 0, ActualWidth, ActualHeight), r, r);
            DrawRing(dc, new Point(Inset + _h / 360 * Travel, r), RingRadius, Rgb.FromHsv(_h, 1, 1));
        }
    }
}
