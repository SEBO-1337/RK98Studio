using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using RK98Studio.App.Services;
using RK98Studio.Core.Layout;
using RK98Studio.Core.Model;
using RK98Studio.Core.Protocol;

namespace RK98Studio.App.Pages;

/// <summary>App-Einstellungen, Sicherung/Wiederherstellung und Geraeteinfo.</summary>
public partial class SettingsPage : UserControl, IPage
{
    private MainWindow Main => (MainWindow)Window.GetWindow(this)!;

    public SettingsPage()
    {
        InitializeComponent();
        AppVersion.Text = typeof(App).Assembly.GetName().Version?.ToString(3) ?? "–";
    }

    public bool NeedsDevice => false;

    public void OnConnected() => _ = LoadDeviceInfo();

    public void OnShown()
    {
        AutostartBox.IsChecked = Autostart.IsEnabled;
        TrayBox.IsChecked = App.Settings.CloseToTray;
        DevStatus.Text = App.Keyboard.IsConnected ? "Verbunden" : App.Keyboard.Status;
    }

    public void OnHidden() { }

    private async Task LoadDeviceInfo()
    {
        try
        {
            var hs = await App.Keyboard.RunAsync(kb => kb.Handshake());
            DevHandshake.Text = Convert.ToHexString(hs);
            DevStatus.Text = "Verbunden";
        }
        catch (Exception ex)
        {
            DevStatus.Text = ex.Message;
        }
    }

    private void OnAutostart(object sender, RoutedEventArgs e)
    {
        try
        {
            Autostart.Set(AutostartBox.IsChecked == true);
        }
        catch (Exception ex)
        {
            Main.ShowToast("Autostart konnte nicht geändert werden: " + ex.Message, MainWindow.ToastKind.Error);
            AutostartBox.IsChecked = Autostart.IsEnabled;
        }
    }

    private void OnTray(object sender, RoutedEventArgs e)
    {
        App.Settings.CloseToTray = TrayBox.IsChecked == true;
        App.Settings.AskedCloseToTray = true;
        App.Settings.Save();
    }

    // ---------- Sicherung ----------

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    private async void OnBackup(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog
        {
            Title = "Sicherung speichern",
            Filter = "RK98-Sicherung (*.rk98.json)|*.rk98.json|JSON (*.json)|*.json",
            FileName = $"R98Pro-Sicherung {DateTime.Now:yyyy-MM-dd HHmm}.rk98.json",
        };
        if (dlg.ShowDialog(Main) != true) return;
        KeyboardSnapshot? snap = null;
        if (!await Main.RunDevice(async () => snap = await App.Keyboard.RunAsync(kb => kb.ReadAll()))) return;
        try
        {
            await File.WriteAllTextAsync(dlg.FileName, JsonSerializer.Serialize(snap, Json));
            Main.ShowToast("Sicherung gespeichert: " + Path.GetFileName(dlg.FileName));
        }
        catch (Exception ex)
        {
            Main.ShowToast("Datei konnte nicht gespeichert werden: " + ex.Message, MainWindow.ToastKind.Error);
        }
    }

    private async void OnRestore(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Sicherung einspielen",
            Filter = "RK98-Sicherung (*.rk98.json;*.json)|*.rk98.json;*.json",
        };
        if (dlg.ShowDialog(Main) != true) return;
        KeyboardSnapshot snap;
        try
        {
            snap = JsonSerializer.Deserialize<KeyboardSnapshot>(await File.ReadAllTextAsync(dlg.FileName))
                   ?? throw new InvalidDataException("leere Datei");
            Validate(snap);
        }
        catch (Exception ex)
        {
            Main.ShowToast("Keine gültige Sicherung: " + ex.Message, MainWindow.ToastKind.Error);
            return;
        }
        var macros = MacroCodec.Decode(snap.Macros);
        var r = MessageBox.Show(Main,
            $"Sicherung vom {snap.Created:dd.MM.yyyy HH:mm} einspielen?\n\n" +
            $"Das überschreibt Licht, Farben, Tastenbelegung und Makros ({macros.Count}) in der Tastatur.",
            "Sicherung einspielen", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (r != MessageBoxResult.Yes) return;
        App.LiveCtl.EndPreview();
        if (await Main.RunDevice(() => App.Keyboard.RunAsync(kb => kb.WriteAll(snap)), "Sicherung eingespielt."))
            ReloadPages();
    }

    /// <summary>Prueft eine Sicherung, bevor irgendetwas in die Tastatur geschrieben wird.</summary>
    private static void Validate(KeyboardSnapshot s)
    {
        if (s.Device != "258A:0215") throw new InvalidDataException($"die Sicherung stammt von einem anderen Gerät ({s.Device})");
        if (s.Settings.Length != LightingSettings.Length || !new LightingSettings(s.Settings).LooksValid)
            throw new InvalidDataException("Licht-Einstellungen beschädigt");
        if (s.EffectColors.Length != EffectColors.Length) throw new InvalidDataException("Effektfarben beschädigt");
        if (s.CustomColors.Length != R98Packet.ColorLength) throw new InvalidDataException("eigene Farben beschädigt");
        if (s.Keymaps.Length is < 2 or > 4 || s.Keymaps.Any(k => k.Length != R98Packet.KeymapLength))
            throw new InvalidDataException("Tastenbelegung beschädigt");
        if (s.Macros.Length is < 4 or > MacroCodec.Capacity) throw new InvalidDataException("Makros beschädigt");
    }

    // ---------- Zuruecksetzen ----------

    private async void OnResetKeymap(object sender, RoutedEventArgs e)
    {
        var r = MessageBox.Show(Main,
            "Standard- und Fn-Ebene (inklusive Drehknopf) auf die Werksbelegung zurücksetzen?\n\nMakros bleiben gespeichert, liegen danach aber auf keiner Taste mehr.",
            "Tastenbelegung zurücksetzen", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (r != MessageBoxResult.Yes) return;
        if (await Main.RunDevice(() => App.Keyboard.RunAsync(kb =>
            {
                kb.WriteKeymap(0, R98ProLayout.DefaultLayer());
                kb.WriteKeymap(1, R98ProLayout.DefaultFnLayer());
            }), "Tastenbelegung zurückgesetzt."))
            ReloadPages();
    }

    private async void OnClearMacros(object sender, RoutedEventArgs e)
    {
        var r = MessageBox.Show(Main,
            "Alle Makros in der Tastatur löschen? Tasten, auf denen ein Makro liegt, haben danach keine Funktion.\n\nDas lässt sich nur mit einer Sicherung rückgängig machen.",
            "Makros löschen", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (r != MessageBoxResult.Yes) return;
        if (await Main.RunDevice(() => App.Keyboard.RunAsync(kb =>
            {
                kb.WriteMacros([]);
                for (var layer = 0; layer < 2; layer++)
                {
                    var map = kb.ReadKeymap(layer);
                    var changed = false;
                    for (var i = 0; i < map.Length; i++)
                    {
                        if (map[i].Kind != KeyActionType.Macro) continue;
                        map[i] = KeyAction.None;
                        changed = true;
                    }
                    if (changed) kb.WriteKeymap(layer, map);
                }
            }), "Alle Makros gelöscht."))
            ReloadPages();
    }

    private static void ReloadPages()
    {
        // Alle Seiten lesen ihre Daten neu ein
        if (App.MainWin is { } w) w.ReloadAll();
    }

    private void OnDocs(object sender, RoutedEventArgs e)
    {
        var dir = AppContext.BaseDirectory;
        for (var i = 0; i < 8 && dir != null; i++)
        {
            var doc = Path.Combine(dir, "docs", "PROTOCOL.md");
            if (File.Exists(doc))
            {
                Process.Start(new ProcessStartInfo(doc) { UseShellExecute = true });
                return;
            }
            dir = Path.GetDirectoryName(dir.TrimEnd(Path.DirectorySeparatorChar));
        }
        Main.ShowToast("docs\\PROTOCOL.md nicht gefunden.", MainWindow.ToastKind.Error);
    }
}
