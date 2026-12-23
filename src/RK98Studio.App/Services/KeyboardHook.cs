using System.Diagnostics;
using System.Runtime.InteropServices;

namespace RK98Studio.App.Services;

/// <summary>Ein Tastenereignis aus dem globalen Hook (Scancode, damit es unabhaengig vom Layout ist).</summary>
public readonly record struct HookKeyEvent(bool Down, ushort ScanCode, bool Extended, int VirtualKey, long TimestampMs);

/// <summary>
/// Globaler Low-Level-Tastatur-Hook. Wird nur installiert, solange ihn etwas braucht
/// (Tipp-Reaktion oder Makro-Aufnahme), und liest nur mit – Tasten werden nie blockiert.
/// </summary>
public sealed class KeyboardHook : IDisposable
{
    private const int WhKeyboardLl = 13;
    private const int WmKeyDown = 0x0100, WmKeyUp = 0x0101, WmSysKeyDown = 0x0104, WmSysKeyUp = 0x0105;
    private const int LlkhfExtended = 0x01, LlkhfInjected = 0x10;

    [StructLayout(LayoutKind.Sequential)]
    private struct KbdLlHookStruct
    {
        public int VkCode;
        public int ScanCode;
        public int Flags;
        public int Time;
        public nint ExtraInfo;
    }

    private delegate nint HookProc(int nCode, nint wParam, nint lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern nint SetWindowsHookExW(int idHook, HookProc lpfn, nint hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnhookWindowsHookEx(nint hhk);

    [DllImport("user32.dll")]
    private static extern nint CallNextHookEx(nint hhk, int nCode, nint wParam, nint lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern nint GetModuleHandleW(string? lpModuleName);

    private readonly HookProc _proc;
    private readonly HashSet<object> _users = [];
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private nint _hook;

    public KeyboardHook() => _proc = Callback;

    /// <summary>Wird auf dem UI-Thread ausgeloest. Handler muessen schnell sein.</summary>
    public event Action<HookKeyEvent>? KeyEvent;

    /// <summary>Hook anfordern; mehrere Nutzer teilen sich einen Hook.</summary>
    public void Acquire(object user)
    {
        _users.Add(user);
        if (_hook != 0) return;
        using var p = Process.GetCurrentProcess();
        _hook = SetWindowsHookExW(WhKeyboardLl, _proc, GetModuleHandleW(p.MainModule?.ModuleName), 0);
    }

    public void Release(object user)
    {
        _users.Remove(user);
        if (_users.Count > 0 || _hook == 0) return;
        UnhookWindowsHookEx(_hook);
        _hook = 0;
    }

    private nint Callback(int nCode, nint wParam, nint lParam)
    {
        if (nCode >= 0)
        {
            var msg = (int)wParam;
            var data = Marshal.PtrToStructure<KbdLlHookStruct>(lParam);
            // Von Programmen eingespeiste Tasten (z. B. andere Makro-Tools) ignorieren
            if ((data.Flags & LlkhfInjected) == 0 && msg is WmKeyDown or WmSysKeyDown or WmKeyUp or WmSysKeyUp)
            {
                var ev = new HookKeyEvent(msg is WmKeyDown or WmSysKeyDown, (ushort)data.ScanCode,
                    (data.Flags & LlkhfExtended) != 0, data.VkCode, _clock.ElapsedMilliseconds);
                try
                {
                    KeyEvent?.Invoke(ev);
                }
                catch
                {
                    // Fehler im Handler duerfen die Tastatur nie blockieren
                }
            }
        }
        return CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    public void Dispose()
    {
        if (_hook != 0) UnhookWindowsHookEx(_hook);
        _hook = 0;
    }
}
