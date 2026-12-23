using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using RK98Studio.Core.Menu;

namespace RK98Studio.App.Services;

/// <summary>Fuehrt die Aktionen des Knopf-Menues aus und liefert ihre Symbole.</summary>
public static class MenuActions
{
    private const uint KeyUp = 0x0002, Extended = 0x0001;
    private const byte VkTab = 0x09, VkLWin = 0x5B;

    [DllImport("user32.dll")]
    private static extern void keybd_event(byte vk, byte scan, uint flags, nint extra);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool LockWorkStation();

    /// <summary>Virtuelle Tastencodes der Medientasten.</summary>
    public static byte VirtualKey(MediaCommand c) => c switch
    {
        MediaCommand.Mute => 0xAD,
        MediaCommand.Next => 0xB0,
        MediaCommand.Previous => 0xB1,
        MediaCommand.Stop => 0xB2,
        _ => 0xB3,
    };

    public static async Task RunAsync(MenuItemConfig a)
    {
        switch (a.Kind)
        {
            case MenuItemKind.Media when Enum.TryParse<MediaCommand>(a.Arg, out var m):
                Tap(VirtualKey(m));
                break;
            case MenuItemKind.HardwareEffect when byte.TryParse(a.Arg, out var id):
                await App.SetHardwareEffectAsync(id);
                break;
            case MenuItemKind.LiveEffect:
                var fx = App.LiveCtl.Find(a.Arg);
                if (fx != null) App.LiveCtl.Start(fx);
                else App.LiveCtl.Stop();
                break;
            case MenuItemKind.Open:
                Open(a.Arg);
                break;
            case MenuItemKind.System when Enum.TryParse<SystemCommand>(a.Arg, out var s):
                RunSystem(s);
                break;
        }
    }

    private static void RunSystem(SystemCommand s)
    {
        switch (s)
        {
            case SystemCommand.Screenshot:
                Shell("ms-screenclip:");
                break;
            case SystemCommand.TaskView:
                keybd_event(VkLWin, 0, Extended, 0);
                Tap(VkTab);
                keybd_event(VkLWin, 0, Extended | KeyUp, 0);
                break;
            case SystemCommand.Lock:
                LockWorkStation();
                break;
            case SystemCommand.OpenStudio:
                ((App)System.Windows.Application.Current).ShowMainWindow();
                break;
        }
    }

    /// <summary>
    /// Solange die Taste unten ist, haelt die Tastatur Strg/Alt/Shift gedrueckt. Erst danach ausfuehren –
    /// manche Programme starten mit gedrueckter Strg- oder Shift-Taste anders (z. B. abgesicherter Modus).
    /// </summary>
    public static async Task WaitForModifiersReleasedAsync()
    {
        const int VkShift = 0x10, VkControl = 0x11, VkMenu = 0x12;
        for (var i = 0; i < 75 && (GetAsyncKeyState(VkControl) < 0 || GetAsyncKeyState(VkMenu) < 0 || GetAsyncKeyState(VkShift) < 0); i++)
            await Task.Delay(20);
    }

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vk);

    /// <summary>Nur Startmenue-Apps, vorhandene Dateien/Ordner und http(s)-Adressen – keine beliebigen Befehle oder Protokolle.</summary>
    private static void Open(string target)
    {
        if (!MenuItemConfig.IsAppsFolder(target) && !MenuItemConfig.IsWebAddress(target) && !File.Exists(target) && !Directory.Exists(target))
            throw new FileNotFoundException($"„{target}“ gibt es nicht mehr.");
        Shell(target);
    }

    private static void Shell(string target)
    {
        var psi = new ProcessStartInfo(target) { UseShellExecute = true };
        // Programme erwarten oft ihren eigenen Ordner als Arbeitsordner
        if (File.Exists(target)) psi.WorkingDirectory = Path.GetDirectoryName(target) ?? "";
        Process.Start(psi)?.Dispose();
    }

    private static void Tap(byte vk)
    {
        keybd_event(vk, 0, 0, 0);
        keybd_event(vk, 0, KeyUp, 0);
    }

    /// <summary>Zeichen aus „Segoe Fluent Icons“.</summary>
    public static string Icon(MenuNode n) => n.IsBack ? "\uE72B" : Icon(n.Action);

    public static string Icon(MenuItemConfig a) => a.Kind switch
    {
        MenuItemKind.Media => Enum.TryParse<MediaCommand>(a.Arg, out var m)
            ? m switch
            {
                MediaCommand.Mute => "\uE74F",
                MediaCommand.Next => "\uE893",
                MediaCommand.Previous => "\uE892",
                MediaCommand.Stop => "\uE71A",
                _ => "\uE768",
            }
            : "\uE768",
        MenuItemKind.HardwareEffects or MenuItemKind.HardwareEffect => "\uE706",
        MenuItemKind.LiveEffects or MenuItemKind.LiveEffect => "\uE945",
        MenuItemKind.Open => MenuItemConfig.IsWebAddress(a.Arg) ? "\uE774" : Directory.Exists(a.Arg) ? "\uE8B7" : "\uE8E5",
        MenuItemKind.System => Enum.TryParse<SystemCommand>(a.Arg, out var s)
            ? s switch
            {
                SystemCommand.Screenshot => "\uE722",
                SystemCommand.TaskView => "\uE7C4",
                SystemCommand.Lock => "\uE72E",
                _ => "\uE765",
            }
            : "\uE713",
        _ => "\uE711",
    };
}
