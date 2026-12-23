using System.Drawing;
using RK98Studio.Core.Model;
using WinForms = System.Windows.Forms;

namespace RK98Studio.App.Services;

/// <summary>Symbol im Infobereich mit Schnellmenue.</summary>
public sealed class TrayIcon : IDisposable
{
    private readonly WinForms.NotifyIcon _icon;
    private readonly WinForms.ToolStripMenuItem _liveMenu;
    private readonly WinForms.ToolStripMenuItem _hwMenu;

    public event Action? OpenRequested;
    public event Action? ExitRequested;
    public event Action<string?>? LiveEffectRequested;
    public event Action<byte>? HardwareEffectRequested;

    public TrayIcon(IEnumerable<string> liveEffects)
    {
        _liveMenu = new WinForms.ToolStripMenuItem("Live effect");
        _liveMenu.DropDownItems.Add(new WinForms.ToolStripMenuItem("Off", null, (_, _) => LiveEffectRequested?.Invoke(null)));
        foreach (var name in liveEffects)
            _liveMenu.DropDownItems.Add(new WinForms.ToolStripMenuItem(name, null, (_, _) => LiveEffectRequested?.Invoke(name)));

        _hwMenu = new WinForms.ToolStripMenuItem("Lighting effect (keyboard)");
        foreach (var e in HardwareEffects.All)
        {
            var id = e.Id;
            _hwMenu.DropDownItems.Add(new WinForms.ToolStripMenuItem(e.Name, null, (_, _) => HardwareEffectRequested?.Invoke(id)));
        }

        var menu = new WinForms.ContextMenuStrip();
        menu.Items.Add(new WinForms.ToolStripMenuItem("Open RK98 Studio", null, (_, _) => OpenRequested?.Invoke())
            { Font = new Font(WinForms.Control.DefaultFont, FontStyle.Bold) });
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add(_hwMenu);
        menu.Items.Add(_liveMenu);
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add(new WinForms.ToolStripMenuItem("Exit", null, (_, _) => ExitRequested?.Invoke()));

        _icon = new WinForms.NotifyIcon
        {
            Icon = CreateIcon(),
            Text = "RK98 Studio",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == WinForms.MouseButtons.Left) OpenRequested?.Invoke();
        };
    }

    public void SetLiveChecked(string? name)
    {
        foreach (WinForms.ToolStripMenuItem i in _liveMenu.DropDownItems)
            i.Checked = name == null ? i.Text == "Off" : i.Text == name;
    }

    public void SetStatus(string text) => _icon.Text = text.Length > 60 ? text[..60] : text;

    public void ShowBalloon(string title, string text) => _icon.ShowBalloonTip(3000, title, text, WinForms.ToolTipIcon.Info);

    /// <summary>
    /// Programmsymbol (Assets/RK98Studio.ico, erzeugt von tools/IconGen) in der kleinen Groesse,
    /// die Windows fuer den Infobereich bei der aktuellen Skalierung verlangt.
    /// </summary>
    public static Icon CreateIcon()
    {
        var res = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Assets/RK98Studio.ico"))
                  ?? throw new InvalidOperationException("Application icon missing");
        using var stream = res.Stream;
        return new Icon(stream, WinForms.SystemInformation.SmallIconSize);
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
    }
}
