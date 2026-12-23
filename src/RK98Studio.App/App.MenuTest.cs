using System.IO;
using System.Runtime.InteropServices;
using RK98Studio.App.Services;
using System.Windows;
using RK98Studio.Core.Layout;
using RK98Studio.Core.Menu;
using RK98Studio.Core.Model;

namespace RK98Studio.App;

/// <summary>
/// Entwicklerhilfe (--render Ordner --offline --menutest): bedient das Knopf-Menue mit echten Tastensignalen,
/// so wie sie von der Tastatur kaemen, und schreibt Bilder und menu.txt.
/// </summary>
public partial class App
{
    [DllImport("user32.dll")]
    private static extern void keybd_event(byte vk, byte scan, uint flags, nint extra);

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    /// <summary>Strg+Alt+F10 statt F11: Eine laufende RK98 Studio reagiert sonst mit ihrem eigenen Menue.</summary>
    private const byte MenuTestTriggerKey = 0x79;

    private async Task MenuTest(string dir)
    {
        const byte Ctrl = 0x11, Alt = 0x12, F11 = MenuTestTriggerKey, VolDown = 0xAE, VolUp = 0xAF, Mute = 0xAD, Esc = 0x1B;
        const uint Up = 2;
        var log = new List<string>();
        void Check(string what, bool ok, string detail = "") => log.Add($"{(ok ? "OK    " : "FEHLER")} {what}{(detail.Length > 0 ? " – " + detail : "")}");

        async Task Tap(byte vk, int times = 1)
        {
            for (var i = 0; i < times; i++)
            {
                keybd_event(vk, 0, 0, 0);
                keybd_event(vk, 0, Up, 0);
                await Task.Delay(40);
            }
            await Task.Delay(120);
        }

        async Task Knob()
        {
            keybd_event(Ctrl, 0, 0, 0);
            keybd_event(Alt, 0, 0, 0);
            keybd_event(F11, 0, 0, 0);
            await Task.Delay(60);
            keybd_event(F11, 0, Up, 0);
            keybd_event(Alt, 0, Up, 0);
            keybd_event(Ctrl, 0, Up, 0);
            await Task.Delay(250);
        }

        string At() => KnobMenu.Navigator is { } n ? $"Ebene {n.Depth}, {n.Items[n.Selected].Label}" : "zu";
        void Shot(string name) => SnapMenu(Path.Combine(dir, name));

        // Nur echte Tasten schicken, wenn sie bei uns ankommen – sonst landen sie in anderen Programmen
        if (KnobMenu.TriggerBlocked)
        {
            Check("Test-Kürzel Strg+Alt+F10 frei", false, "von einem anderen Programm belegt, Test abgebrochen");
            await File.WriteAllLinesAsync(Path.Combine(dir, "menu.txt"), log);
            return;
        }
        var focus = GetForegroundWindow();
        await Task.Delay(300);
        await Knob();
        Check("Knopf drücken öffnet das Menü", KnobMenu.IsOpen, At());
        if (!KnobMenu.IsOpen)
        {
            await File.WriteAllLinesAsync(Path.Combine(dir, "menu.txt"), log);
            return;
        }
        Check("aktives Programm behält den Fokus", GetForegroundWindow() == focus);
        Shot("menu-root.png");
        await Tap(VolUp, 4);
        Check("4× nach rechts drehen", At() == "Ebene 0, Lichteffekt", At());
        await Knob();
        Check("Drücken öffnet das Untermenü", At() == "Ebene 1, Dauerlicht", At());
        Shot("menu-licht.png");
        await Tap(VolDown);
        Check("nach links drehen", At() == "Ebene 1, Zurück", At());
        await Knob();
        Check("„Zurück“ drücken", At() == "Ebene 0, Lichteffekt", At());
        await Tap(VolUp);
        await Knob();
        Check("Live-Effekte: „Aus“ ist vorgewählt", At() == "Ebene 1, Aus", At());
        Shot("menu-live.png");
        await Tap(Esc);
        Check("Esc geht eine Ebene zurück", At() == "Ebene 0, Live-Effekt", At());
        await Tap(Esc);
        Check("Esc schließt", !KnobMenu.IsOpen, At());

        await Knob();
        await Tap(VolDown);
        Check("Links vom ersten Eintrag liegt „Schließen“", At() == "Ebene 0, Schließen", At());
        await Knob();
        Check("„Schließen“ schließt", !KnobMenu.IsOpen, At());

        // Lauter/Leiser muessen danach wieder frei sein (Registrieren gelingt nur dann)
        var free = _hotkeys!.Register(HotkeyService.Mods.None, VolUp, () => { });
        Check("Lautstärke gehört nach dem Schließen wieder Windows", free != 0);
        _hotkeys.Unregister(free);

        // „Stumm“ abfangen, damit der Test den Ton nicht wirklich ausschaltet
        var muted = 0;
        var catcher = _hotkeys.Register(HotkeyService.Mods.None, Mute, () => muted++);
        await Knob();
        await Knob();
        await Task.Delay(300);
        Check("zweimal drücken sendet genau einmal „Stumm“", muted == 1 && catcher != 0, $"{muted}×");
        _hotkeys.Unregister(catcher);

        await Knob();
        await Task.Delay(8500);
        Check("schließt sich nach 8 s ohne Eingabe", !KnobMenu.IsOpen, At());

        string? failed = null;
        KnobMenu.Failed += m => failed = m;
        KnobMenu.Open();
        Settings.KnobMenuItems = [new(MenuItemKind.Open, @"C:\gibt\es\nicht.exe")];
        KnobMenu.Close();
        KnobMenu.Open();
        KnobMenu.Press();
        await Task.Delay(300);
        Check("fehlendes Programm wird gemeldet", failed != null, failed ?? "");

        await ProgramTest(dir, Check);
        await File.WriteAllLinesAsync(Path.Combine(dir, "menu.txt"), log);
    }

    /// <summary>Programmtasten, Programmwaehler und Symbole – ohne echtes Programm zu starten.</summary>
    private async Task ProgramTest(string dir, Action<string, bool, string> check)
    {
        const byte Ctrl = 0x11, Alt = 0x12, Shift = 0x10, F3 = 0x72;
        const uint Up = 2;

        // Startmenue: zwei echte Apps fuer Bilder und Symbole
        var apps = await InstalledApps.LoadAsync();
        check("Programme aus dem Startmenü gelesen", apps.Count > 10, $"{apps.Count} Stück");
        check("keine Herstellerlinks in der Liste", !apps.Any(a => a.Target.Contains("://") && !a.Target.Contains("steam://")), "");
        var sample = apps.Where(a => a.Name is "Editor" or "Rechner" or "Explorer" or "Spotify" or "Discord").Take(3).ToList();
        if (sample.Count < 2) sample = apps.Take(3).ToList();

        // Programmtaste auf Platz 2 (Strg+Alt+Shift+F3); das Ziel gibt es nicht, also startet nichts, aber die Meldung kommt
        string? failed = null;
        ProgramKeys.Failed += m => failed = m;
        Settings.ProgramKeys = new() { [2] = new MenuItemConfig(MenuItemKind.Open, @"C:\gibt\es\nicht\test.exe", "Testprogramm") };
        var f1 = Enumerable.Range(0, R98ProLayout.SlotCount).First(i => R98ProLayout.LabelOf(i) == "F1");
        var layer = R98ProLayout.DefaultLayer();
        layer[f1] = LaunchKeys.Trigger(2);
        ProgramKeys.Update(layer, []);
        if (ProgramKeys.Blocked.Contains(2))
        {
            check("Test-Kürzel Strg+Alt+Shift+F3 frei", false, "von einem anderen Programm belegt, Test abgebrochen");
            return;
        }
        keybd_event(Ctrl, 0, 0, 0);
        keybd_event(Alt, 0, 0, 0);
        keybd_event(Shift, 0, 0, 0);
        keybd_event(F3, 0, 0, 0);
        await Task.Delay(50);
        keybd_event(F3, 0, Up, 0);
        keybd_event(Shift, 0, Up, 0);
        keybd_event(Alt, 0, Up, 0);
        keybd_event(Ctrl, 0, Up, 0);
        await Task.Delay(600);
        check("Programmtaste wird erkannt und ausgeführt", failed?.StartsWith("Testprogramm") == true, failed ?? "nichts passiert");

        ProgramKeys.Update(R98ProLayout.DefaultLayer(), []);
        var free = _hotkeys!.Register(HotkeyService.Mods.Ctrl | HotkeyService.Mods.Alt | HotkeyService.Mods.Shift, F3, () => { });
        check("ohne Programmtaste in der Belegung ist das Kürzel wieder frei", free != 0, "");
        _hotkeys.Unregister(free);

        // Programmwaehler
        var picker = new ProgramPickerWindow { Owner = MainWin, ShowActivated = false };
        picker.Show();
        await Task.Delay(7000);
        Snap(picker, Path.Combine(dir, "picker.png"));
        picker.Search.Text = "ed";
        await Task.Delay(300);
        Snap(picker, Path.Combine(dir, "picker-suche.png"));
        picker.Close();

        // Tastenbelegung mit Programm
        Settings.ProgramKeys = new() { [0] = new MenuItemConfig(MenuItemKind.Open, sample[0].Target, sample[0].Name) };
        MainWin!.Navigate("keymap");
        await Task.Delay(800);
        if (MainWin.CurrentPage is Pages.KeymapPage kp)
        {
            kp.ShowProgramForTest(f1, new MenuItemConfig(MenuItemKind.Open, sample[1].Target, sample[1].Name));
            await Task.Delay(1200);
            MainWin.Offline.Visibility = Visibility.Collapsed;
            await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            Snap(MainWin, Path.Combine(dir, "keymap-programm.png"));
        }
        else check("Tastenbelegung geöffnet", false, "");

        // Knopf-Menue mit Programmen
        Settings.KnobMenuItems = [.. sample.Select(a => new MenuItemConfig(MenuItemKind.Open, a.Target, a.Name)), .. RK98Studio.Core.Menu.KnobMenu.DefaultItems().Take(4)];
        foreach (var a in sample) await ShellIcons.GetAsync(a.Target);
        MainWin.Navigate("knob");
        await Task.Delay(1500);
        Snap(MainWin, Path.Combine(dir, "knob-programme.png"));
        KnobMenu.Open();
        await Task.Delay(400);
        SnapMenu(Path.Combine(dir, "menu-programme.png"));
        KnobMenu.Close();
    }

    /// <summary>Fotografiert nur das Menue selbst (ohne das, was dahinter auf dem Bildschirm liegt).</summary>
    private static void SnapMenu(string file)
    {
        var w = KnobMenu.Window!;
        var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(w.ActualWidth * 2), (int)Math.Ceiling(w.ActualHeight * 2),
            192, 192, System.Windows.Media.PixelFormats.Pbgra32);
        bmp.Render((System.Windows.Media.Visual)w.Content);
        var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
        enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
        using var fs = File.Create(file);
        enc.Save(fs);
    }
}
