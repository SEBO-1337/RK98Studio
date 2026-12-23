using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using RK98Studio.App.Pages;
using RK98Studio.Core.Protocol;

namespace RK98Studio.App;

/// <summary>Gemeinsame Schnittstelle der Seiten.</summary>
public interface IPage
{
    /// <summary>Seite wird angezeigt.</summary>
    void OnShown();

    /// <summary>Seite wird verlassen.</summary>
    void OnHidden();

    /// <summary>Tastatur wurde (neu) verbunden – Daten neu laden.</summary>
    void OnConnected();

    /// <summary>Ist die Seite ohne verbundene Tastatur sinnlos?</summary>
    bool NeedsDevice { get; }
}

public partial class MainWindow : Window
{
    private readonly Dictionary<RadioButton, Func<UserControl>> _factories;
    private readonly Dictionary<RadioButton, UserControl> _pages = [];
    private readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromSeconds(3.5) };
    private readonly DispatcherTimer _rkTimer = new() { Interval = TimeSpan.FromSeconds(3) };
    private IPage? _current;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint hwnd, int attr, ref int value, int size);

    public MainWindow()
    {
        InitializeComponent();
        _factories = new()
        {
            [NavLighting] = () => new LightingPage(),
            [NavKeymap] = () => new KeymapPage(),
            [NavMacros] = () => new MacroPage(),
            [NavLive] = () => new LivePage(),
            [NavKnob] = () => new KnobMenuPage(),
            [NavSettings] = () => new SettingsPage(),
        };
        _toastTimer.Tick += (_, _) =>
        {
            _toastTimer.Stop();
            Toast.Visibility = Visibility.Collapsed;
        };
        _rkTimer.Tick += (_, _) => UpdateRkWarning();
        _rkTimer.Start();
        // nach Ausblenden in den Infobereich und erneutem Oeffnen die Seite wieder aktivieren
        IsVisibleChanged += (_, e) =>
        {
            if (e.NewValue is true && IsLoaded) _current?.OnShown();
        };

        App.Keyboard.ConnectionChanged += () => Dispatcher.BeginInvoke(UpdateStatus);
        App.Keyboard.Connected += () => Dispatcher.BeginInvoke(() =>
        {
            foreach (var p in _pages.Values.OfType<IPage>()) p.OnConnected();
        });

        SourceInitialized += (_, _) =>
        {
            // dunkle Titelleiste
            var on = 1;
            DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, 20, ref on, sizeof(int));
        };
        Loaded += (_, _) =>
        {
            ShowPage(NavLighting);
            UpdateStatus();
            UpdateRkWarning();
        };
    }

    private void OnNav(object sender, RoutedEventArgs e)
    {
        if (IsLoaded && sender is RadioButton rb) ShowPage(rb);
    }

    /// <summary>Pruefmodus: die gerade angezeigte Seite.</summary>
    internal UserControl? CurrentPage => _pages.Values.FirstOrDefault(p => p.IsVisible);

    public void Navigate(string page)
    {
        var rb = page switch
        {
            "keymap" => NavKeymap,
            "macros" => NavMacros,
            "live" => NavLive,
            "knob" => NavKnob,
            "settings" => NavSettings,
            _ => NavLighting,
        };
        rb.IsChecked = true;
    }

    private void ShowPage(RadioButton rb)
    {
        _current?.OnHidden();
        if (!_pages.TryGetValue(rb, out var page))
        {
            page = _factories[rb]();
            _pages[rb] = page;
            if (App.Keyboard.IsConnected) (page as IPage)?.OnConnected();
        }
        PageHost.Content = page;
        _current = page as IPage;
        _current?.OnShown();
        UpdateOffline();
    }

    private void UpdateOffline()
    {
        var show = _current is { NeedsDevice: true } && !App.Keyboard.IsConnected;
        Offline.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (!show) return;
        var rk = App.Keyboard.Status.Contains("RK-Software");
        OfflineTitle.Text = rk ? "Die RK-Software läuft noch" : "Tastatur nicht verbunden";
        OfflineText.Text = rk
            ? "Beide Programme sprechen über denselben Kanal mit der Tastatur. Beende die RK-Software (oben oder über ihr Symbol im Infobereich) – RK98 Studio verbindet sich dann automatisch."
            : "Schließe die R98Pro per USB-Kabel an. Im Funk- oder Bluetooth-Modus kann RK98 Studio sie noch nicht einstellen.\n\n" + App.Keyboard.Status;
    }

    /// <summary>Alle geoeffneten Seiten lesen ihre Daten neu aus der Tastatur.</summary>
    public void ReloadAll()
    {
        foreach (var p in _pages.Values.OfType<IPage>()) p.OnConnected();
        _ = App.KnobMenu.RefreshFromDeviceAsync();
    }

    private void UpdateStatus()
    {
        var ok = App.Keyboard.IsConnected;
        StatusDot.Fill = (Brush)FindResource(ok ? "OkBrush" : "WarnBrush");
        StatusTitle.Text = ok ? "Verbunden" : "Nicht verbunden";
        StatusDetail.Text = ok ? "USB · 258A:0215" : App.Keyboard.Status;
        UpdateOffline();
    }

    private void UpdateRkWarning() =>
        RkWarning.Visibility = KeyboardService.IsRkSoftwareRunning() ? Visibility.Visible : Visibility.Collapsed;

    private void OnStopRk(object sender, RoutedEventArgs e)
    {
        var ok = KeyboardService.TryStopRkSoftware(out var msg);
        ShowToast(msg, ok ? ToastKind.Success : ToastKind.Error);
        UpdateRkWarning();
    }

    public enum ToastKind { Info, Success, Error }

    public void ShowToast(string text, ToastKind kind = ToastKind.Success)
    {
        ToastText.Text = text;
        ToastIcon.Text = kind switch { ToastKind.Success => "\uE73E", ToastKind.Error => "\uE783", _ => "\uE946" };
        ToastIcon.Foreground = (Brush)FindResource(kind switch
        {
            ToastKind.Success => "OkBrush",
            ToastKind.Error => "ErrorBrush",
            _ => "AccentBrush",
        });
        Toast.Visibility = Visibility.Visible;
        _toastTimer.Stop();
        _toastTimer.Interval = TimeSpan.FromSeconds(kind == ToastKind.Error ? 7 : 3.5);
        _toastTimer.Start();
    }

    /// <summary>Fuehrt eine Geraeteaktion aus und meldet Erfolg/Fehler als Toast.</summary>
    public async Task<bool> RunDevice(Func<Task> action, string? success = null)
    {
        if (!App.Keyboard.IsConnected)
        {
            ShowToast("Die Tastatur ist nicht verbunden.", ToastKind.Error);
            return false;
        }
        try
        {
            await action();
            if (success != null) ShowToast(success);
            return true;
        }
        catch (Exception ex)
        {
            ShowToast(ex.Message, ToastKind.Error);
            return false;
        }
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        _current?.OnHidden();
        if (!((App)Application.Current).HandleWindowClosing())
        {
            e.Cancel = true;
            Hide();
        }
        base.OnClosing(e);
    }
}
