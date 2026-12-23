using System.Diagnostics;
using RK98Studio.Core.Layout;
using RK98Studio.Core.Model;

namespace RK98Studio.Core.Live;

/// <summary>Ein Effekt, den der PC Bild fuer Bild berechnet und als Live-Bild (0x08) sendet.</summary>
public interface ILiveEffect
{
    string Name { get; }

    /// <summary>Fuellt <paramref name="leds"/> (126 Plaetze, Index = LED-Index). t und dt in Sekunden.</summary>
    void Render(double t, double dt, Rgb[] leds);

    void Start() { }
    void Stop() { }
}

/// <summary>Effekte, die auf Tastendruecke reagieren.</summary>
public interface IKeyReactiveEffect
{
    void OnKeyDown(int ledIndex);
}

/// <summary>
/// Spielt Live-Effekte mit 30 Bildern/s ab. Die Live-Bilder werden nicht gespeichert:
/// Stoppt der Strom, kehrt die Tastatur nach gut einer Sekunde zu ihrem gespeicherten Effekt zurueck.
/// </summary>
public sealed class LiveEngine : IDisposable
{
    /// <summary>Mindestabstand zwischen Bildern. Mehr als ~30 fps zeigt die Tastatur nicht sauber an.</summary>
    public static readonly TimeSpan FrameInterval = TimeSpan.FromMilliseconds(33.4);

    private readonly Action<Rgb[]> _send;
    private readonly object _gate = new();
    private Thread? _thread;
    private volatile bool _running;
    private ILiveEffect? _effect;

    /// <param name="send">Sendet ein Bild an die Tastatur (wirft bei Verbindungsfehlern).</param>
    public LiveEngine(Action<Rgb[]> send) => _send = send;

    public ILiveEffect? Current => _effect;
    public bool IsRunning => _running;

    /// <summary>Globale Helligkeit 0..1, wird auf jedes Bild angewendet.</summary>
    public double Brightness { get; set; } = 1.0;

    /// <summary>Jedes gesendete Bild (fuer die Vorschau in der App). Wird auf dem Effekt-Thread ausgeloest.</summary>
    public event Action<Rgb[]>? FrameRendered;

    /// <summary>Fehler beim Senden (z. B. Tastatur abgezogen). Der Effekt laeuft weiter und versucht es erneut.</summary>
    public event Action<Exception>? SendFailed;

    public event Action? StateChanged;

    public void Start(ILiveEffect effect)
    {
        lock (_gate)
        {
            StopInternal();
            _effect = effect;
            effect.Start();
            _running = true;
            _thread = new Thread(Loop) { IsBackground = true, Name = "LiveEngine", Priority = ThreadPriority.AboveNormal };
            _thread.Start();
        }
        StateChanged?.Invoke();
    }

    public void Stop()
    {
        lock (_gate) StopInternal();
        StateChanged?.Invoke();
    }

    private void StopInternal()
    {
        _running = false;
        _thread?.Join(1000);
        _thread = null;
        _effect?.Stop();
        _effect = null;
    }

    public void OnKeyDown(int ledIndex)
    {
        if (_effect is IKeyReactiveEffect r) r.OnKeyDown(ledIndex);
    }

    private void Loop()
    {
        var leds = new Rgb[R98ProLayout.SlotCount];
        var sw = Stopwatch.StartNew();
        var last = 0.0;
        var failures = 0;
        while (_running)
        {
            var t = sw.Elapsed.TotalSeconds;
            var dt = Math.Min(t - last, 0.25);
            last = t;
            var effect = _effect;
            if (effect == null) break;
            try
            {
                Array.Clear(leds);
                effect.Render(t, dt, leds);
                var b = Math.Clamp(Brightness, 0, 1);
                var frame = new Rgb[leds.Length];
                var anyLit = false;
                for (var i = 0; i < leds.Length; i++)
                {
                    frame[i] = b >= 0.999 ? leds[i] : leds[i].Scale(b);
                    anyLit |= !frame[i].IsBlack;
                }
                // Ein komplett schwarzes Bild haelt die Tastatur nicht – dann eine kaum sichtbare Grundhelligkeit senden.
                if (!anyLit) frame[0] = new Rgb(1, 1, 1);
                _send(frame);
                failures = 0;
                FrameRendered?.Invoke(frame);
            }
            catch (Exception ex)
            {
                if (failures++ == 0) SendFailed?.Invoke(ex);
                Thread.Sleep(Math.Min(2000, 200 * failures));
            }

            var wait = FrameInterval - (sw.Elapsed - TimeSpan.FromSeconds(t));
            if (wait > TimeSpan.Zero) Thread.Sleep(wait);
        }
    }

    public void Dispose() => Stop();
}
