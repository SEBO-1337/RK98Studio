using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using RK98Studio.App.Controls;
using RK98Studio.Core.Layout;
using RK98Studio.Core.Model;

namespace RK98Studio.App.Pages;

/// <summary>Eingebaute Lichteffekte und Editor fuer eigene Farben pro Taste.</summary>
public partial class LightingPage : UserControl, IPage
{
    // Schreibzugriffe gehen in den Flash der Tastatur: erst schreiben, wenn der Nutzer kurz innehaelt.
    private static readonly TimeSpan WriteDelay = TimeSpan.FromMilliseconds(450);

    private readonly DispatcherTimer _settingsTimer = new() { Interval = WriteDelay };
    private readonly DispatcherTimer _colorTimer = new() { Interval = WriteDelay };
    private LightingSettings? _settings;
    private EffectColors? _effectColors;
    private Rgb[] _custom = new Rgb[R98ProLayout.SlotCount];
    private Rgb[] _savedCustom = new Rgb[R98ProLayout.SlotCount];
    private Rgb _brush = new(255, 0, 0);
    private bool _loading;
    private bool _dirtyCustom;

    private MainWindow Main => (MainWindow)Window.GetWindow(this)!;
    private HardwareEffect? Selected => EffectList.SelectedItem as HardwareEffect;

    public LightingPage()
    {
        InitializeComponent();
        EffectList.ItemsSource = HardwareEffects.All;
        EffectPicker.ColorPicked += SetEffectColor;
        PaintPicker.Color = _brush;
        PaintPicker.ColorPicked += c => _brush = c;
        _settingsTimer.Tick += async (_, _) => await FlushSettings();
        _colorTimer.Tick += async (_, _) =>
        {
            // Solange noch gezogen wird, nicht in den Flash schreiben; der Timer laeuft weiter
            if (!EffectPicker.IsDragging) await FlushColor();
        };
        Kb.KeyPainted += OnKeyPainted;
        IsEnabled = false;
    }

    // ---------- Laden ----------

    public bool NeedsDevice => true;

    public void OnConnected() => _ = Load();

    public void OnShown()
    {
        if (App.Keyboard.IsConnected && _settings != null && !_dirtyCustom) _ = Load(onlySettings: true);
    }

    public void OnHidden()
    {
        _ = FlushSettings();
        _ = FlushColor();
        App.LiveCtl.EndPreview();
    }

    private async Task Load(bool onlySettings = false)
    {
        try
        {
            var (s, c, custom) = await App.Keyboard.RunAsync(kb => (
                kb.ReadSettings(),
                onlySettings && _effectColors != null ? _effectColors : kb.ReadEffectColors(),
                onlySettings ? null : kb.ReadCustomColors()));
            _settings = s;
            _effectColors = c;
            if (custom != null)
            {
                _custom = custom;
                _savedCustom = (Rgb[])custom.Clone();
                _dirtyCustom = false;
            }
            IsEnabled = true;
            _loading = true;
            EffectList.SelectedItem = HardwareEffects.Get(s.ActiveEffect) ?? HardwareEffects.All[0];
            _loading = false;
            ShowEffect();
        }
        catch (Exception ex)
        {
            if (IsLoaded) Main.ShowToast("Beleuchtung konnte nicht gelesen werden: " + ex.Message, MainWindow.ToastKind.Error);
        }
    }

    // ---------- Effektwahl ----------

    private async void OnEffectSelected(object sender, SelectionChangedEventArgs e)
    {
        if (Selected is not { } fx || _settings == null) return;
        ShowEffect();
        if (_loading || _settings.ActiveEffect == fx.Id) return;
        await FlushSettings();
        _settings.ActiveEffect = fx.Id;
        await Main.RunDevice(() => App.Keyboard.UpdateSettingsAsync(s => s.ActiveEffect = fx.Id));
    }

    private void ShowEffect()
    {
        if (Selected is not { } fx || _settings == null) return;
        var custom = fx.Id == HardwareEffects.CustomId;
        EffectPanel.Visibility = custom ? Visibility.Collapsed : Visibility.Visible;
        PaintPanel.Visibility = custom ? Visibility.Visible : Visibility.Collapsed;
        Kb.PaintMode = custom;
        Kb.Cursor = custom ? Cursors.Pen : Cursors.Arrow;
        PreviewHint.Text = custom ? "Klicken oder ziehen zum Malen" : "Vereinfachte Vorschau";

        if (custom)
        {
            Kb.Colors = _custom;
            UnsavedHint.Visibility = _dirtyCustom ? Visibility.Visible : Visibility.Collapsed;
            return;
        }

        App.LiveCtl.EndPreview();
        _loading = true;
        EffectTitle.Text = fx.Name;
        EffectNote.Text = fx.Id == HardwareEffects.OffId
            ? "Die Beleuchtung ist ausgeschaltet."
            : $"In der RK-Software: {fx.RkName}." + (App.LiveCtl.Current != null && !App.LiveCtl.IsPreviewing
                ? $" Gerade läuft der Live-Effekt „{App.LiveCtl.Current.Name}“ und überdeckt diesen Effekt."
                : "");
        BrightnessBox.Visibility = fx.HasBrightness ? Visibility.Visible : Visibility.Collapsed;
        SpeedBox.Visibility = fx.HasSpeed ? Visibility.Visible : Visibility.Collapsed;
        ColorBox.Visibility = ColorMix.Visibility = fx.HasColor ? Visibility.Visible : Visibility.Collapsed;
        ColorColumn.Width = fx.HasColor ? new GridLength(3, GridUnitType.Star) : new GridLength(0);
        Brightness.Value = _settings.GetBrightnessLevel(fx.Id);
        Speed.Value = _settings.GetSpeed(fx.Id);
        ColorMix.IsChecked = _settings.GetColorMix(fx.Id);
        EffectPicker.IsEnabled = ColorMix.IsChecked != true;
        EffectPicker.Opacity = ColorMix.IsChecked == true ? 0.4 : 1;
        EffectPicker.Color = _effectColors?.GetColor(fx.Id) ?? Rgb.White;
        _loading = false;
        UpdateValueLabels();
        UpdatePreview();
    }

    private void UpdateValueLabels()
    {
        BrightnessValue.Text = Brightness.Value == 0 ? "aus" : $"Stufe {Brightness.Value:0} von 4";
        SpeedValue.Text = $"Stufe {Speed.Value:0} von 4";
    }

    /// <summary>Grobe Vorschau des Hardware-Effekts in der Tastaturgrafik.</summary>
    private void UpdatePreview()
    {
        if (Selected is not { } fx || _settings == null || fx.Id == HardwareEffects.CustomId) return;
        if (fx.Id == HardwareEffects.OffId)
        {
            Kb.Colors = null;
            return;
        }
        var level = fx.HasBrightness ? (int)Brightness.Value : 4;
        var f = level == 0 ? 0 : 0.35 + 0.65 * level / 4.0;
        var mix = !fx.HasColor || ColorMix.IsChecked == true;
        var fixedColor = _effectColors?.GetColor(fx.Id) ?? Rgb.White;
        var leds = new Rgb[R98ProLayout.SlotCount];
        foreach (var k in R98ProLayout.Keys)
        {
            var c = mix ? Rgb.FromHsv(k.CenterX / R98ProLayout.Width * 300, 1, 1) : fixedColor;
            leds[k.Index] = c.Scale(f);
        }
        Kb.Colors = leds;
    }

    // ---------- Helligkeit, Tempo, Farbmix ----------

    private void OnBrightness(object sender, RoutedPropertyChangedEventArgs<double> e) => SettingsChanged();
    private void OnSpeed(object sender, RoutedPropertyChangedEventArgs<double> e) => SettingsChanged();

    private void OnColorMix(object sender, RoutedEventArgs e)
    {
        EffectPicker.IsEnabled = ColorMix.IsChecked != true;
        EffectPicker.Opacity = ColorMix.IsChecked == true ? 0.4 : 1;
        SettingsChanged();
    }

    private void SettingsChanged()
    {
        if (!IsLoaded || BrightnessValue == null) return;
        UpdateValueLabels();
        if (_loading || Selected is not { } fx || _settings == null) return;
        _settings.SetBrightnessLevel(fx.Id, (int)Brightness.Value);
        _settings.SetSpeed(fx.Id, (int)Speed.Value);
        _settings.SetColorMix(fx.Id, ColorMix.IsChecked == true);
        UpdatePreview();
        _settingsTimer.Stop();
        _settingsTimer.Tag = fx.Id;
        _settingsTimer.Start();
    }

    private async Task FlushSettings()
    {
        if (!_settingsTimer.IsEnabled || _settings == null) return;
        _settingsTimer.Stop();
        var id = (byte)_settingsTimer.Tag;
        int bright = _settings.GetBrightnessLevel(id), speed = _settings.GetSpeed(id);
        var mix = _settings.GetColorMix(id);
        await Main.RunDevice(() => App.Keyboard.UpdateSettingsAsync(s =>
        {
            // Nur die Werte dieses Effekts aendern; der Rest des Blocks kommt frisch aus der Tastatur.
            s.SetBrightnessLevel(id, bright);
            s.SetSpeed(id, speed);
            s.SetColorMix(id, mix);
        }));
    }

    // ---------- Effektfarbe ----------

    private void SetEffectColor(Rgb c)
    {
        if (Selected is not { } fx || _effectColors == null) return;
        _effectColors.SetColor(fx.Id, c);
        UpdatePreview();
        _colorTimer.Stop();
        _colorTimer.Start();
    }

    private async Task FlushColor()
    {
        if (!_colorTimer.IsEnabled || _effectColors == null) return;
        _colorTimer.Stop();
        var colors = _effectColors;
        await Main.RunDevice(() => App.Keyboard.RunAsync(kb =>
        {
            // Lesen-Aendern-Schreiben: nur geaenderte Effektfarben uebernehmen
            var current = kb.ReadEffectColors();
            var changed = false;
            foreach (var fx in HardwareEffects.All.Where(x => x.HasColor))
            {
                if (current.GetColor(fx.Id) == colors.GetColor(fx.Id)) continue;
                current.SetColor(fx.Id, colors.GetColor(fx.Id));
                changed = true;
            }
            if (changed) kb.WriteEffectColors(current);
        }));
    }

    // ---------- Eigene Farben pro Taste ----------

    private void OnKeyPainted(int index)
    {
        if (!Kb.PaintMode) return;
        var targets = new List<int> { index };
        // Drehknopf: alle drei Plaetze gemeinsam faerben
        if (index is R98ProLayout.KnobPress or R98ProLayout.KnobLeft or R98ProLayout.KnobRight)
            targets = [R98ProLayout.KnobPress, R98ProLayout.KnobLeft, R98ProLayout.KnobRight];
        foreach (var i in targets) _custom[i] = _brush;
        CustomChanged();
    }

    private void OnFillAll(object sender, RoutedEventArgs e)
    {
        foreach (var k in R98ProLayout.Keys) _custom[k.Index] = _brush;
        CustomChanged();
    }

    private void OnClearAll(object sender, RoutedEventArgs e)
    {
        _custom = new Rgb[R98ProLayout.SlotCount];
        CustomChanged();
    }

    private void OnRainbowFill(object sender, RoutedEventArgs e)
    {
        foreach (var k in R98ProLayout.Keys) _custom[k.Index] = Rgb.FromHsv(k.CenterX / R98ProLayout.Width * 330, 1, 1);
        CustomChanged();
    }

    private void OnReloadCustom(object sender, RoutedEventArgs e)
    {
        _custom = (Rgb[])_savedCustom.Clone();
        _dirtyCustom = false;
        Kb.Colors = _custom;
        UnsavedHint.Visibility = Visibility.Collapsed;
        App.LiveCtl.EndPreview();
    }

    private void CustomChanged()
    {
        _dirtyCustom = !_custom.AsSpan().SequenceEqual(_savedCustom);
        Kb.Colors = (Rgb[])_custom.Clone();
        UnsavedHint.Visibility = _dirtyCustom ? Visibility.Visible : Visibility.Collapsed;
        // Live-Vorschau ueber die Tastatur (wird nicht gespeichert)
        if (App.Keyboard.IsConnected) App.LiveCtl.ShowPreview(_custom);
    }

    private async void OnSaveCustom(object sender, RoutedEventArgs e)
    {
        var colors = (Rgb[])_custom.Clone();
        SaveCustom.IsEnabled = false;
        var ok = await Main.RunDevice(() => App.Keyboard.RunAsync(kb =>
        {
            // Reihenfolge wie die RK-Software: erst den Modus „Eigene Farben“ aktivieren, dann die Farben schreiben
            var s = kb.ReadSettings();
            if (s.ActiveEffect != HardwareEffects.CustomId)
            {
                s.ActiveEffect = HardwareEffects.CustomId;
                kb.WriteSettings(s);
            }
            kb.WriteCustomColors(colors);
        }), "Eigene Farben gespeichert.");
        SaveCustom.IsEnabled = true;
        if (!ok) return;
        _savedCustom = colors;
        _dirtyCustom = false;
        UnsavedHint.Visibility = Visibility.Collapsed;
        if (_settings != null) _settings.ActiveEffect = HardwareEffects.CustomId;
        App.LiveCtl.EndPreview();
    }

    // ---------- Entwicklerhilfe ----------

    /// <summary>Zeigt einen Effekt mit Beispielwerten, ohne dass eine Tastatur verbunden ist (nur fuer --render).</summary>
    internal void ShowSampleForTest(byte effectId, Rgb color)
    {
        _settings = new LightingSettings(new byte[LightingSettings.Length]) { ActiveEffect = effectId };
        _settings.SetBrightnessLevel(effectId, 4);
        _effectColors = new EffectColors(new byte[EffectColors.Length]);
        _effectColors.SetColor(effectId, color);
        IsEnabled = true;
        EffectList.SelectedItem = HardwareEffects.Get(effectId);
        ShowEffect();
    }
}
