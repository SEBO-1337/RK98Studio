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
        DevStatus.Text = App.Keyboard.IsConnected ? "Connected" : App.Keyboard.Status;
    }

    public void OnHidden() { }

    private async Task LoadDeviceInfo()
    {
        try
        {
            var hs = await App.Keyboard.RunAsync(kb => kb.Handshake());
            DevHandshake.Text = Convert.ToHexString(hs);
            DevStatus.Text = "Connected";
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
            Main.ShowToast("Could not change autostart: " + ex.Message, MainWindow.ToastKind.Error);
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
            Title = "Save backup",
            Filter = "RK98 backup (*.rk98.json)|*.rk98.json|JSON (*.json)|*.json",
            FileName = $"R98Pro backup {DateTime.Now:yyyy-MM-dd HHmm}.rk98.json",
        };
        if (dlg.ShowDialog(Main) != true) return;
        KeyboardSnapshot? snap = null;
        if (!await Main.RunDevice(async () => snap = await App.Keyboard.RunAsync(kb => kb.ReadAll()))) return;
        try
        {
            await File.WriteAllTextAsync(dlg.FileName, JsonSerializer.Serialize(snap, Json));
            Main.ShowToast("Backup saved: " + Path.GetFileName(dlg.FileName));
        }
        catch (Exception ex)
        {
            Main.ShowToast("Could not save the file: " + ex.Message, MainWindow.ToastKind.Error);
        }
    }

    private async void OnRestore(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Restore backup",
            Filter = "RK98 backup (*.rk98.json;*.json)|*.rk98.json;*.json",
        };
        if (dlg.ShowDialog(Main) != true) return;
        KeyboardSnapshot snap;
        try
        {
            snap = JsonSerializer.Deserialize<KeyboardSnapshot>(await File.ReadAllTextAsync(dlg.FileName))
                   ?? throw new InvalidDataException("empty file");
            Validate(snap);
        }
        catch (Exception ex)
        {
            Main.ShowToast("Not a valid backup: " + ex.Message, MainWindow.ToastKind.Error);
            return;
        }
        var macros = MacroCodec.Decode(snap.Macros);
        var r = MessageBox.Show(Main,
            $"Restore the backup from {snap.Created:yyyy-MM-dd HH:mm}?\n\n" +
            $"This overwrites the lighting, colors, key mapping and macros ({macros.Count}) in the keyboard.",
            "Restore backup", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (r != MessageBoxResult.Yes) return;
        App.LiveCtl.EndPreview();
        if (await Main.RunDevice(() => App.Keyboard.RunAsync(kb => kb.WriteAll(snap)), "Backup restored."))
            ReloadPages();
    }

    /// <summary>Prueft eine Sicherung, bevor irgendetwas in die Tastatur geschrieben wird.</summary>
    private static void Validate(KeyboardSnapshot s)
    {
        if (s.Device != "258A:0215") throw new InvalidDataException($"the backup is from a different device ({s.Device})");
        if (s.Settings.Length != LightingSettings.Length || !new LightingSettings(s.Settings).LooksValid)
            throw new InvalidDataException("lighting settings are damaged");
        if (s.EffectColors.Length != EffectColors.Length) throw new InvalidDataException("effect colors are damaged");
        if (s.CustomColors.Length != R98Packet.ColorLength) throw new InvalidDataException("custom colors are damaged");
        if (s.Keymaps.Length is < 2 or > 4 || s.Keymaps.Any(k => k.Length != R98Packet.KeymapLength))
            throw new InvalidDataException("key mapping is damaged");
        if (s.Macros.Length is < 4 or > MacroCodec.Capacity) throw new InvalidDataException("macros are damaged");
    }

    // ---------- Zuruecksetzen ----------

    private async void OnResetKeymap(object sender, RoutedEventArgs e)
    {
        var r = MessageBox.Show(Main,
            "Reset the default and Fn layer (including the knob) to the factory default?\n\nMacros stay stored but are no longer assigned to any key.",
            "Reset key mapping", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (r != MessageBoxResult.Yes) return;
        if (await Main.RunDevice(() => App.Keyboard.RunAsync(kb =>
            {
                kb.WriteKeymap(0, R98ProLayout.DefaultLayer());
                kb.WriteKeymap(1, R98ProLayout.DefaultFnLayer());
            }), "Key mapping reset."))
            ReloadPages();
    }

    private async void OnClearMacros(object sender, RoutedEventArgs e)
    {
        var r = MessageBox.Show(Main,
            "Delete all macros in the keyboard? Keys with a macro will have no function afterwards.\n\nThis can only be undone with a backup.",
            "Delete macros", MessageBoxButton.YesNo, MessageBoxImage.Warning);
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
            }), "All macros deleted."))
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
        Main.ShowToast("docs\\PROTOCOL.md not found.", MainWindow.ToastKind.Error);
    }
}
