using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace RK98Studio.App.Services;

/// <summary>
/// Systemweite Tastenkuerzel ueber RegisterHotKey. Windows meldet nur genau diese Tasten und reicht sie nicht
/// an andere Programme weiter – ein Mitlesen aller Tasten (Hook) ist dafuer nicht noetig.
/// Nur auf dem UI-Thread benutzen.
/// </summary>
public sealed class HotkeyService : IDisposable
{
    [Flags]
    public enum Mods : uint { None = 0, Alt = 1, Ctrl = 2, Shift = 4, Win = 8 }

    private const int WmHotkey = 0x0312;
    private const uint ModNoRepeat = 0x4000;
    private static readonly nint HwndMessage = -3;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(nint hwnd, int id, uint mods, uint vk);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(nint hwnd, int id);

    private readonly HwndSource _window;
    private readonly Dictionary<int, Action> _handlers = [];
    private int _nextId = 1;

    public HotkeyService()
    {
        _window = new HwndSource(new HwndSourceParameters("RK98Studio.Hotkeys") { ParentWindow = HwndMessage, WindowStyle = 0 });
        _window.AddHook(WndProc);
    }

    /// <summary>Registriert ein Kuerzel. 0 = nicht moeglich, z. B. weil ein anderes Programm es schon belegt.</summary>
    public int Register(Mods mods, int virtualKey, Action handler, bool repeat = true)
    {
        var id = _nextId++;
        if (!RegisterHotKey(_window.Handle, id, (uint)mods | (repeat ? 0 : ModNoRepeat), (uint)virtualKey)) return 0;
        _handlers[id] = handler;
        return id;
    }

    public void Unregister(int id)
    {
        if (_handlers.Remove(id)) UnregisterHotKey(_window.Handle, id);
    }

    private nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg != WmHotkey) return 0;
        handled = true;
        // Handler kann inzwischen abgemeldet sein (Meldung lag noch in der Warteschlange)
        if (_handlers.TryGetValue((int)wParam, out var h)) h();
        return 0;
    }

    public void Dispose()
    {
        foreach (var id in _handlers.Keys.ToList()) Unregister(id);
        _window.Dispose();
    }
}
