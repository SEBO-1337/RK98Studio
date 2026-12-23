using System.Windows;
using System.Windows.Threading;
using RK98Studio.App.Services;
using RK98Studio.Core.Layout;
using RK98Studio.Core.Model;
using RK98Studio.Core.Protocol;

namespace RK98Studio.App;

public partial class App : Application
{
    private const string InstanceName = "RK98Studio.SingleInstance";
    private Mutex? _mutex;
    private EventWaitHandle? _showSignal;
    private TrayIcon? _tray;
    private bool _exiting;
    private string? _renderDir;
    private bool _liveTest;
    private HotkeyService? _hotkeys;

    public static KeyboardService Keyboard { get; private set; } = null!;
    public static AppSettings Settings { get; private set; } = null!;
    public static KeyboardHook Hook { get; private set; } = null!;
    public static LiveController LiveCtl { get; private set; } = null!;
    public static KnobMenuController KnobMenu { get; private set; } = null!;
    public static ProgramKeyService ProgramKeys { get; private set; } = null!;
    public static MainWindow? MainWin => Current?.MainWindow as MainWindow;

    protected override void OnStartup(StartupEventArgs e)
    {
        // Entwicklerhilfe: ohne Tastatur und ohne Einstellungen, darf neben der laufenden App starten
        var offline = e.Args.Contains("--offline");
        var instance = offline ? InstanceName + ".Offline" : InstanceName;
        _mutex = new Mutex(true, instance, out var first);
        if (!first)
        {
            // Zweiter Start: das laufende Fenster nach vorn holen und beenden
            try { EventWaitHandle.OpenExisting(instance + ".Show").Set(); } catch { }
            Shutdown();
            return;
        }
        _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, instance + ".Show");
        new Thread(() =>
        {
            while (_showSignal.WaitOne())
                Dispatcher.Invoke(ShowMainWindow);
        }) { IsBackground = true }.Start();

        base.OnStartup(e);
        DispatcherUnhandledException += OnUnhandled;
        ApplySystemAccent();

        Settings = offline ? new AppSettings { ReadOnly = true, KnobMenuActive = e.Args.Contains("--menutest") } : AppSettings.Load();
        Hook = new KeyboardHook();
        Keyboard = new KeyboardService(connect: !offline);
        LiveCtl = new LiveController(Keyboard, Settings, Hook);
        _hotkeys = new HotkeyService();
        ProgramKeys = new ProgramKeyService(Settings, _hotkeys);
        KnobMenu = new KnobMenuController(Settings, Keyboard, LiveCtl, _hotkeys, ProgramKeys,
            triggerKey: offline && e.Args.Contains("--menutest") ? MenuTestTriggerKey : 0x7A);
        KnobMenu.PreloadIcons();

        _tray = new TrayIcon(LiveCtl.Effects.Select(x => x.Name));
        _tray.OpenRequested += ShowMainWindow;
        _tray.ExitRequested += ExitApp;
        _tray.LiveEffectRequested += name =>
        {
            var fx = LiveCtl.Find(name);
            if (fx == null) LiveCtl.Stop();
            else LiveCtl.Start(fx);
        };
        _tray.HardwareEffectRequested += async id =>
        {
            try { await SetHardwareEffectAsync(id); }
            catch (Exception ex) { _tray.ShowBalloon("RK98 Studio", ex.Message); }
        };
        KnobMenu.Failed += msg => _tray?.ShowBalloon("Knob menu", msg);
        ProgramKeys.Failed += msg => _tray?.ShowBalloon("Program key", msg);
        LiveCtl.Changed += () => Dispatcher.BeginInvoke(() => _tray?.SetLiveChecked(LiveCtl.IsPreviewing ? null : LiveCtl.Current?.Name));
        Keyboard.ConnectionChanged += () => Dispatcher.BeginInvoke(() => _tray?.SetStatus("RK98 Studio – " + Keyboard.Status));

        var win = new MainWindow();
        MainWindow = win;
        var renderAt = Array.IndexOf(e.Args, "--render");
        if (renderAt >= 0 && renderAt + 1 < e.Args.Length)
        {
            // Entwicklerhilfe: alle Seiten als PNG speichern und beenden
            _renderDir = e.Args[renderAt + 1];
            _liveTest = e.Args.Contains("--livetest");
            _ = RenderPages(win, _renderDir);
            return;
        }
        var startHidden = e.Args.Contains("--tray", StringComparer.OrdinalIgnoreCase);
        if (!startHidden) win.Show();

        var auto = LiveCtl.Find(Settings.AutoStartLiveEffect);
        if (auto != null) LiveCtl.Start(auto);
    }

    /// <summary>Eingebauten Effekt waehlen. Ein laufender Live-Effekt wuerde ihn verdecken und endet deshalb.</summary>
    public static Task SetHardwareEffectAsync(byte id)
    {
        if (!Keyboard.IsConnected) throw new KeyboardNotFoundException("The keyboard is not connected.");
        if (LiveCtl.Current != null) LiveCtl.Stop();
        return Keyboard.UpdateSettingsAsync(s => s.ActiveEffect = id);
    }

    private async Task RenderPages(MainWindow win, string dir)
    {
        System.IO.Directory.CreateDirectory(dir);
        win.WindowStartupLocation = WindowStartupLocation.Manual;
        win.Left = -20000;
        win.Top = 0;
        win.ShowActivated = false;
        win.Show();
        try
        {
            await RenderAll(win, dir);
            await DeviceReport(dir);
            if (_liveTest) await LiveTest(win, dir);
            if (Settings is { ReadOnly: true, KnobMenuActive: true }) await MenuTest(dir);
            if (Settings.ReadOnly && Environment.GetCommandLineArgs().Contains("--colortest")) await ColorTest(win, dir);
        }
        catch (Exception ex)
        {
            System.IO.File.AppendAllText(System.IO.Path.Combine(dir, "error.txt"), ex + "\n\n");
        }
        ExitApp();
    }

    private async Task RenderAll(MainWindow win, string dir)
    {
        foreach (var page in new[] { "lighting", "keymap", "macros", "live", "knob", "settings" })
        {
            win.Navigate(page);
            await Task.Delay(1500);
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            Snap(win, System.IO.Path.Combine(dir, page + ".png"));
            if (win.Offline.Visibility == Visibility.Visible)
            {
                // zusaetzlich ohne Hinweis, um das Layout zu sehen
                win.Offline.Visibility = Visibility.Collapsed;
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                Snap(win, System.IO.Path.Combine(dir, page + "-raw.png"));
            }
        }
    }

    /// <summary>Entwicklerhilfe: liest die Tastatur aus (nur lesen) und schreibt eine Zusammenfassung.</summary>
    private static async Task DeviceReport(string dir)
    {
        var log = new System.Text.StringBuilder();
        log.AppendLine($"Status: {Keyboard.Status} (connected: {Keyboard.IsConnected})");
        if (Keyboard.IsConnected)
        {
            log.Append(await Keyboard.RunAsync(kb =>
            {
                var sb = new System.Text.StringBuilder();
                sb.AppendLine("Handshake: " + Convert.ToHexString(kb.Handshake()));
                var st = kb.ReadSettings();
                var id = st.ActiveEffect;
                sb.AppendLine($"Effect: {id} ({HardwareEffects.Get(id)?.Name}), brightness {st.GetBrightnessLevel(id)}, " +
                              $"speed {st.GetSpeed(id)}, color mix {st.GetColorMix(id)}, valid {st.LooksValid}");
                sb.AppendLine($"Effect color: {kb.ReadEffectColors().GetColor(id)}");
                var custom = kb.ReadCustomColors();
                sb.AppendLine($"Custom colors: {custom.Count(c => !c.IsBlack)} slots not black");
                var macros = kb.ReadMacros();
                for (var layer = 0; layer < 2; layer++)
                {
                    var map = kb.ReadKeymap(layer);
                    var def = R98ProLayout.DefaultFor(layer);
                    var diffs = Enumerable.Range(0, map.Length).Where(i => map[i] != def[i]).ToList();
                    sb.AppendLine($"Layer {layer}: {diffs.Count} differences from the factory default");
                    foreach (var i in diffs)
                        sb.AppendLine($"   {R98ProLayout.LabelOf(i)} ({i}): {map[i].Describe(m => m < macros.Count ? macros[m].Name : null)} [{map[i]}], factory: {def[i]} ");
                }
                sb.AppendLine($"Macros: {macros.Count}");
                foreach (var m in macros)
                    sb.AppendLine($"   {m.Name}: {string.Join(", ", m.Events.Select(e => e.Label + " " + e.DelayAfterMs + "ms"))}");
                return sb.ToString();
            }));
        }
        await System.IO.File.WriteAllTextAsync(System.IO.Path.Combine(dir, "status.txt"), log.ToString());
    }

    /// <summary>Entwicklerhilfe: rot, gruen, blau als Live-Bild (nichts wird gespeichert), danach Feuer.</summary>
    private async Task LiveTest(MainWindow win, string dir)
    {
        var log = new System.Text.StringBuilder();
        var frames = 0;
        string? error = null;
        Keyboard.Live.FrameRendered += _ => Interlocked.Increment(ref frames);
        Keyboard.Live.SendFailed += ex => error ??= ex.Message;
        win.Navigate("live");
        foreach (var (name, c) in new[] { ("red", new Rgb(255, 0, 0)), ("green", new Rgb(0, 255, 0)), ("blue", new Rgb(0, 0, 255)) })
        {
            LiveCtl.ShowPreview(Enumerable.Repeat(c, R98ProLayout.SlotCount).ToArray());
            await Task.Delay(4000);
            log.AppendLine($"{name}: {frames} frames sent");
        }
        LiveCtl.EndPreview();
        LiveCtl.Start(LiveCtl.Fire);
        await Task.Delay(8000);
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        Snap(win, System.IO.Path.Combine(dir, "live-fire.png"));
        LiveCtl.Stop();
        log.AppendLine($"Fire: {frames} frames sent in total, errors: {error ?? "none"}");
        await System.IO.File.WriteAllTextAsync(System.IO.Path.Combine(dir, "live.txt"), log.ToString());
    }

    private static void Snap(Window win, string file)
    {
        var root = (FrameworkElement)win.Content;
        var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96,
            System.Windows.Media.PixelFormats.Pbgra32);
        // Fensterhintergrund mitzeichnen, sonst ist er im Bild transparent
        var bg = new System.Windows.Media.DrawingVisual();
        using (var dc = bg.RenderOpen())
            dc.DrawRectangle(win.Background, null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
        bmp.Render(bg);
        bmp.Render(root);
        var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
        enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
        using var fs = System.IO.File.Create(file);
        enc.Save(fs);
    }

    public void ShowMainWindow()
    {
        if (MainWindow == null) return;
        MainWindow.Show();
        if (MainWindow.WindowState == WindowState.Minimized) MainWindow.WindowState = WindowState.Normal;
        MainWindow.Activate();
    }

    /// <summary>Fenster schliessen: in den Infobereich oder ganz beenden.</summary>
    public bool HandleWindowClosing()
    {
        if (_exiting) return true;
        if (!Settings.AskedCloseToTray)
        {
            var r = MessageBox.Show(
                "Should RK98 Studio keep running in the system tray when you close it?\n\n" +
                "This is needed for live effects (Fire, Music …) to keep running. You can change it at any time under Settings.",
                "RK98 Studio", MessageBoxButton.YesNo, MessageBoxImage.Question);
            Settings.CloseToTray = r == MessageBoxResult.Yes;
            Settings.AskedCloseToTray = true;
            Settings.Save();
        }
        if (Settings.CloseToTray) return false;
        ExitApp();
        return true;
    }

    public void ExitApp()
    {
        _exiting = true;
        KnobMenu?.Dispose();
        ProgramKeys?.Dispose();
        _hotkeys?.Dispose();
        Keyboard?.Live.Stop();
        Keyboard?.Dispose();
        Hook?.Dispose();
        _tray?.Dispose();
        _mutex?.ReleaseMutex();
        Shutdown();
    }

    /// <summary>Akzentfarbe von Windows uebernehmen, damit eigene Elemente und Standard-Steuerelemente zusammenpassen.</summary>
    private void ApplySystemAccent()
    {
        System.Windows.Media.Color c;
        try
        {
            // im dunklen Design nutzt Windows die hellere Variante der Akzentfarbe
            c = SystemColors.AccentColorLight2;
        }
        catch
        {
            return;
        }
        if (c.A == 0) return;
        System.Windows.Media.SolidColorBrush Frozen(System.Windows.Media.Color col)
        {
            var b = new System.Windows.Media.SolidColorBrush(col);
            b.Freeze();
            return b;
        }
        Resources["AccentColor"] = c;
        Resources["AccentBrush"] = Frozen(c);
        Resources["AccentSoftBrush"] = Frozen(System.Windows.Media.Color.FromArgb(0x30, c.R, c.G, c.B));
        // Schrift auf Akzentflaechen: dunkel auf hellen, hell auf dunklen Farben
        var lum = 0.299 * c.R + 0.587 * c.G + 0.114 * c.B;
        Resources["OnAccentBrush"] = Frozen(lum > 140 ? System.Windows.Media.Color.FromRgb(0x10, 0x12, 0x15) : System.Windows.Media.Colors.White);
    }

    private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        if (_renderDir != null)
        {
            System.IO.File.AppendAllText(System.IO.Path.Combine(_renderDir, "error.txt"), e.Exception + "\n\n");
            e.Handled = true;
            ExitApp();
            return;
        }
        MessageBox.Show("Unexpected error:\n\n" + e.Exception.Message, "RK98 Studio", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
