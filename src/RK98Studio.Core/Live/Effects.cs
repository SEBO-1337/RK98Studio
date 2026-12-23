using System.Runtime.InteropServices;
using RK98Studio.Core.Layout;
using RK98Studio.Core.Model;

namespace RK98Studio.Core.Live;

/// <summary>Geometrie-Helfer: Tastenmittelpunkte normiert auf 0..1.</summary>
internal static class Geo
{
    public static readonly KeyDef[] Keys = [.. R98ProLayout.Keys];
    public static readonly double W = R98ProLayout.Width;
    public static readonly double H = R98ProLayout.Height;
    public static double Nx(KeyDef k) => k.CenterX / W;
    public static double Ny(KeyDef k) => k.CenterY / H;
    public const int Columns = 21; // LED-Spalten (Index / 6)
    public const int Rows = 6;
}

/// <summary>Zeigt feste Farben – Vorschau fuer den Editor „Eigene Farben“, ohne den Flash zu beschreiben.</summary>
public sealed class StaticFrameEffect : ILiveEffect
{
    private Rgb[] _colors = new Rgb[R98ProLayout.SlotCount];
    public string Name => "Vorschau";

    public void SetColors(IReadOnlyList<Rgb> colors)
    {
        var c = new Rgb[R98ProLayout.SlotCount];
        for (var i = 0; i < c.Length && i < colors.Count; i++) c[i] = colors[i];
        _colors = c;
    }

    public void Render(double t, double dt, Rgb[] leds) => Array.Copy(_colors, leds, leds.Length);
}

/// <summary>Regenbogen, der ueber die Tastatur laeuft.</summary>
public sealed class RainbowWaveEffect : ILiveEffect
{
    public string Name => "Regenbogenwelle";
    /// <summary>Umdrehungen pro Sekunde-Faktor (0.05..2).</summary>
    public double Speed { get; set; } = 0.35;
    /// <summary>Wie viele Regenbogen gleichzeitig auf die Tastatur passen.</summary>
    public double Spread { get; set; } = 1.0;
    public bool Reverse { get; set; }
    /// <summary>Diagonal statt waagerecht.</summary>
    public bool Diagonal { get; set; }

    public void Render(double t, double dt, Rgb[] leds)
    {
        var dir = Reverse ? 1 : -1;
        foreach (var k in Geo.Keys)
        {
            var pos = Geo.Nx(k) + (Diagonal ? Geo.Ny(k) * 0.35 : 0);
            leds[k.Index] = Rgb.FromHsv(pos * 360 * Spread + dir * t * Speed * 360, 1, 1);
        }
    }
}

/// <summary>Feuer: Hitze steigt von der Leertastenreihe nach oben und kuehlt ab.</summary>
public sealed class FireEffect : ILiveEffect
{
    private readonly double[,] _heat = new double[Geo.Columns, Geo.Rows];
    private readonly Random _rng = new();
    private double _acc;

    public string Name => "Feuer";
    /// <summary>0..1 – wie hoch die Flammen schlagen.</summary>
    public double Intensity { get; set; } = 0.6;
    /// <summary>Simulationsschritte pro Sekunde.</summary>
    public double Speed { get; set; } = 14;
    public FirePalette Palette { get; set; } = FirePalette.Fire;

    public void Render(double t, double dt, Rgb[] leds)
    {
        _acc += dt * Speed;
        while (_acc >= 1)
        {
            Step();
            _acc -= 1;
        }
        foreach (var k in Geo.Keys)
        {
            var c = Math.Clamp(k.Column, 0, Geo.Columns - 1);
            leds[k.Index] = Color(_heat[c, k.Row]);
        }
    }

    private void Step()
    {
        var cooling = 0.32 - 0.22 * Intensity;
        for (var c = 0; c < Geo.Columns; c++)
        {
            // nach oben steigen (Zeile 5 = unten)
            for (var r = 0; r < Geo.Rows - 1; r++)
            {
                var below = _heat[c, r + 1];
                var side = (_heat[Math.Max(0, c - 1), r + 1] + _heat[Math.Min(Geo.Columns - 1, c + 1), r + 1]) / 2;
                _heat[c, r] = Math.Max(0, (below * 0.7 + side * 0.3) - cooling * _rng.NextDouble());
            }
            // neue Glut in der untersten Reihe
            var spark = _rng.NextDouble() < 0.35 + 0.5 * Intensity ? 0.65 + 0.35 * _rng.NextDouble() : 0.25 * _rng.NextDouble();
            _heat[c, Geo.Rows - 1] = Math.Clamp(_heat[c, Geo.Rows - 1] * 0.45 + spark * 0.75, 0, 1);
        }
    }

    private Rgb Color(double h)
    {
        h = Math.Clamp(h, 0, 1);
        return Palette switch
        {
            FirePalette.Ice => Ramp(h, new Rgb(0, 0, 8), new Rgb(0, 40, 160), new Rgb(0, 160, 255), new Rgb(200, 255, 255)),
            FirePalette.Toxic => Ramp(h, new Rgb(0, 6, 0), new Rgb(0, 120, 0), new Rgb(120, 255, 0), new Rgb(230, 255, 160)),
            FirePalette.Plasma => Ramp(h, new Rgb(6, 0, 10), new Rgb(120, 0, 180), new Rgb(255, 40, 160), new Rgb(255, 200, 255)),
            _ => Ramp(h, new Rgb(8, 0, 0), new Rgb(200, 20, 0), new Rgb(255, 120, 0), new Rgb(255, 230, 120)),
        };
    }

    private static Rgb Ramp(double h, Rgb a, Rgb b, Rgb c, Rgb d) => h switch
    {
        < 0.33 => Rgb.Lerp(a, b, h / 0.33),
        < 0.66 => Rgb.Lerp(b, c, (h - 0.33) / 0.33),
        _ => Rgb.Lerp(c, d, (h - 0.66) / 0.34),
    };
}

public enum FirePalette { Fire, Ice, Toxic, Plasma }

/// <summary>Ringe, die sich vom gedrueckten Schalter ausbreiten.</summary>
public sealed class ReactiveEffect : ILiveEffect, IKeyReactiveEffect
{
    private readonly record struct Ripple(double X, double Y, double Born, Rgb Color, int Key);

    private readonly List<Ripple> _ripples = [];
    private readonly object _lock = new();
    private double _now;
    private double _hue;

    public string Name => "Tipp-Reaktion";
    public Rgb Background { get; set; } = new(0, 10, 25);
    public Rgb Color { get; set; } = new(0, 200, 255);
    public bool Rainbow { get; set; } = true;
    /// <summary>Ausbreitung in Tastaturbreiten pro Sekunde.</summary>
    public double RippleSpeed { get; set; } = 0.9;
    /// <summary>Wie lange ein Ring sichtbar bleibt (s).</summary>
    public double Lifetime { get; set; } = 0.9;

    public void OnKeyDown(int ledIndex)
    {
        var k = R98ProLayout.Get(ledIndex);
        if (k == null || !k.IsDrawn) return;
        lock (_lock)
        {
            _hue = (_hue + 37) % 360;
            var c = Rainbow ? Rgb.FromHsv(_hue, 1, 1) : Color;
            _ripples.Add(new Ripple(Geo.Nx(k), Geo.Ny(k) * Geo.H / Geo.W, _now, c, ledIndex));
            if (_ripples.Count > 40) _ripples.RemoveAt(0);
        }
    }

    public void Render(double t, double dt, Rgb[] leds)
    {
        _now = t;
        foreach (var k in Geo.Keys) leds[k.Index] = Background;
        lock (_lock)
        {
            _ripples.RemoveAll(r => t - r.Born > Lifetime);
            foreach (var r in _ripples)
            {
                var age = t - r.Born;
                var radius = age * RippleSpeed;
                var fade = 1 - age / Lifetime;
                foreach (var k in Geo.Keys)
                {
                    var dx = Geo.Nx(k) - r.X;
                    var dy = Geo.Ny(k) * Geo.H / Geo.W - r.Y;
                    var d = Math.Sqrt(dx * dx + dy * dy);
                    var ring = Math.Max(0, 1 - Math.Abs(d - radius) / 0.045);
                    var core = k.Index == r.Key ? fade : 0;
                    var a = Math.Max(ring * fade, core);
                    if (a > 0.01) leds[k.Index] = Rgb.Add(leds[k.Index], r.Color.Scale(a));
                }
            }
        }
    }
}

/// <summary>Faerbt die Tastatur nach der CPU-Auslastung; die Ziffernreihe zeigt sie als Balken.</summary>
public sealed class CpuLoadEffect : ILiveEffect
{
    [StructLayout(LayoutKind.Sequential)]
    private struct FileTime { public uint Low, High; public ulong Value => (ulong)High << 32 | Low; }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemTimes(out FileTime idle, out FileTime kernel, out FileTime user);

    private static readonly int[] BarKeys = [7, 13, 19, 25, 31, 37, 43, 49, 55, 61, 67, 73]; // 1..0, ß, ´
    private ulong _lastIdle, _lastTotal;
    private double _sampleAt = -1, _load, _shown;

    public string Name => "CPU-Last";

    public void Render(double t, double dt, Rgb[] leds)
    {
        if (t - _sampleAt >= 0.5)
        {
            _sampleAt = t;
            if (GetSystemTimes(out var idle, out var kernel, out var user))
            {
                var total = kernel.Value + user.Value; // Kernel-Zeit enthaelt Idle
                if (_lastTotal != 0 && total > _lastTotal)
                    _load = 1 - (double)(idle.Value - _lastIdle) / (total - _lastTotal);
                _lastIdle = idle.Value;
                _lastTotal = total;
            }
        }
        _shown += (_load - _shown) * Math.Min(1, dt * 4);
        var color = LoadColor(_shown);
        var pulse = 0.55 + 0.15 * Math.Sin(t * (1.5 + 5 * _shown));
        foreach (var k in Geo.Keys) leds[k.Index] = color.Scale(pulse * 0.6);
        var lit = _shown * BarKeys.Length;
        for (var i = 0; i < BarKeys.Length; i++)
        {
            var f = Math.Clamp(lit - i, 0, 1);
            leds[BarKeys[i]] = Rgb.Lerp(new Rgb(10, 10, 10), LoadColor((i + 1.0) / BarKeys.Length), f);
        }
    }

    private static Rgb LoadColor(double load) => load < 0.5
        ? Rgb.Lerp(new Rgb(0, 255, 60), new Rgb(255, 210, 0), load / 0.5)
        : Rgb.Lerp(new Rgb(255, 210, 0), new Rgb(255, 0, 0), (load - 0.5) / 0.5);
}
