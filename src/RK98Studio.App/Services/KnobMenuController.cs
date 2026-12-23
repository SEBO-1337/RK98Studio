using System.Runtime.InteropServices;
using System.Windows.Threading;
using RK98Studio.Core.Layout;
using RK98Studio.Core.Menu;
using RK98Studio.Core.Model;
using RK98Studio.Core.Protocol;

namespace RK98Studio.App.Services;

/// <summary>
/// Knopf-Menue: Druck auf den Drehknopf (Strg+Alt+F11 aus der Tastatur) oeffnet es, Drehen (Lauter/Leiser) waehlt,
/// Druecken bestaetigt. Lauter/Leiser, Pfeile, Enter und Esc gehoeren dem Menue nur, solange es offen ist.
/// </summary>
public sealed class KnobMenuController : IDisposable
{
    private const int VkF11 = 0x7A, VkReturn = 0x0D, VkEscape = 0x1B;
    private const int VkLeft = 0x25, VkUp = 0x26, VkRight = 0x27, VkDown = 0x28;
    private const int VkVolumeDown = 0xAE, VkVolumeUp = 0xAF;
    private const int VkLButton = 0x01, VkRButton = 0x02;
    private const HotkeyService.Mods TriggerMods = HotkeyService.Mods.Ctrl | HotkeyService.Mods.Alt;

    /// <summary>Ohne Eingabe schliesst sich das Menue nach dieser Zeit.</summary>
    private static readonly TimeSpan IdleTimeout = TimeSpan.FromSeconds(8);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vk);

    private readonly AppSettings _settings;
    private readonly KeyboardService _kb;
    private readonly LiveController _live;
    private readonly HotkeyService _hotkeys;
    private readonly ProgramKeyService _programKeys;
    private readonly Dispatcher _ui = Dispatcher.CurrentDispatcher;
    private readonly DispatcherTimer _watch;
    private readonly List<int> _navKeys = [];
    private KnobMenuWindow? _window;
    private MenuNavigator? _nav;
    private DateTime _lastInput;
    private readonly int _triggerKey;
    private int _trigger;
    private int _session;

    public KnobMenuController(AppSettings settings, KeyboardService kb, LiveController live, HotkeyService hotkeys, ProgramKeyService programKeys,
        int triggerKey = VkF11)
    {
        // Der Pruefmodus nimmt eine andere Taste, damit er eine laufende App nicht ausloest
        _triggerKey = triggerKey;
        _programKeys = programKeys;
        _settings = settings;
        _kb = kb;
        _live = live;
        _hotkeys = hotkeys;
        _watch = new DispatcherTimer(DispatcherPriority.Input, _ui) { Interval = TimeSpan.FromMilliseconds(40) };
        _watch.Tick += (_, _) => Watch();
        _kb.Connected += () => _ui.BeginInvoke(() => _ = RefreshFromDeviceAsync());
        UpdateTrigger();
    }

    public bool IsOpen => _nav != null;

    /// <summary>Fensterzugriff fuer den Pruefmodus.</summary>
    public KnobMenuWindow? Window => _window;
    public MenuNavigator? Navigator => _nav;

    /// <summary>Belegt ein anderes Programm Strg+Alt+F11, kann das Menue nicht aufgehen.</summary>
    public bool TriggerBlocked { get; private set; }

    /// <summary>Zuletzt gelesene Funktionen des Knopfs (Standard-Ebene): druecken, links, rechts.</summary>
    public (KeyAction Press, KeyAction Left, KeyAction Right)? Knob { get; private set; }

    public bool IsOnKnob => Knob?.Press == KeyAction.OpenKnobMenu;

    /// <summary>Waehlt Drehen im Menue aus? Nur, wenn der Knopf Lauter/Leiser sendet.</summary>
    public bool RotationWorks => Knob is not { } k || (k.Left == KeyAction.Consumer(0xEA) && k.Right == KeyAction.Consumer(0xE9))
                                                   || (k.Left == KeyAction.Consumer(0xE9) && k.Right == KeyAction.Consumer(0xEA));

    public IReadOnlyList<MenuItemConfig> Items => _settings.KnobMenuItems ?? KnobMenu.DefaultItems();

    /// <summary>Symbole der Programme im Menue schon vorab laden, damit es beim Oeffnen gleich vollstaendig ist.</summary>
    public void PreloadIcons()
    {
        foreach (var i in Items.Where(i => i.Kind == MenuItemKind.Open)) _ = ShellIcons.GetAsync(i.Arg);
    }

    /// <summary>Belegung oder Zustand hat sich geaendert (UI-Thread).</summary>
    public event Action? Changed;

    /// <summary>Eine Aktion ist fehlgeschlagen.</summary>
    public event Action<string>? Failed;

    // ---------- Belegung ----------

    /// <summary>Liest nach, ob das Menue auf einer Taste liegt, und schaltet das Tastenkuerzel passend an oder aus.</summary>
    public async Task RefreshFromDeviceAsync()
    {
        try
        {
            var (l0, l1) = await _kb.RunAsync(kb => (kb.ReadKeymap(0), kb.ReadKeymap(1)));
            Knob = (l0[R98ProLayout.KnobPress], l0[R98ProLayout.KnobLeft], l0[R98ProLayout.KnobRight]);
            _programKeys.Update(l0, l1);
            SetActive(l0.Contains(KeyAction.OpenKnobMenu) || l1.Contains(KeyAction.OpenKnobMenu));
        }
        catch
        {
            // nicht verbunden: beim letzten bekannten Stand bleiben
        }
        Changed?.Invoke();
    }

    public async Task PutOnKnobAsync()
    {
        var before = await SetKnobPressAsync(_ => KeyAction.OpenKnobMenu);
        if (before != KeyAction.OpenKnobMenu) _settings.KnobPreviousAction = before.Value;
        _settings.Save();
        await RefreshFromDeviceAsync();
    }

    public async Task RemoveFromKnobAsync()
    {
        var back = _settings.KnobPreviousAction is { } v
            ? KeyAction.FromValue(v)
            : R98ProLayout.DefaultLayer()[R98ProLayout.KnobPress];
        await SetKnobPressAsync(current => current == KeyAction.OpenKnobMenu ? back : current);
        _settings.KnobPreviousAction = null;
        _settings.Save();
        await RefreshFromDeviceAsync();
    }

    /// <summary>Lesen-Aendern-Schreiben; geschrieben wird nur bei einer echten Aenderung (Flash).</summary>
    private Task<KeyAction> SetKnobPressAsync(Func<KeyAction, KeyAction> change) => _kb.RunAsync(kb =>
    {
        var map = kb.ReadKeymap(0);
        var before = map[R98ProLayout.KnobPress];
        var after = change(before);
        if (after != before)
        {
            map[R98ProLayout.KnobPress] = after;
            kb.WriteKeymap(0, map);
        }
        return before;
    });

    private void SetActive(bool active)
    {
        if (_settings.KnobMenuActive != active)
        {
            _settings.KnobMenuActive = active;
            _settings.Save();
        }
        UpdateTrigger();
    }

    private void UpdateTrigger()
    {
        if (_settings.KnobMenuActive && _trigger == 0)
        {
            _trigger = _hotkeys.Register(TriggerMods, _triggerKey, OnTrigger, repeat: false);
            TriggerBlocked = _trigger == 0;
        }
        else if (!_settings.KnobMenuActive)
        {
            if (_trigger != 0) _hotkeys.Unregister(_trigger);
            _trigger = 0;
            TriggerBlocked = false;
        }
    }

    // ---------- Bedienung ----------

    private void OnTrigger()
    {
        if (IsOpen) Press();
        else Open();
    }

    public void Open()
    {
        if (IsOpen) return;
        var session = ++_session;
        _nav = new MenuNavigator(BuildNodes(null));
        if (_window == null)
        {
            _window = new KnobMenuWindow();
            _window.RowHovered += i => Input(() => _nav?.Select(i));
            _window.RowClicked += i =>
            {
                _nav?.Select(i);
                Press();
            };
        }
        _window.Open(_nav);
        GrabNavKeys();
        // Klicks von vor dem Oeffnen verwerfen, damit sie das Menue nicht gleich wieder schliessen
        GetAsyncKeyState(VkLButton);
        GetAsyncKeyState(VkRButton);
        _lastInput = DateTime.UtcNow;
        _watch.Start();
        _ = MarkActiveEffectAsync(session);
    }

    public void Close()
    {
        if (!IsOpen) return;
        _nav = null;
        _watch.Stop();
        foreach (var id in _navKeys) _hotkeys.Unregister(id);
        _navKeys.Clear();
        _window?.Hide();
    }

    private List<MenuNode> BuildNodes(byte? activeHardware) =>
        KnobMenu.Build(Items, _live.Effects.Select(e => e.Name), activeHardware, _live.IsPreviewing ? null : _live.Current?.Name);

    /// <summary>Der aktive Lichteffekt steht nur in der Tastatur. Das Menue wartet nicht darauf, der Haken kommt nach.</summary>
    private async Task MarkActiveEffectAsync(int session)
    {
        if (!_kb.IsConnected) return;
        try
        {
            var id = await _kb.RunAsync(kb => kb.ReadSettings().ActiveEffect);
            // nur, wenn dasselbe Menue noch unberuehrt auf der obersten Ebene steht
            if (session != _session || _nav is not { Depth: 0 } nav) return;
            var selected = nav.Selected;
            _nav = new MenuNavigator(BuildNodes(id));
            _nav.Select(selected);
        }
        catch
        {
            // Haken ist nur Beiwerk
        }
    }

    private void GrabNavKeys()
    {
        void Grab(int vk, Action act, HotkeyService.Mods mods = HotkeyService.Mods.None)
        {
            var id = _hotkeys.Register(mods, vk, () => Input(act));
            if (id != 0) _navKeys.Add(id);
        }

        Grab(VkVolumeUp, () => _nav?.Move(1));
        Grab(VkVolumeDown, () => _nav?.Move(-1));
        // Wer den Knopf beim Drehen noch gedrueckt haelt, haelt damit auch Strg+Alt
        Grab(VkVolumeUp, () => _nav?.Move(1), TriggerMods);
        Grab(VkVolumeDown, () => _nav?.Move(-1), TriggerMods);
        Grab(VkDown, () => _nav?.Move(1));
        Grab(VkUp, () => _nav?.Move(-1));
        Grab(VkRight, () =>
        {
            if (_nav is { } n && n.Items[n.Selected].Children != null) Press();
        });
        Grab(VkLeft, () => GoBack(false));
        Grab(VkReturn, Press);
        Grab(VkEscape, () => GoBack(true));
    }

    private void Input(Action act)
    {
        if (!IsOpen) return;
        _lastInput = DateTime.UtcNow;
        act();
        if (_nav != null) _window?.SetSelected(_nav.Selected);
    }

    private void GoBack(bool closeAtRoot)
    {
        if (_nav == null) return;
        if (_nav.Back()) _window?.SetItems(_nav);
        else if (closeAtRoot) Close();
    }

    public void Press()
    {
        if (_nav == null) return;
        _lastInput = DateTime.UtcNow;
        if (_nav.Press() is not { } action)
        {
            _window?.SetItems(_nav);
            return;
        }
        // zuerst schliessen: sonst faengt das Menue eigene Tasten ab oder ist auf dem Screenshot
        Close();
        if (action.Kind != MenuItemKind.Close) _ = RunAsync(action);
    }

    private async Task RunAsync(MenuItemConfig action)
    {
        try
        {
            await MenuActions.WaitForModifiersReleasedAsync();
            await MenuActions.RunAsync(action);
        }
        catch (Exception ex)
        {
            Failed?.Invoke($"{action.DisplayLabel}: {ex.Message}");
        }
    }

    /// <summary>Schliesst bei Klick daneben oder wenn laenger nichts passiert.</summary>
    private void Watch()
    {
        if (!IsOpen || _window == null) return;
        // Bit 0 = seit der letzten Abfrage gedrueckt, Bit 15 = gerade gedrueckt
        var clicked = GetAsyncKeyState(VkLButton) != 0 | GetAsyncKeyState(VkRButton) != 0;
        if ((clicked && !_window.ContainsCursor()) || DateTime.UtcNow - _lastInput > IdleTimeout) Close();
    }

    public void Dispose()
    {
        Close();
        if (_trigger != 0) _hotkeys.Unregister(_trigger);
        _trigger = 0;
        _window?.Close();
    }
}
