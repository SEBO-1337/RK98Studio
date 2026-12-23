using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using RK98Studio.App.Services;
using RK98Studio.Core.Layout;
using RK98Studio.Core.Model;

namespace RK98Studio.App.Pages;

public abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        Raise(name);
    }

    protected void Raise([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class MacroEventVm : Observable
{
    private bool _down;
    private byte _usage;
    private int _delay;
    private int _number;

    public bool Down { get => _down; set => Set(ref _down, value); }
    public byte Usage { get => _usage; set => Set(ref _usage, value); }

    /// <summary>Pause nach dem Ereignis in ms (0..65535).</summary>
    public int Delay { get => _delay; set => Set(ref _delay, Math.Clamp(value, 0, ushort.MaxValue)); }

    public int Number { get => _number; set => Set(ref _number, value); }

    public MacroEvent ToModel() => new(Down, Usage, (ushort)Delay);
}

public sealed class MacroVm : Observable
{
    private string _name = "Makro";

    public string Name
    {
        get => _name;
        set
        {
            Set(ref _name, value);
            Raise(nameof(Summary));
        }
    }

    /// <summary>Nummer des Makros beim Laden aus der Tastatur (null = neu angelegt).</summary>
    public int? OriginalIndex { get; init; }

    public ObservableCollection<MacroEventVm> Events { get; } = [];

    public string Summary
    {
        get
        {
            var presses = Events.Count(e => e.Down);
            var ms = Events.Sum(e => e.Delay);
            return $"{presses} Tastendruck{(presses == 1 ? "" : "e")} · {(ms >= 1000 ? $"{ms / 1000.0:0.0} s" : $"{ms} ms")}";
        }
    }

    public void Touch() => Raise(nameof(Summary));

    public Macro ToModel() => new() { Name = Name, Events = [.. Events.Select(e => e.ToModel())] };

    public static MacroVm From(Macro m, int? index)
    {
        var vm = new MacroVm { Name = m.Name, OriginalIndex = index };
        foreach (var e in m.Events) vm.Events.Add(new MacroEventVm { Down = e.Down, Usage = e.Usage, Delay = e.DelayAfterMs });
        return vm;
    }
}

/// <summary>Makros anlegen, aufnehmen, bearbeiten und in die Tastatur schreiben.</summary>
public partial class MacroPage : UserControl, IPage
{
    private const int MinDelay = 0;
    private const int DefaultDelay = 30;

    private readonly ObservableCollection<MacroVm> _macros = [];
    private readonly HashSet<byte> _recordDown = [];
    private long _lastRecordMs;
    private bool _recording;
    private bool _dirty;
    private bool _loading;

    private MainWindow Main => (MainWindow)Window.GetWindow(this)!;
    private MacroVm? Current => MacroList.SelectedItem as MacroVm;

    public MacroPage()
    {
        InitializeComponent();
        MacroList.ItemsSource = _macros;
        ColAction.ItemsSource = new[] { new { Value = true, Text = "↓ drücken" }, new { Value = false, Text = "↑ loslassen" } };
        ColKey.ItemsSource = HidKeys.All;
        InsertKey.ItemsSource = HidKeys.All;
        InsertKey.SelectedIndex = 0;
        PreviewKeyDown += (_, e) =>
        {
            if (_recording) e.Handled = true;
        };
        UpdateState();
    }

    // ---------- Laden ----------

    public bool NeedsDevice => true;

    public void OnConnected()
    {
        if (!_dirty) _ = Load();
    }

    public void OnShown() { }

    public void OnHidden() => StopRecording();

    private async Task Load()
    {
        try
        {
            var list = await App.Keyboard.RunAsync(kb => kb.ReadMacros());
            var selected = MacroList.SelectedIndex;
            _macros.Clear();
            for (var i = 0; i < list.Count; i++) _macros.Add(MacroVm.From(list[i], i));
            MacroList.SelectedIndex = Math.Min(selected, _macros.Count - 1);
            SetDirty(false);
        }
        catch (Exception ex)
        {
            if (IsLoaded) Main.ShowToast("Makros konnten nicht gelesen werden: " + ex.Message, MainWindow.ToastKind.Error);
        }
    }

    // ---------- Liste ----------

    private void OnMacroSelected(object sender, SelectionChangedEventArgs e)
    {
        StopRecording();
        var m = Current;
        Editor.Visibility = m != null ? Visibility.Visible : Visibility.Collapsed;
        EmptyHint.Visibility = m != null ? Visibility.Collapsed : Visibility.Visible;
        _loading = true;
        NameBox.Text = m?.Name ?? "";
        _loading = false;
        Events.ItemsSource = m?.Events;
        if (m != null) Renumber();
        else UpdateState();
    }

    private void OnNew(object sender, RoutedEventArgs e)
    {
        if (_macros.Count >= MacroCodec.MaxMacros) return;
        var n = 1;
        while (_macros.Any(m => m.Name == $"Makro {n}")) n++;
        var vm = new MacroVm { Name = $"Makro {n}" };
        _macros.Add(vm);
        MacroList.SelectedItem = vm;
        SetDirty(true);
        NameBox.Focus();
        NameBox.SelectAll();
    }

    private void OnDuplicate(object sender, RoutedEventArgs e)
    {
        if (Current is not { } m) return;
        var copy = MacroVm.From(m.ToModel(), null);
        copy.Name = (m.Name.Length > Macro.MaxNameLength - 2 ? m.Name[..(Macro.MaxNameLength - 2)] : m.Name) + " 2";
        _macros.Insert(_macros.IndexOf(m) + 1, copy);
        MacroList.SelectedItem = copy;
        SetDirty(true);
    }

    private async void OnDelete(object sender, RoutedEventArgs e)
    {
        if (Current is not { } m) return;
        var keys = new List<string>();
        if (m.OriginalIndex is { } idx && App.Keyboard.IsConnected)
        {
            try
            {
                keys = await App.Keyboard.RunAsync(kb => FindAssignments(kb.ReadKeymap(0), kb.ReadKeymap(1), idx));
            }
            catch
            {
                // nur fuer den Hinweis
            }
        }
        var text = $"Makro „{m.Name}“ löschen?";
        if (keys.Count > 0)
            text += $"\n\nEs liegt auf: {string.Join(", ", keys)}.\nDiese Tasten werden beim Speichern auf „keine Funktion“ gesetzt.";
        if (MessageBox.Show(Main, text, "Makro löschen", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        var pos = _macros.IndexOf(m);
        _macros.Remove(m);
        MacroList.SelectedIndex = Math.Min(pos, _macros.Count - 1);
        SetDirty(true);
    }

    private static List<string> FindAssignments(KeyAction[] l0, KeyAction[] l1, int macroIndex)
    {
        var r = new List<string>();
        foreach (var (map, prefix) in new[] { (l0, ""), (l1, "Fn+") })
            for (var i = 0; i < map.Length; i++)
                if (map[i].Kind == KeyActionType.Macro && map[i].MacroIndex == macroIndex)
                    r.Add(prefix + R98ProLayout.LabelOf(i));
        return r;
    }

    private void OnNameChanged(object sender, TextChangedEventArgs e)
    {
        if (_loading || Current is not { } m) return;
        m.Name = NameBox.Text.Trim().Length == 0 ? "Makro" : NameBox.Text;
        SetDirty(true);
    }

    // ---------- Ereignisse ----------

    private void Renumber()
    {
        if (Current is not { } m) return;
        for (var i = 0; i < m.Events.Count; i++) m.Events[i].Number = i + 1;
        m.Touch();
        UpdateState();
    }

    private void OnCellEditEnding(object? sender, DataGridCellEditEndingEventArgs e)
    {
        Dispatcher.BeginInvoke(() =>
        {
            Current?.Touch();
            SetDirty(true);
        });
    }

    private int InsertPosition()
    {
        if (Current is not { } m) return 0;
        return Events.SelectedItem is MacroEventVm sel ? m.Events.IndexOf(sel) + 1 : m.Events.Count;
    }

    private void OnInsertKey(object sender, RoutedEventArgs e)
    {
        if (Current is not { } m || InsertKey.SelectedItem is not HidKey k) return;
        var pos = InsertPosition();
        var delay = int.TryParse(AllDelay.Text, out var d) ? d : DefaultDelay;
        var down = new MacroEventVm { Down = true, Usage = k.Usage, Delay = delay };
        m.Events.Insert(pos, down);
        m.Events.Insert(pos + 1, new MacroEventVm { Down = false, Usage = k.Usage, Delay = delay });
        Events.SelectedItem = m.Events[pos + 1];
        Renumber();
        SetDirty(true);
    }

    private void OnRemoveEvent(object sender, RoutedEventArgs e)
    {
        if (Current is not { } m) return;
        foreach (var ev in Events.SelectedItems.Cast<MacroEventVm>().ToList()) m.Events.Remove(ev);
        Renumber();
        SetDirty(true);
    }

    private void Move(int dir)
    {
        if (Current is not { } m || Events.SelectedItem is not MacroEventVm ev) return;
        var i = m.Events.IndexOf(ev);
        var j = i + dir;
        if (j < 0 || j >= m.Events.Count) return;
        m.Events.Move(i, j);
        Events.SelectedItem = ev;
        Renumber();
        SetDirty(true);
    }

    private void OnMoveUp(object sender, RoutedEventArgs e) => Move(-1);
    private void OnMoveDown(object sender, RoutedEventArgs e) => Move(1);

    private void OnSetAllDelays(object sender, RoutedEventArgs e)
    {
        if (Current is not { } m || !int.TryParse(AllDelay.Text, out var d)) return;
        for (var i = 0; i < m.Events.Count; i++) m.Events[i].Delay = i == m.Events.Count - 1 ? 0 : d;
        Renumber();
        SetDirty(true);
    }

    // ---------- Aufnahme ----------

    private void OnRecord(object sender, RoutedEventArgs e)
    {
        if (RecordBtn.IsChecked == true) StartRecording();
        else StopRecording();
    }

    private void StartRecording()
    {
        if (Current is not { } m) return;
        if (m.Events.Count > 0 &&
            MessageBox.Show(Main, "Die vorhandenen Schritte dieses Makros werden durch die Aufnahme ersetzt.", "Aufnehmen",
                MessageBoxButton.OKCancel, MessageBoxImage.Information) != MessageBoxResult.OK)
        {
            RecordBtn.IsChecked = false;
            return;
        }
        m.Events.Clear();
        _recordDown.Clear();
        _lastRecordMs = -1;
        _recording = true;
        RecordText.Text = "Aufnahme beenden";
        RecordHint.Visibility = Visibility.Visible;
        App.Hook.KeyEvent += OnHookKey;
        App.Hook.Acquire(this);
        Keyboard.ClearFocus();
        Renumber();
    }

    private void StopRecording()
    {
        if (!_recording) return;
        _recording = false;
        App.Hook.KeyEvent -= OnHookKey;
        App.Hook.Release(this);
        RecordBtn.IsChecked = false;
        RecordText.Text = "Aufnehmen";
        RecordHint.Visibility = Visibility.Collapsed;
        if (Current is { } m)
        {
            // noch gedrueckte Tasten loslassen, damit das Makro keine Taste "haengen" laesst
            foreach (var u in _recordDown) m.Events.Add(new MacroEventVm { Down = false, Usage = u });
            _recordDown.Clear();
            if (m.Events.Count > 0) m.Events[^1].Delay = 0;
            if (DelayFixed.IsChecked == true || DelayNone.IsChecked == true)
            {
                var fixedMs = DelayNone.IsChecked == true ? MinDelay : int.TryParse(FixedDelay.Text, out var f) ? f : DefaultDelay;
                for (var i = 0; i < m.Events.Count - 1; i++) m.Events[i].Delay = fixedMs;
            }
            Renumber();
            SetDirty(true);
        }
    }

    private void OnHookKey(HookKeyEvent e)
    {
        if (!_recording || Current is not { } m) return;
        if (Window.GetWindow(this) is not { IsActive: true }) return;
        var hid = HidKeys.FromScanCode(e.ScanCode, e.Extended);
        if (hid == null) return;
        // Tastenwiederholung beim Halten ignorieren
        if (e.Down && !_recordDown.Add(hid.Usage)) return;
        if (!e.Down && !_recordDown.Remove(hid.Usage)) return;
        if (m.Events.Count > 0 && _lastRecordMs >= 0) m.Events[^1].Delay = (int)Math.Min(ushort.MaxValue, e.TimestampMs - _lastRecordMs);
        _lastRecordMs = e.TimestampMs;
        m.Events.Add(new MacroEventVm { Down = e.Down, Usage = hid.Usage, Number = m.Events.Count + 1 });
        Events.ScrollIntoView(m.Events[^1]);
        m.Touch();
        UpdateState();
    }

    // ---------- Speichern ----------

    private void SetDirty(bool dirty)
    {
        _dirty = dirty;
        UpdateState();
    }

    private void UpdateState()
    {
        var models = _macros.Select(m => m.ToModel()).ToList();
        var size = MacroCodec.EncodedSize(models);
        var tooBig = size > MacroCodec.Capacity;
        MemBar.Value = Math.Min(size, MacroCodec.Capacity);
        MemBar.Foreground = (Brush)FindResource(tooBig ? "ErrorBrush" : size > 440 ? "WarnBrush" : "AccentBrush");
        MemText.Text = $"{size} von {MacroCodec.Capacity} Byte";
        DirtyHint.Text = tooBig ? "Zu groß für den Speicher der Tastatur – Schritte oder Makros entfernen" : "Ungespeicherte Änderungen";
        DirtyHint.Foreground = (Brush)FindResource(tooBig ? "ErrorBrush" : "WarnBrush");
        DirtyHint.Visibility = _dirty || tooBig ? Visibility.Visible : Visibility.Collapsed;
        SaveBtn.IsEnabled = _dirty && !tooBig && !_recording;
        RevertBtn.IsEnabled = _dirty && !_recording;
        DupBtn.IsEnabled = DelBtn.IsEnabled = Current != null && !_recording;
        if (Current is { } m)
        {
            var open = m.Events.GroupBy(e => e.Usage).Where(g => g.Count(x => x.Down) != g.Count(x => !x.Down)).Select(g => HidKeys.LabelOf(g.Key)).ToList();
            EventSummary.Text = $"{m.Events.Count} Schritte · Dauer {m.Events.Sum(e => e.Delay)} ms" +
                                (open.Count > 0 ? $" · Achtung: {string.Join(", ", open)} wird nicht gleich oft gedrückt wie losgelassen" : "");
        }
    }

    private async void OnRevert(object sender, RoutedEventArgs e) => await Load();

    private async void OnSave(object sender, RoutedEventArgs e)
    {
        StopRecording();
        var models = _macros.Select(m => m.ToModel()).ToList();
        // Alte Nummer -> neue Nummer, damit Tastenbelegungen nach Loeschen/Verschieben stimmen
        var remap = new Dictionary<int, int>();
        for (var i = 0; i < _macros.Count; i++)
            if (_macros[i].OriginalIndex is { } old) remap[old] = i;
        var removed = 0;

        SaveBtn.IsEnabled = false;
        var ok = await Main.RunDevice(() => App.Keyboard.RunAsync(kb =>
        {
            kb.WriteMacros(models);
            for (var layer = 0; layer < 2; layer++)
            {
                var map = kb.ReadKeymap(layer);
                var changed = false;
                for (var i = 0; i < map.Length; i++)
                {
                    if (map[i].Kind != KeyActionType.Macro) continue;
                    if (remap.TryGetValue(map[i].MacroIndex, out var ni))
                    {
                        if (ni == map[i].MacroIndex) continue;
                        map[i] = map[i] with { C = (byte)ni };
                    }
                    else
                    {
                        map[i] = KeyAction.None;
                        removed++;
                    }
                    changed = true;
                }
                if (changed) kb.WriteKeymap(layer, map);
            }
        }));
        if (!ok)
        {
            UpdateState();
            return;
        }
        Main.ShowToast(removed > 0
            ? $"Makros gespeichert. {removed} Taste(n) mit gelöschtem Makro haben jetzt keine Funktion."
            : "Makros gespeichert.");
        await Load();
    }
}
