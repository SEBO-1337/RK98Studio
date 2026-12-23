using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using RK98Studio.App.Services;
using RK98Studio.Core.Layout;
using RK98Studio.Core.Menu;
using RK98Studio.Core.Model;

namespace RK98Studio.App.Pages;

/// <summary>Eintrag der Tastenliste.</summary>
public sealed record KeyItem(byte Usage, string Label, string Group)
{
    public string Display => Label;
}

/// <summary>Tastenbelegung der Ebenen Standard und Fn inklusive Drehknopf.</summary>
public partial class KeymapPage : UserControl, IPage
{
    private const int ModifierUsageFirst = 0xE0;
    private const int ModifierUsageLast = 0xE7;

    private readonly KeyAction[][] _maps = [R98ProLayout.DefaultLayer(), R98ProLayout.DefaultFnLayer()];
    private readonly ListCollectionView _keyView;
    private readonly HashSet<int> _heldModifiers = [];
    private List<Macro> _macros = [];
    private int _layer;
    private int _sel = -1;
    private bool _loading;
    private bool _loaded;
    private bool _capturing;
    private bool _captureOtherKey;
    private MenuItemConfig? _program;

    private MainWindow Main => (MainWindow)Window.GetWindow(this)!;

    public KeymapPage()
    {
        InitializeComponent();
        var items = HidKeys.All.Select(k => new KeyItem(k.Usage, k.Label, k.Group)).ToList();
        _keyView = new ListCollectionView(items);
        _keyView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(KeyItem.Group)));
        KeyList.ItemsSource = _keyView;
        MediaList.ItemsSource = ConsumerKeys.All;
        Kb.LabelProvider = LabelFor;
        Kb.KeyClicked += (i, _) => Select(i);
        PreviewKeyDown += (_, e) =>
        {
            // Waehrend der Aufnahme keine Tasten an die Oberflaeche weitergeben (sonst loest z. B. Enter Knoepfe aus)
            if (_capturing) e.Handled = true;
        };
        Editor.IsEnabled = false;
        UpdateKnobButtons();
        Refresh();
    }

    // ---------- Laden ----------

    public bool NeedsDevice => true;

    public void OnConnected() => _ = Load();

    public void OnShown()
    {
        App.Hook.KeyEvent += OnHookKey;
        App.Hook.Acquire(this);
        if (_loaded) _ = LoadMacros();
    }

    public void OnHidden()
    {
        StopCapture();
        App.Hook.KeyEvent -= OnHookKey;
        App.Hook.Release(this);
    }

    private async Task Load()
    {
        try
        {
            var (l0, l1, macros) = await App.Keyboard.RunAsync(kb => (kb.ReadKeymap(0), kb.ReadKeymap(1), kb.ReadMacros()));
            _maps[0] = l0;
            _maps[1] = l1;
            _macros = macros;
            _loaded = true;
            Refresh();
            if (_sel >= 0) Select(_sel);
        }
        catch (Exception ex)
        {
            if (IsLoaded) Main.ShowToast("Tastenbelegung konnte nicht gelesen werden: " + ex.Message, MainWindow.ToastKind.Error);
        }
    }

    private async Task LoadMacros()
    {
        try
        {
            _macros = await App.Keyboard.RunAsync(kb => kb.ReadMacros());
            Refresh();
            if (_sel >= 0) Select(_sel);
        }
        catch
        {
            // Namen sind nur Beschriftung
        }
    }

    // ---------- Anzeige ----------

    private string? MacroName(int i) => i < _macros.Count ? _macros[i].Name : null;

    private string? LabelFor(int index)
    {
        var a = _maps[_layer][index];
        var def = R98ProLayout.DefaultFor(_layer)[index];
        if (_layer == 0 && a == def) return R98ProLayout.LabelOf(index);
        if (_layer == 1 && a.IsNone) return "";
        return Short(a);
    }

    /// <summary>Beschreibung inklusive Programmtasten, die nur RK98 Studio kennt.</summary>
    private string Describe(KeyAction a) => App.ProgramKeys.Describe(a) ?? a.Describe(MacroName);

    private string Short(KeyAction a) => App.ProgramKeys.ShortLabel(a) ?? a.Value switch
    {
        0x08030100 => "Hell +",
        0x08030200 => "Hell −",
        0x08040100 => "Tempo +",
        0x08040200 => "Tempo −",
        0x07000001 => "Win-Sperre",
        _ => a.ShortLabel(MacroName),
    };

    private void Refresh()
    {
        Kb.Highlighted.Clear();
        var def = R98ProLayout.DefaultFor(_layer);
        for (var i = 0; i < R98ProLayout.SlotCount; i++)
            if (_maps[_layer][i] != def[i]) Kb.Highlighted.Add(i);
        Kb.Selected.Clear();
        if (_sel >= 0) Kb.Selected.Add(_sel);
        Kb.Refresh();
        UpdateKnobButtons();

        MacroCombo.ItemsSource = null;
        MacroCombo.ItemsSource = _macros;
        NoMacros.Visibility = _macros.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateKnobButtons()
    {
        foreach (var (btn, idx, name) in new[]
                 {
                     (KnobLeftBtn, R98ProLayout.KnobLeft, "↺ links"),
                     (KnobPressBtn, R98ProLayout.KnobPress, "● drücken"),
                     (KnobRightBtn, R98ProLayout.KnobRight, "↻ rechts"),
                 })
        {
            btn.Content = $"{name}: {Short(_maps[_layer][idx])}";
            btn.IsChecked = _sel == idx;
        }
    }

    private void OnLayer(object sender, RoutedEventArgs e)
    {
        // feuert schon waehrend InitializeComponent (IsChecked im XAML)
        if (!IsLoaded) return;
        _layer = LayerFn.IsChecked == true ? 1 : 0;
        Refresh();
        if (_sel >= 0) Select(_sel);
    }

    private void OnKnob(object sender, RoutedEventArgs e)
    {
        if (sender is ToggleButton { Tag: string tag }) Select(int.Parse(tag));
    }

    // ---------- Auswahl ----------

    private void Select(int index)
    {
        _sel = index;
        Kb.Selected.Clear();
        Kb.Selected.Add(index);
        Kb.InvalidateVisual();
        UpdateKnobButtons();
        Editor.IsEnabled = true;

        var a = _maps[_layer][index];
        var def = R98ProLayout.DefaultFor(_layer)[index];
        SelKey.Text = R98ProLayout.LabelOf(index);
        SelLayer.Text = _layer == 0 ? "Standard-Ebene" : "Fn-Ebene – wirkt, solange Fn gedrückt ist";
        SelCurrent.Text = Describe(a);
        SelDefault.Text = def.Describe(MacroName);
        SelRaw.Text = $"Platz {index} · {a}";
        LoadEditor(a);
    }

    private void LoadEditor(KeyAction a)
    {
        _loading = true;
        foreach (CheckBox cb in ModPanel.Children) cb.IsChecked = false;
        KeyList.SelectedItem = null;
        MediaList.SelectedItem = null;
        _program = null;
        switch (a.Kind)
        {
            case KeyActionType.Keyboard when LaunchKeys.SlotOf(a) != null:
                CatProgram.IsChecked = true;
                _program = App.ProgramKeys.ProgramOf(a);
                break;
            case KeyActionType.Keyboard when a == KeyAction.OpenKnobMenu:
                CatMenu.IsChecked = true;
                break;
            case KeyActionType.Keyboard when !a.IsNone:
                CatKey.IsChecked = true;
                if (a.Usage == 0)
                {
                    // reiner Modifier: als Taste in der Liste waehlen, wenn es genau einer ist
                    var usage = ModifierUsage(a.Modifiers);
                    if (usage != null) SelectKeyItem(usage.Value);
                    else SetModifierBoxes(a.Modifiers);
                }
                else
                {
                    SetModifierBoxes(a.Modifiers);
                    SelectKeyItem(a.Usage);
                }
                break;
            case KeyActionType.Consumer:
                CatMedia.IsChecked = true;
                MediaList.SelectedItem = ConsumerKeys.All.FirstOrDefault(k => k.Usage == a.ConsumerUsage);
                MediaList.ScrollIntoView(MediaList.SelectedItem ?? MediaList.Items[0]);
                break;
            case KeyActionType.Macro:
                CatMacro.IsChecked = true;
                MacroCombo.SelectedIndex = a.MacroIndex < _macros.Count ? a.MacroIndex : -1;
                ModeCount.IsChecked = a.MacroMode == MacroRepeatMode.Count;
                ModeHeld.IsChecked = a.MacroMode == MacroRepeatMode.WhileHeld;
                ModeToggle.IsChecked = a.MacroMode == MacroRepeatMode.UntilPressedAgain;
                MacroCount.Text = Math.Max(1, a.MacroCount).ToString();
                break;
            case KeyActionType.Keyboard:
                CatNone.IsChecked = true;
                break;
            default:
                CatDefault.IsChecked = true;
                break;
        }
        _loading = false;
        ShowCategory();
        UpdateApplyPreview();
    }

    private void SetModifierBoxes(KeyModifiers m)
    {
        // Linke und rechte Variante gelten in der Auswahl als gleich (ausser AltGr)
        foreach (CheckBox cb in ModPanel.Children)
        {
            var bit = (KeyModifiers)byte.Parse((string)cb.Tag);
            cb.IsChecked = bit switch
            {
                KeyModifiers.LeftCtrl => m.HasFlag(KeyModifiers.LeftCtrl) || m.HasFlag(KeyModifiers.RightCtrl),
                KeyModifiers.LeftShift => m.HasFlag(KeyModifiers.LeftShift) || m.HasFlag(KeyModifiers.RightShift),
                KeyModifiers.LeftWin => m.HasFlag(KeyModifiers.LeftWin) || m.HasFlag(KeyModifiers.RightWin),
                _ => m.HasFlag(bit),
            };
        }
    }

    private void SelectKeyItem(byte usage)
    {
        KeySearch.Text = "";
        var item = _keyView.SourceCollection.Cast<KeyItem>().FirstOrDefault(k => k.Usage == usage);
        KeyList.SelectedItem = item;
        if (item != null) KeyList.ScrollIntoView(item);
    }

    private static byte? ModifierUsage(KeyModifiers m)
    {
        for (var i = 0; i < 8; i++)
            if ((byte)m == 1 << i) return (byte)(ModifierUsageFirst + i);
        return null;
    }

    // ---------- Editor ----------

    private void OnCategory(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        ShowCategory();
        UpdateApplyPreview();
    }

    private void ShowCategory()
    {
        PanelKey.Visibility = CatKey.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        MediaList.Visibility = CatMedia.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PanelMacro.Visibility = CatMacro.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PanelProgram.Visibility = CatProgram.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        if (CatProgram.IsChecked == true) _ = ShowProgramAsync();
        var info = CatDefault.IsChecked == true || CatNone.IsChecked == true || CatMenu.IsChecked == true;
        PanelInfo.Visibility = info ? Visibility.Visible : Visibility.Collapsed;
        if (CatDefault.IsChecked == true && _sel >= 0)
            PanelInfo.Text = "Setzt die Taste auf ihre Werksbelegung zurück: " + R98ProLayout.DefaultFor(_layer)[_sel].Describe(MacroName);
        else if (CatNone.IsChecked == true)
            PanelInfo.Text = "Die Taste macht danach nichts mehr.";
        else if (CatMenu.IsChecked == true)
            PanelInfo.Text = "Öffnet das kleine Menü von RK98 Studio am Mauszeiger. Was darin steht, legst du auf der Seite „Knopf-Menü“ fest. " +
                             "Dafür muss RK98 Studio laufen (im Infobereich reicht).";
        if (CatKey.IsChecked != true) StopCapture();
    }

    private void OnEditorChanged(object sender, RoutedEventArgs e)
    {
        if (!_loading && IsLoaded) UpdateApplyPreview();
    }

    private void OnKeySearch(object sender, TextChangedEventArgs e)
    {
        var q = KeySearch.Text.Trim();
        _keyView.Filter = q.Length == 0
            ? null
            : o => o is KeyItem k && (k.Label.Contains(q, StringComparison.CurrentCultureIgnoreCase) ||
                                      k.Group.Contains(q, StringComparison.CurrentCultureIgnoreCase));
    }

    /// <summary>Baut die Funktion aus dem Editor. null = unvollstaendig.</summary>
    private KeyAction? BuildAction()
    {
        if (_sel < 0) return null;
        if (CatNone.IsChecked == true) return KeyAction.None;
        if (CatMenu.IsChecked == true) return KeyAction.OpenKnobMenu;
        if (CatProgram.IsChecked == true) return ProgramSlot() is { } slot ? LaunchKeys.Trigger(slot) : null;
        if (CatDefault.IsChecked == true) return R98ProLayout.DefaultFor(_layer)[_sel];
        if (CatMedia.IsChecked == true)
            return MediaList.SelectedItem is ConsumerKey ck ? KeyAction.Consumer(ck.Usage) : null;
        if (CatMacro.IsChecked == true)
        {
            if (MacroCombo.SelectedIndex < 0) return null;
            var mode = ModeHeld.IsChecked == true ? MacroRepeatMode.WhileHeld
                : ModeToggle.IsChecked == true ? MacroRepeatMode.UntilPressedAgain
                : MacroRepeatMode.Count;
            if (!int.TryParse(MacroCount.Text, out var n) || n is < 1 or > 255)
            {
                if (mode == MacroRepeatMode.Count) return null;
                n = 1;
            }
            return KeyAction.Macro(MacroCombo.SelectedIndex, mode, n);
        }

        var mods = KeyModifiers.None;
        foreach (CheckBox cb in ModPanel.Children)
            if (cb.IsChecked == true) mods |= (KeyModifiers)byte.Parse((string)cb.Tag);
        if (KeyList.SelectedItem is KeyItem k)
        {
            if (k.Usage is >= ModifierUsageFirst and <= ModifierUsageLast)
                return KeyAction.Modifier(mods | (KeyModifiers)(1 << (k.Usage - ModifierUsageFirst)));
            return KeyAction.Key(k.Usage, mods);
        }
        return mods != KeyModifiers.None ? KeyAction.Modifier(mods) : null;
    }

    private void UpdateApplyPreview()
    {
        var a = BuildAction();
        ApplyBtn.IsEnabled = a != null && _sel >= 0 && (a != _maps[_layer][_sel] || ProgramChanged(a.Value));
        ApplyPreview.Text = a == null
            ? CatProgram.IsChecked == true && _program != null ? "Alle 12 Programmtasten sind schon vergeben." : "Bitte eine Funktion wählen."
            : "Neu: " + (CatProgram.IsChecked == true && _program != null ? "Startet " + _program.DisplayLabel : Describe(a.Value));
    }

    // ---------- Programmtasten ----------

    /// <summary>Platz fuer das gewaehlte Programm auf der ausgewaehlten Taste; null = keins gewaehlt oder alles voll.</summary>
    private int? ProgramSlot() => _program == null || _sel < 0 ? null
        : LaunchKeys.ChooseSlot(_program.Arg, App.ProgramKeys.Programs, _maps, _layer, _sel);

    /// <summary>Gleiche Taste, aber anderes Programm: Dann muss nichts in die Tastatur, nur in die App.</summary>
    private bool ProgramChanged(KeyAction a) =>
        CatProgram.IsChecked == true && _program != null && App.ProgramKeys.ProgramOf(a) != _program;

    /// <summary>Pruefmodus: Programm-Ansicht fuer eine Taste zeigen, ohne etwas zu schreiben.</summary>
    internal void ShowProgramForTest(int index, MenuItemConfig program)
    {
        Select(index);
        CatProgram.IsChecked = true;
        _program = program;
        ShowCategory();
        UpdateApplyPreview();
    }

    private void OnPickProgram(object sender, RoutedEventArgs e)
    {
        if (ProgramPickerWindow.Pick(Main) is not { } p) return;
        _program = p;
        _ = ShowProgramAsync();
        UpdateApplyPreview();
    }

    private async Task ShowProgramAsync()
    {
        var p = _program;
        ProgramName.Text = p?.DisplayLabel ?? "Noch nichts gewählt";
        ProgramPath.Text = p == null ? "" : MenuItemConfig.IsAppsFolder(p.Arg) ? "Programm aus dem Startmenü" : p.Arg;
        ProgramImage.Source = null;
        ProgramGlyph.Text = p == null ? "\uE8E5" : MenuActions.Icon(p);
        var blocked = LaunchKeys.SlotOf(_sel >= 0 ? _maps[_layer][_sel] : default) is { } s && App.ProgramKeys.Blocked.Contains(s);
        ProgramWarn.Text = blocked ? "Ein anderes Programm belegt das Tastenkürzel dieser Programmtaste, deshalb startet sie gerade nichts." : "";
        ProgramWarn.Visibility = blocked ? Visibility.Visible : Visibility.Collapsed;
        if (p == null) return;
        var img = await ShellIcons.GetAsync(p.Arg);
        if (_program != p) return;
        ProgramImage.Source = img;
        ProgramGlyph.Text = img != null ? "" : MenuActions.Icon(p);
    }

    private async void OnApply(object sender, RoutedEventArgs e)
    {
        if (BuildAction() is not { } action || _sel < 0) return;
        var index = _sel;
        var layer = _layer;
        if (layer == 0 && index == R98ProLayout.FnKey && action.Kind != KeyActionType.Fn)
        {
            var r = MessageBox.Show(Main,
                "Das ist die Fn-Taste. Ohne sie erreichst du die Fn-Ebene (Medien, Licht-Tasten …) nicht mehr.\n\n" +
                "Du kannst sie hier jederzeit zurücksetzen. Trotzdem ändern?",
                "Fn-Taste ändern", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (r != MessageBoxResult.Yes) return;
        }

        ApplyBtn.IsEnabled = false;
        if (CatProgram.IsChecked == true && _program != null && LaunchKeys.SlotOf(action) is { } slot)
        {
            // Der Platz gehoert nur dieser Taste oder demselben Programm, darf also schon vorher gesetzt werden
            App.ProgramKeys.Assign(slot, _program);
            if (action == _maps[layer][index])
            {
                Main.ShowToast($"{R98ProLayout.LabelOf(index)}: {Describe(action)}", MainWindow.ToastKind.Success);
                Refresh();
                Select(index);
                return;
            }
        }
        KeyAction[]? updated = null;
        var ok = await Main.RunDevice(async () => updated = await App.Keyboard.RunAsync(kb =>
        {
            // Lesen-Aendern-Schreiben, damit Aenderungen von anderswo nicht verloren gehen
            var map = kb.ReadKeymap(layer);
            map[index] = action;
            kb.WriteKeymap(layer, map);
            return map;
        }), $"{R98ProLayout.LabelOf(index)}: {Describe(action)}");
        if (ok && updated != null) _maps[layer] = updated;
        if (ok) _ = App.KnobMenu.RefreshFromDeviceAsync();
        Refresh();
        if (_sel >= 0) Select(_sel);
    }

    private async void OnResetLayer(object sender, RoutedEventArgs e)
    {
        var layer = _layer;
        var name = layer == 0 ? "Standard-Ebene" : "Fn-Ebene";
        var r = MessageBox.Show(Main, $"Alle Tasten der {name} auf die Werksbelegung zurücksetzen?\n\nMakros selbst bleiben erhalten.",
            "Werkseinstellung", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (r != MessageBoxResult.Yes) return;
        var def = R98ProLayout.DefaultFor(layer);
        var ok = await Main.RunDevice(() => App.Keyboard.RunAsync(kb => kb.WriteKeymap(layer, def)), $"{name} zurückgesetzt.");
        if (ok)
        {
            _maps[layer] = def;
            _ = App.KnobMenu.RefreshFromDeviceAsync();
        }
        Refresh();
        if (_sel >= 0) Select(_sel);
    }

    // ---------- Tasten der echten Tastatur ----------

    private void OnCapture(object sender, RoutedEventArgs e)
    {
        if (CaptureBtn.IsChecked == true)
        {
            _capturing = true;
            _captureOtherKey = false;
            _heldModifiers.Clear();
            CaptureBtn.Content = "Warte auf Taste …";
        }
        else StopCapture();
    }

    private void StopCapture()
    {
        _capturing = false;
        CaptureBtn.IsChecked = false;
        CaptureBtn.Content = "Taste drücken …";
    }

    private void OnHookKey(HookKeyEvent e)
    {
        if (!IsVisible || Window.GetWindow(this) is not { IsActive: true }) return;
        var hid = HidKeys.FromScanCode(e.ScanCode, e.Extended);
        if (hid == null) return;
        var isMod = hid.Usage is >= ModifierUsageFirst and <= ModifierUsageLast;

        if (_capturing)
        {
            if (e.Down)
            {
                if (isMod)
                {
                    _heldModifiers.Add(hid.Usage);
                    return;
                }
                // Taste mit gehaltenen Modifiern: Kombination
                _captureOtherKey = true;
                _loading = true;
                var mods = _heldModifiers.Aggregate(KeyModifiers.None, (m, u) => m | (KeyModifiers)(1 << (u - ModifierUsageFirst)));
                SetModifierBoxes(mods);
                SelectKeyItem(hid.Usage);
                _loading = false;
                StopCapture();
                UpdateApplyPreview();
            }
            else if (isMod && _heldModifiers.Contains(hid.Usage) && !_captureOtherKey)
            {
                // nur ein Modifier gedrueckt und losgelassen: der Modifier selbst ist die Taste
                _loading = true;
                foreach (CheckBox cb in ModPanel.Children) cb.IsChecked = false;
                SelectKeyItem(hid.Usage);
                _loading = false;
                StopCapture();
                UpdateApplyPreview();
            }
            return;
        }

        // Beim Tippen in ein Textfeld keine Taste auswaehlen
        if (!e.Down || Keyboard.FocusedElement is TextBox) return;
        // Physische Taste finden: zuerst ueber die aktuelle Belegung, sonst ueber die Werksbelegung
        var map = _maps[0];
        var idx = Enumerable.Range(0, R98ProLayout.SlotCount)
            .Where(i => map[i].Kind == KeyActionType.Keyboard && map[i].A == 0 && map[i].Usage == hid.Usage && R98ProLayout.Get(i) != null)
            .Cast<int?>().FirstOrDefault();
        if (isMod)
        {
            var bit = (KeyModifiers)(1 << (hid.Usage - ModifierUsageFirst));
            idx = Enumerable.Range(0, R98ProLayout.SlotCount)
                .Where(i => map[i].Kind == KeyActionType.Keyboard && map[i].Usage == 0 && map[i].Modifiers == bit)
                .Cast<int?>().FirstOrDefault();
        }
        idx ??= R98ProLayout.IndexFromScanCode(e.ScanCode, e.Extended);
        if (idx != null) Select(idx.Value);
    }
}
