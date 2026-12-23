using RK98Studio.Core.Menu;
using RK98Studio.Core.Model;

namespace RK98Studio.App.Services;

/// <summary>
/// Programmtasten: Eine Taste sendet Strg+Alt+Shift+F1 … F12 (siehe <see cref="LaunchKeys"/>),
/// RK98 Studio faengt das ab und startet das hinterlegte Programm.
/// </summary>
public sealed class ProgramKeyService : IDisposable
{
    private const HotkeyService.Mods Mods = HotkeyService.Mods.Ctrl | HotkeyService.Mods.Alt | HotkeyService.Mods.Shift;

    private readonly AppSettings _settings;
    private readonly HotkeyService _hotkeys;
    private readonly Dictionary<int, int> _registered = []; // Platz -> Kuerzel-Id

    public ProgramKeyService(AppSettings settings, HotkeyService hotkeys)
    {
        _settings = settings;
        _hotkeys = hotkeys;
        Register();
    }

    public IReadOnlyDictionary<int, MenuItemConfig> Programs =>
        _settings.ProgramKeys ?? (IReadOnlyDictionary<int, MenuItemConfig>)new Dictionary<int, MenuItemConfig>();

    /// <summary>Plaetze, deren Kuerzel ein anderes Programm schon belegt.</summary>
    public HashSet<int> Blocked { get; } = [];

    /// <summary>Hinterlegte Programme haben sich geaendert.</summary>
    public event Action? Changed;

    /// <summary>Ein Programm liess sich nicht starten.</summary>
    public event Action<string>? Failed;

    public MenuItemConfig? ProgramOf(KeyAction a) => LaunchKeys.SlotOf(a) is { } s && Programs.TryGetValue(s, out var p) ? p : null;

    /// <summary>Beschreibung fuer die Tastenbelegung; null = keine Programmtaste.</summary>
    public string? Describe(KeyAction a) => LaunchKeys.SlotOf(a) is not { } s ? null
        : Programs.TryGetValue(s, out var p) ? "Startet " + p.DisplayLabel
        : $"Programmtaste {s + 1} – in RK98 Studio ist kein Programm dafür hinterlegt";

    /// <summary>Kurzname fuer die Tastenkappe; null = keine Programmtaste.</summary>
    public string? ShortLabel(KeyAction a) => LaunchKeys.SlotOf(a) is not { } s ? null
        : Programs.TryGetValue(s, out var p) ? p.DisplayLabel : $"Programm {s + 1}";

    public void Assign(int slot, MenuItemConfig program)
    {
        _settings.ProgramKeys = new Dictionary<int, MenuItemConfig>(Programs) { [slot] = program };
        _settings.Save();
        Register();
        Changed?.Invoke();
        _ = ShellIcons.GetAsync(program.Arg);
    }

    /// <summary>Nach dem Lesen der Tastenbelegung: Kuerzel genau fuer die Plaetze anmelden, die auf einer Taste liegen.</summary>
    public void Update(IEnumerable<KeyAction> layer0, IEnumerable<KeyAction> layer1)
    {
        var used = LaunchKeys.UsedSlots(layer0, layer1).Order().ToList();
        if (!(_settings.ProgramKeySlotsInUse ?? []).SequenceEqual(used))
        {
            _settings.ProgramKeySlotsInUse = used;
            _settings.Save();
        }
        Register();
        Changed?.Invoke();
    }

    private void Register()
    {
        var wanted = (_settings.ProgramKeySlotsInUse ?? []).Where(Programs.ContainsKey).ToHashSet();
        foreach (var slot in _registered.Keys.Where(s => !wanted.Contains(s)).ToList())
        {
            _hotkeys.Unregister(_registered[slot]);
            _registered.Remove(slot);
        }
        Blocked.Clear();
        foreach (var slot in wanted.Where(s => !_registered.ContainsKey(s)))
        {
            var id = _hotkeys.Register(Mods, LaunchKeys.VirtualKey(slot), () => _ = RunAsync(slot), repeat: false);
            if (id == 0) Blocked.Add(slot);
            else _registered[slot] = id;
        }
    }

    private async Task RunAsync(int slot)
    {
        if (!Programs.TryGetValue(slot, out var program)) return;
        try
        {
            await MenuActions.WaitForModifiersReleasedAsync();
            await MenuActions.RunAsync(program);
        }
        catch (Exception ex)
        {
            Failed?.Invoke($"{program.DisplayLabel}: {ex.Message}");
        }
    }

    public void Dispose()
    {
        foreach (var id in _registered.Values) _hotkeys.Unregister(id);
        _registered.Clear();
    }
}
