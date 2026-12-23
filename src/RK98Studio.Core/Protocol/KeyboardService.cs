using System.ComponentModel;
using System.Diagnostics;
using RK98Studio.Core.Live;
using RK98Studio.Core.Model;

namespace RK98Studio.Core.Protocol;

/// <summary>
/// Haelt die Verbindung zur Tastatur, erkennt An- und Abstecken und fuehrt Geraetebefehle im Hintergrund aus.
/// </summary>
public sealed class KeyboardService : IDisposable
{
    private readonly Timer _poll;
    private readonly object _gate = new();
    private R98Keyboard? _kb;
    private bool _disposed;

    /// <param name="connect">false = nie verbinden (Pruefmodus der App)</param>
    public KeyboardService(bool connect = true)
    {
        Live = new LiveEngine(frame =>
        {
            var kb = _kb ?? throw new KeyboardNotFoundException("nicht verbunden");
            kb.WriteLiveFrame(frame);
        });
        _poll = new Timer(_ => Poll(), null, connect ? TimeSpan.Zero : Timeout.InfiniteTimeSpan,
            connect ? TimeSpan.FromSeconds(2) : Timeout.InfiniteTimeSpan);
    }

    public LiveEngine Live { get; }

    public bool IsConnected => _kb != null;
    public string Status { get; private set; } = "Suche Tastatur …";

    /// <summary>Wird bei Verbindungsaenderung ausgeloest (auf einem Hintergrund-Thread).</summary>
    public event Action? ConnectionChanged;

    /// <summary>Wird nach jedem erfolgreichen (Wieder-)Verbinden ausgeloest, z. B. um Daten neu zu laden.</summary>
    public event Action? Connected;

    /// <summary>Laeuft die offizielle RK-Software? Dann wuerden sich beide Programme gegenseitig ueberschreiben.</summary>
    public static bool IsRkSoftwareRunning()
    {
        try
        {
            var p = Process.GetProcessesByName("DeviceDriver");
            foreach (var x in p) x.Dispose();
            return p.Length > 0;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Beendet die RK-Software. Schlaegt fehl, wenn sie mit Adminrechten laeuft.</summary>
    public static bool TryStopRkSoftware(out string message)
    {
        try
        {
            foreach (var p in Process.GetProcessesByName("DeviceDriver"))
            {
                using (p)
                {
                    p.Kill();
                    p.WaitForExit(3000);
                }
            }
            message = "RK-Software beendet.";
            return true;
        }
        catch (Win32Exception)
        {
            message = "Die RK-Software läuft mit Administratorrechten. Bitte über ihr Tray-Symbol beenden.";
            return false;
        }
        catch (Exception ex)
        {
            message = "RK-Software konnte nicht beendet werden: " + ex.Message;
            return false;
        }
    }

    private void Poll()
    {
        if (_disposed) return;
        bool changed = false, connectedNow = false;
        lock (_gate)
        {
            // Beide Programme nutzen denselben Kanal: Anfragen und Antworten wuerden sich vermischen.
            if (IsRkSoftwareRunning())
            {
                const string waiting = "Wartet – die RK-Software läuft";
                if (_kb != null) changed = DropConnection(waiting);
                else if (Status != waiting)
                {
                    Status = waiting;
                    changed = true;
                }
            }
            else if (_kb != null)
            {
                if (R98Keyboard.FindPath() == null) changed = DropConnection("Tastatur getrennt");
            }
            else
            {
                R98Keyboard? kb = null;
                try
                {
                    kb = R98Keyboard.Open();
                    kb.Handshake();
                    _kb = kb;
                    Status = "Verbunden";
                    changed = connectedNow = true;
                }
                catch (KeyboardNotFoundException ex)
                {
                    changed = Status != ex.Message;
                    Status = ex.Message;
                }
                catch (Exception ex)
                {
                    kb?.Dispose();
                    changed = true;
                    Status = "Verbindung fehlgeschlagen: " + ex.Message;
                }
            }
        }
        if (changed) ConnectionChanged?.Invoke();
        if (connectedNow) Connected?.Invoke();
    }

    private bool DropConnection(string status)
    {
        _kb?.Dispose();
        _kb = null;
        Status = status;
        return true;
    }

    /// <summary>Fuehrt einen Geraetebefehl im Hintergrund aus. Verbindungsfehler trennen sauber.</summary>
    public Task<T> RunAsync<T>(Func<R98Keyboard, T> action) => Task.Run(() =>
    {
        var kb = _kb ?? throw new KeyboardNotFoundException("Die Tastatur ist nicht verbunden.");
        try
        {
            return action(kb);
        }
        catch (Exception ex) when (ex is Win32Exception or IOException)
        {
            bool changed;
            lock (_gate) changed = DropConnection("Verbindung verloren: " + ex.Message);
            if (changed) ConnectionChanged?.Invoke();
            throw;
        }
    });

    public Task RunAsync(Action<R98Keyboard> action) => RunAsync<object?>(kb =>
    {
        action(kb);
        return null;
    });

    /// <summary>Einstellungsblock lesen, aendern und zurueckschreiben (wie die RK-Software).</summary>
    public Task UpdateSettingsAsync(Action<LightingSettings> change, int profile = 0) => RunAsync(kb =>
    {
        var s = kb.ReadSettings(profile);
        var before = s.ToArray();
        change(s);
        if (!before.AsSpan().SequenceEqual(s.ToArray())) kb.WriteSettings(s, profile);
    });

    public void Dispose()
    {
        _disposed = true;
        _poll.Dispose();
        Live.Dispose();
        lock (_gate) _kb?.Dispose();
        _kb = null;
    }
}
