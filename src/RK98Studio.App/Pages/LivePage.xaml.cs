using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using RK98Studio.App.Controls;
using RK98Studio.App.Services;
using RK98Studio.Core.Live;
using RK98Studio.Core.Model;

namespace RK98Studio.App.Pages;

/// <summary>Live-Effekte starten, einstellen und in der Vorschau ansehen.</summary>
public partial class LivePage : UserControl, IPage
{
    private readonly DispatcherTimer _previewTimer = new() { Interval = TimeSpan.FromMilliseconds(66) };
    private Rgb[]? _lastFrame;
    private ILiveEffect _selected;
    private bool _loading;
    private bool _ready;

    private static readonly Dictionary<string, string> Notes = new()
    {
        ["Fire"] = "Flames rise from the space bar. Every key flickers on its own.",
        ["Rainbow wave"] = "A flowing rainbow across the whole keyboard – smoother than the built-in one.",
        ["Typing ripples"] = "Every key press sends a ripple across the keyboard. For this the app listens to key presses (only the position, nothing is stored).",
        ["Music"] = "Spectrum display of whatever the PC is playing. Low notes on the left, high notes on the right.",
        ["CPU load"] = "The number row shows the processor load as a bar, from green to red.",
    };

    private AppSettings S => App.Settings;

    public LivePage()
    {
        InitializeComponent();
        _selected = App.LiveCtl.Find(S.LastLiveEffect) ?? App.LiveCtl.Effects[0];
        foreach (var fx in App.LiveCtl.Effects)
        {
            var rb = new RadioButton
            {
                Style = (Style)FindResource("ChoiceTile"),
                GroupName = "Live",
                Content = fx.Name,
                Tag = fx,
                IsChecked = fx == _selected,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Margin = new Thickness(0, 0, 6, 6),
                Padding = new Thickness(10, 7, 10, 7),
            };
            rb.Checked += (_, _) =>
            {
                _selected = fx;
                ShowOptions();
                // Laeuft gerade ein Effekt, direkt umschalten
                if (App.LiveCtl.Current != null && !App.LiveCtl.IsPreviewing) App.LiveCtl.Start(fx);
            };
            EffectTiles.Children.Add(rb);
        }
        _loading = true;
        Bright.Value = S.LiveBrightness;
        _loading = false;
        BrightText.Text = $"{S.LiveBrightness:P0}";
        AutoStart.IsChecked = S.AutoStartLiveEffect != null;
        _previewTimer.Tick += (_, _) => UpdatePreview();
        App.LiveCtl.Changed += () => Dispatcher.BeginInvoke(UpdateRunState);
        App.Keyboard.Live.FrameRendered += f => _lastFrame = f;
        App.Keyboard.Live.SendFailed += ex => Dispatcher.BeginInvoke(() =>
            PreviewState.Text = "Sending failed: " + ex.Message);
        ShowOptions();
        UpdateRunState();
        _ready = true;
    }

    public bool NeedsDevice => false;

    public void OnConnected() { }

    public void OnShown()
    {
        _previewTimer.Start();
        UpdateRunState();
    }

    public void OnHidden() => _previewTimer.Stop();

    private bool Running => App.LiveCtl.Current != null && !App.LiveCtl.IsPreviewing;

    private void UpdateRunState()
    {
        StartStop.Content = Running ? $"Stop “{App.LiveCtl.Current!.Name}”" : $"Start “{_selected.Name}”";
        PreviewState.Text = Running
            ? App.Keyboard.IsConnected ? "Live on the keyboard" : "Keyboard not connected"
            : "Stopped – the keyboard shows its own effect";
        if (!Running) Kb.Colors = null;
        foreach (RadioButton rb in EffectTiles.Children)
            if (rb.Tag == App.LiveCtl.Current) rb.IsChecked = true;
        UpdateError();
    }

    private void UpdatePreview()
    {
        if (!Running || _lastFrame == null) return;
        Kb.Colors = _lastFrame;
        UpdateError();
    }

    private void UpdateError()
    {
        var err = _selected is AudioSpectrumEffect a ? a.Error : null;
        FxError.Text = err ?? "";
        FxError.Visibility = err != null ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnStartStop(object sender, RoutedEventArgs e)
    {
        if (Running)
        {
            App.LiveCtl.Stop();
            // Die Tastatur haelt das letzte Live-Bild noch ca. 6 s, dann kehrt sie selbst zum Effekt zurueck
            if (App.Keyboard.IsConnected)
                ((MainWindow)Window.GetWindow(this)!).ShowToast("Stopped – the keyboard returns to its own effect in a few seconds.",
                    MainWindow.ToastKind.Info);
        }
        else
        {
            if (!App.Keyboard.IsConnected)
                ((MainWindow)Window.GetWindow(this)!).ShowToast("The keyboard is not connected – the effect starts as soon as it is.",
                    MainWindow.ToastKind.Info);
            App.LiveCtl.Start(_selected);
        }
        if (AutoStart.IsChecked == true) SaveAutoStart();
    }

    private void OnBright(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        // Der Slider meldet schon beim Aufbau eine Aenderung (Minimum > 0) – die nicht speichern
        if (_loading || !_ready) return;
        S.LiveBrightness = Bright.Value;
        App.Keyboard.Live.Brightness = Bright.Value;
        BrightText.Text = $"{Bright.Value:P0}";
        S.Save();
    }

    private void OnAutoStart(object sender, RoutedEventArgs e) => SaveAutoStart();

    private void SaveAutoStart()
    {
        S.AutoStartLiveEffect = AutoStart.IsChecked == true ? (App.LiveCtl.Current?.Name ?? _selected.Name) : null;
        S.Save();
    }

    // ---------- Optionen je Effekt ----------

    private void ShowOptions()
    {
        FxTitle.Text = _selected.Name;
        FxNote.Text = Notes.GetValueOrDefault(_selected.Name, "");
        FxOptions.Children.Clear();
        switch (_selected)
        {
            case FireEffect:
                AddChoice("Colors", [("Fire", "Fire"), ("Ice", "Ice"), ("Toxic", "Toxic"), ("Plasma", "Plasma")], S.FirePalette,
                    v => S.FirePalette = v);
                AddSlider("Flame height", 0.2, 1, S.FireIntensity, v => S.FireIntensity = v, "P0");
                AddSlider("Speed", 4, 30, S.FireSpeed, v => S.FireSpeed = v, "0");
                break;
            case RainbowWaveEffect:
                AddSlider("Speed", 0.05, 1.5, S.WaveSpeed, v => S.WaveSpeed = v, "0.00");
                AddSlider("Rainbow width", 0.3, 3, S.WaveSpread, v => S.WaveSpread = v, "0.0");
                AddCheck("Reverse direction", S.WaveReverse, v => S.WaveReverse = v);
                AddCheck("Diagonal", S.WaveDiagonal, v => S.WaveDiagonal = v);
                break;
            case ReactiveEffect:
                AddCheck("Rainbow colors", S.ReactiveRainbow, v => S.ReactiveRainbow = v);
                AddColors(
                    ("Single ripple color", S.ReactiveColor, v => S.ReactiveColor = v),
                    ("Background", S.ReactiveBackground, v => S.ReactiveBackground = v));
                AddSlider("Afterglow", 0.3, 2.5, S.ReactiveLifetime, v => S.ReactiveLifetime = v, "0.0 s");
                break;
            case AudioSpectrumEffect:
                AddSlider("Sensitivity", 0.3, 3, S.AudioSensitivity, v => S.AudioSensitivity = v, "0.0×");
                AddCheck("Rainbow colors instead of level colors", S.AudioRainbow, v => S.AudioRainbow = v);
                break;
            case CpuLoadEffect:
                AddNote("No settings.");
                break;
        }
        UpdateRunState();
    }

    private void Changed()
    {
        App.LiveCtl.ApplySettings();
        S.Save();
    }

    private void AddNote(string text) => FxOptions.Children.Add(new TextBlock { Text = text, Style = (Style)FindResource("Hint") });

    private void AddSlider(string label, double min, double max, double value, Action<double> set, string format)
    {
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 2) };
        var valueText = new TextBlock { Style = (Style)FindResource("Hint"), HorizontalAlignment = HorizontalAlignment.Right };
        DockPanel.SetDock(valueText, Dock.Right);
        head.Children.Add(valueText);
        head.Children.Add(new TextBlock { Text = label, Foreground = (Brush)FindResource("TextBrush") });
        var slider = new Slider { Minimum = min, Maximum = max, Value = value, Margin = new Thickness(0, 0, 0, 14) };
        // Zahlenformat mit Einheit, z. B. "0.0 s" oder "P0"
        string Fmt(double v) => v.ToString(format);
        valueText.Text = Fmt(value);
        slider.ValueChanged += (_, e) =>
        {
            set(e.NewValue);
            valueText.Text = Fmt(e.NewValue);
            Changed();
        };
        FxOptions.Children.Add(head);
        FxOptions.Children.Add(slider);
    }

    private void AddCheck(string label, bool value, Action<bool> set)
    {
        var cb = new CheckBox { Content = label, IsChecked = value, Margin = new Thickness(0, 0, 0, 10) };
        cb.Click += (_, _) =>
        {
            set(cb.IsChecked == true);
            Changed();
        };
        FxOptions.Children.Add(cb);
    }

    private void AddChoice(string label, (string Value, string Text)[] options, string current, Action<string> set)
    {
        FxOptions.Children.Add(new TextBlock { Text = label, Foreground = (Brush)FindResource("TextBrush"), Margin = new Thickness(0, 0, 0, 6) });
        var wrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        foreach (var (value, text) in options)
        {
            var rb = new RadioButton
            {
                Style = (Style)FindResource("ChoiceTile"),
                GroupName = "opt_" + label,
                Content = text,
                IsChecked = value == current,
            };
            rb.Checked += (_, _) =>
            {
                set(value);
                Changed();
            };
            wrap.Children.Add(rb);
        }
        FxOptions.Children.Add(wrap);
    }

    /// <summary>Farbwaehler nebeneinander, damit alle ohne Scrollen erreichbar sind.</summary>
    private void AddColors(params (string Label, string Hex, Action<string> Set)[] colors)
    {
        const double Gap = 24;
        var grid = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        foreach (var (label, hex, set) in colors)
        {
            var column = grid.ColumnDefinitions.Count;
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            var picker = new ColorPicker { FieldHeight = 110 };
            picker.AddSwatches(new Rgb(0, 10, 25), Rgb.Black);
            if (Rgb.TryParseHex(hex, out var start)) picker.Color = start;
            picker.ColorPicked += c =>
            {
                set(c.Hex);
                App.LiveCtl.ApplySettings();
                // Beim Ziehen wirkt die Farbe sofort, gespeichert wird erst beim Loslassen
                if (!picker.IsDragging) S.Save();
            };
            picker.LostMouseCapture += (_, _) => S.Save();
            var box = new StackPanel { Margin = new Thickness(column == 0 ? 0 : Gap / 2, 0, column == colors.Length - 1 ? 0 : Gap / 2, 0) };
            box.Children.Add(new TextBlock
            {
                Text = label,
                ToolTip = label,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Foreground = (Brush)FindResource("TextBrush"),
                Margin = new Thickness(0, 0, 0, 6),
            });
            box.Children.Add(picker);
            Grid.SetColumn(box, column);
            grid.Children.Add(box);
        }
        FxOptions.Children.Add(grid);
    }

    /// <summary>Entwicklerhilfe fuer --render: Effekt auswaehlen, ohne ihn zu starten.</summary>
    internal void SelectForTest(string name)
    {
        foreach (RadioButton rb in EffectTiles.Children)
            if ((rb.Tag as ILiveEffect)?.Name == name) rb.IsChecked = true;
    }
}
