using RK98Studio.Core.Model;

namespace RK98Studio.Core.Menu;

/// <summary>
/// Programmtasten: Die Tastatur kann selbst keine Programme starten. Eine Programmtaste sendet deshalb
/// Strg+Alt+Shift+F1 … F12 (ein „Platz“ je Programm), und RK98 Studio startet das hinterlegte Programm.
/// Diese Kombinationen benutzt praktisch kein anderes Programm, und sie liegen im Tastatur-Report der R98Pro.
/// </summary>
public static class LaunchKeys
{
    /// <summary>Strg+Alt+Shift mit F1 … F12.</summary>
    public const int SlotCount = 12;

    public const KeyModifiers Modifiers = KeyModifiers.LeftCtrl | KeyModifiers.LeftShift | KeyModifiers.LeftAlt;

    private const byte UsageF1 = 0x3A; // F1 … F12 liegen als HID-Codes lueckenlos hintereinander (0x3A … 0x45)
    private const int VirtualKeyF1 = 0x70;

    public static KeyAction Trigger(int slot)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(slot);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(slot, SlotCount);
        return KeyAction.Key((byte)(UsageF1 + slot), Modifiers);
    }

    /// <summary>Welcher Platz gehoert zu dieser Tastenfunktion? null = keine Programmtaste.</summary>
    public static int? SlotOf(KeyAction a) =>
        a.Kind == KeyActionType.Keyboard && a.Modifiers == Modifiers && a.Usage >= UsageF1 && a.Usage < UsageF1 + SlotCount
            ? a.Usage - UsageF1
            : null;

    /// <summary>Virtueller Tastencode fuer RegisterHotKey.</summary>
    public static int VirtualKey(int slot) => VirtualKeyF1 + slot;

    /// <summary>Plaetze, die in den Tastenbelegungen tatsaechlich auf einer Taste liegen.</summary>
    public static HashSet<int> UsedSlots(params IEnumerable<KeyAction>[] layers) =>
        layers.SelectMany(l => l).Select(SlotOf).OfType<int>().ToHashSet();

    /// <summary>
    /// Platz fuer ein Programm auf Taste (layer, index). Liegt dasselbe Ziel schon auf einem Platz, teilen sich
    /// die Tasten ihn. Sonst der kleinste Platz, den keine andere Taste benutzt – bevorzugt einer ohne alten Eintrag.
    /// null = alle Plaetze belegt.
    /// </summary>
    public static int? ChooseSlot(string target, IReadOnlyDictionary<int, MenuItemConfig> programs,
        IReadOnlyList<IReadOnlyList<KeyAction>> layers, int layer, int index)
    {
        var used = new HashSet<int>();
        for (var l = 0; l < layers.Count; l++)
            for (var i = 0; i < layers[l].Count; i++)
                if ((l != layer || i != index) && SlotOf(layers[l][i]) is { } s) used.Add(s);

        var same = programs
            .Where(p => p.Key is >= 0 and < SlotCount && string.Equals(p.Value.Arg, target, StringComparison.OrdinalIgnoreCase))
            .Select(p => p.Key).Order().Cast<int?>().FirstOrDefault();
        if (same != null) return same;

        var free = Enumerable.Range(0, SlotCount).Where(s => !used.Contains(s)).ToList();
        return free.Where(s => !programs.ContainsKey(s)).Cast<int?>().FirstOrDefault() ?? free.Cast<int?>().FirstOrDefault();
    }

    /// <summary>Kleinster freier Platz; null = alle belegt.</summary>
    public static int? FreeSlot(IEnumerable<int> taken)
    {
        var t = taken.ToHashSet();
        for (var i = 0; i < SlotCount; i++)
            if (!t.Contains(i)) return i;
        return null;
    }
}
