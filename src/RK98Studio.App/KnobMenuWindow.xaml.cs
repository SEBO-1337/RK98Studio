using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using RK98Studio.App.Services;
using RK98Studio.Core.Menu;

namespace RK98Studio.App;

/// <summary>Eine Zeile im Knopf-Menue.</summary>
public sealed class MenuRow : INotifyPropertyChanged
{
    private readonly MenuNode node;
    private bool _selected;
    private ImageSource? _image;

    public MenuRow(MenuNode node)
    {
        this.node = node;
        if (node.Action.Kind != MenuItemKind.Open || node.IsBack) return;
        _image = ShellIcons.Cached(node.Action.Arg);
        if (_image == null) _ = LoadImageAsync();
    }

    public string Icon => _image != null ? "" : MenuActions.Icon(node);
    public ImageSource? Image => _image;
    public string Label => node.Label;
    /// <summary>Pfeil fuer Untermenues, Haken fuer den aktiven Effekt.</summary>
    public string Marker => node.Children != null ? "\uE76C" : node.Checked ? "\uE73E" : "";

    public bool IsSelected
    {
        get => _selected;
        set
        {
            if (_selected == value) return;
            _selected = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
        }
    }

    private async Task LoadImageAsync()
    {
        _image = await ShellIcons.GetAsync(node.Action.Arg);
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Image)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Icon)));
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

/// <summary>
/// Das Knopf-Menue am Mauszeiger. Es nimmt dem aktiven Programm nie den Fokus weg;
/// bedient wird es ueber den <see cref="KnobMenuController"/> oder per Maus.
/// </summary>
public partial class KnobMenuWindow : Window
{
    private const int GwlExStyle = -20;
    private const int WsExNoActivate = 0x08000000, WsExToolWindow = 0x00000080;
    private const uint SwpNoSize = 0x0001, SwpNoZOrder = 0x0004, SwpNoActivate = 0x0010;
    private const uint MonitorDefaultToNearest = 2;
    private const int CursorGap = 6;      // Abstand zum Mauszeiger in Pixeln
    private const int MouseThreshold = 4; // so weit muss sich die Maus bewegen, bevor sie auswaehlt

    [StructLayout(LayoutKind.Sequential)]
    public struct NativePoint { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public NativeRect Monitor, Work;
        public uint Flags;
    }

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out NativePoint p);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(nint hwnd, out NativeRect r);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int w, int h, uint flags);

    [DllImport("user32.dll")]
    private static extern nint MonitorFromPoint(NativePoint p, uint flags);

    [DllImport("user32.dll")]
    private static extern bool GetMonitorInfoW(nint monitor, ref MonitorInfo info);

    [DllImport("user32.dll")]
    private static extern int GetWindowLongW(nint hwnd, int index);

    [DllImport("user32.dll")]
    private static extern int SetWindowLongW(nint hwnd, int index, int value);

    private List<MenuRow> _rows = [];
    private NativePoint _anchor;
    private NativePoint _lastMouse;

    public event Action<int>? RowHovered;
    public event Action<int>? RowClicked;

    public KnobMenuWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) =>
        {
            var h = new WindowInteropHelper(this).Handle;
            SetWindowLongW(h, GwlExStyle, GetWindowLongW(h, GwlExStyle) | WsExNoActivate | WsExToolWindow);
        };
        SizeChanged += (_, _) => Place();
    }

    /// <summary>Zeigt das Menue neben dem Mauszeiger.</summary>
    public void Open(MenuNavigator nav)
    {
        GetCursorPos(out _anchor);
        _lastMouse = _anchor;
        Scroller.MaxHeight = SystemParameters.WorkArea.Height * 0.8;
        // erst unsichtbar zeigen: die Groesse steht erst danach fest, sonst blitzt es kurz an der alten Stelle auf
        Opacity = 0;
        SetItems(nav);
        Show();
        UpdateLayout();
        Place();
        SetSelected(nav.Selected);
        Opacity = 1;
    }

    /// <summary>Neue Ebene anzeigen (Untermenue oder zurueck).</summary>
    public void SetItems(MenuNavigator nav)
    {
        _rows = nav.Items.Select(n => new MenuRow(n)).ToList();
        List.ItemsSource = _rows;
        UpdateLayout();
        SetSelected(nav.Selected);
    }

    public void SetSelected(int index)
    {
        for (var i = 0; i < _rows.Count; i++) _rows[i].IsSelected = i == index;
        (List.ItemContainerGenerator.ContainerFromIndex(index) as FrameworkElement)?.BringIntoView();
    }

    /// <summary>Liegt der Mauszeiger gerade ueber dem Menue?</summary>
    public bool ContainsCursor()
    {
        GetCursorPos(out var p);
        GetWindowRect(new WindowInteropHelper(this).Handle, out var r);
        return p.X >= r.Left && p.X < r.Right && p.Y >= r.Top && p.Y < r.Bottom;
    }

    /// <summary>Rechts unter den Mauszeiger, am Bildschirmrand so verschoben, dass alles sichtbar bleibt.</summary>
    private void Place()
    {
        var h = new WindowInteropHelper(this).Handle;
        if (h == 0 || !GetWindowRect(h, out var r)) return;
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfoW(MonitorFromPoint(_anchor, MonitorDefaultToNearest), ref info)) return;
        int w = r.Right - r.Left, hgt = r.Bottom - r.Top;
        var x = Math.Max(info.Work.Left, Math.Min(_anchor.X + CursorGap, info.Work.Right - w));
        var y = Math.Max(info.Work.Top, Math.Min(_anchor.Y + CursorGap, info.Work.Bottom - hgt));
        SetWindowPos(h, 0, x, y, 0, 0, SwpNoSize | SwpNoZOrder | SwpNoActivate);
    }

    private void OnRowMouseMove(object sender, MouseEventArgs e)
    {
        // WPF meldet „MouseMove“ auch, wenn sich nur das Menue unter der Maus aendert:
        // Eine ruhende Maus darf die Auswahl des Knopfs nicht verstellen
        GetCursorPos(out var p);
        if (Math.Abs(p.X - _lastMouse.X) < MouseThreshold && Math.Abs(p.Y - _lastMouse.Y) < MouseThreshold) return;
        _lastMouse = p;
        if (IndexOf(sender) is { } i && !_rows[i].IsSelected) RowHovered?.Invoke(i);
    }

    private void OnRowClick(object sender, MouseButtonEventArgs e)
    {
        if (IndexOf(sender) is { } i) RowClicked?.Invoke(i);
    }

    private int? IndexOf(object sender) =>
        sender is FrameworkElement { DataContext: MenuRow r } && _rows.IndexOf(r) is >= 0 and var i ? i : null;
}
