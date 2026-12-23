using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using RK98Studio.App.Services;
using RK98Studio.Core.Menu;
using RK98Studio.Core.Model;

namespace RK98Studio.App.Pages;

/// <summary>Zeile in der Eintragsliste; Programme zeigen ihr echtes Symbol.</summary>
public sealed class MenuItemRow : INotifyPropertyChanged
{
    private ImageSource? _image;

    public MenuItemRow(MenuItemConfig config)
    {
        Config = config;
        if (config.Kind == MenuItemKind.Open) _ = LoadImageAsync();
    }

    public MenuItemConfig Config { get; }
    public string Icon => _image != null ? "" : MenuActions.Icon(Config);
    public ImageSource? Image => _image;
    public string Label => Config.DisplayLabel;
    public string Detail => Config.Kind switch
    {
        MenuItemKind.HardwareEffects or MenuItemKind.LiveEffects => "Untermenü",
        MenuItemKind.Open when MenuItemConfig.IsAppsFolder(Config.Arg) => "",
        MenuItemKind.Open => Config.Arg,
        _ => Config.DisplayLabel == Config.DefaultLabel ? "" : Config.DefaultLabel,
    };

    private async Task LoadImageAsync()
    {
        _image = await ShellIcons.GetAsync(Config.Arg);
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Image)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Icon)));
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

/// <summary>Knopf-Menue einrichten: auf den Drehknopf legen und Eintraege festlegen.</summary>
public partial class KnobMenuPage : UserControl, IPage
{
    /// <summary>Mehr Eintraege passen nicht mehr bequem auf den Bildschirm.</summary>
    private const int MaxItems = 16;

    private readonly List<MenuItemConfig> _items;
    private bool _busy;

    private MainWindow Main => (MainWindow)Window.GetWindow(this)!;

    public KnobMenuPage()
    {
        InitializeComponent();
        _items = [.. App.KnobMenu.Items];
        ShowItems(-1);
        UpdateState();
        App.KnobMenu.Changed += UpdateState;
        App.Keyboard.ConnectionChanged += () => Dispatcher.BeginInvoke(UpdateState);
    }

    // Die Eintraege lassen sich auch ohne Tastatur bearbeiten
    public bool NeedsDevice => false;

    public void OnConnected() { }

    public void OnShown() => _ = App.KnobMenu.RefreshFromDeviceAsync();

    public void OnHidden() => ApplyName();

    // ---------- Drehknopf ----------

    private void UpdateState()
    {
        var c = App.KnobMenu;
        var online = App.Keyboard.IsConnected;
        var known = c.Knob != null;
        AssignBtn.IsEnabled = online && known && !_busy;
        AssignBtn.Content = c.IsOnKnob ? "Vom Drehknopf nehmen" : "Auf den Drehknopf legen";
        StateTitle.Text = !known ? "Tastatur nicht verbunden"
            : c.IsOnKnob ? "Das Menü liegt auf dem Drehknopf"
            : "Drücken macht gerade: " + c.Knob!.Value.Press.Describe();
        StateHint.Text = !known
            ? "Zum Einrichten die R98Pro per USB-Kabel anschließen. Die Einträge kannst du schon festlegen."
            : c.IsOnKnob
                ? "Das Menü kommt von RK98 Studio: Die App muss laufen, im Infobereich reicht. Am einfachsten unter Einstellungen „Mit Windows starten“ einschalten."
                : "Das wird in der Tastatur gespeichert. Eine andere Taste geht auch: unter Tastenbelegung „Knopf-Menü“ wählen.";
        var warn = c.TriggerBlocked ? "Ein anderes Programm belegt Strg+Alt+F11, deshalb kann das Menü nicht aufgehen."
            : !c.RotationWorks ? "Drehen ist nicht auf Lauter/Leiser gelegt. Im Menü auswählen geht dann nur mit Pfeiltasten oder Maus."
            : "";
        StateWarn.Text = warn;
        StateWarn.Visibility = warn.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void OnAssign(object sender, RoutedEventArgs e)
    {
        var remove = App.KnobMenu.IsOnKnob;
        _busy = true;
        UpdateState();
        try
        {
            await Main.RunDevice(() => remove ? App.KnobMenu.RemoveFromKnobAsync() : App.KnobMenu.PutOnKnobAsync(),
                remove ? "Der Drehknopf hat wieder seine vorherige Funktion." : "Fertig – drück jetzt einmal auf den Drehknopf.");
        }
        finally
        {
            _busy = false;
            UpdateState();
        }
        if (IsLoaded) Main.ReloadAll();
    }

    private void OnTry(object sender, RoutedEventArgs e) => App.KnobMenu.Open();

    // ---------- Eintraege ----------

    private int Selected => ItemList.SelectedIndex;

    private void ShowItems(int select)
    {
        ItemList.ItemsSource = _items.Select(i => new MenuItemRow(i)).ToList();
        ItemList.SelectedIndex = Math.Min(select, _items.Count - 1);
        var room = _items.Count < MaxItems;
        AddBtn.IsEnabled = AddProgramBtn.IsEnabled = room;
        AddProgramBtn.Content = room ? "Programm hinzufügen …" : $"Höchstens {MaxItems} Einträge";
    }

    private void Save(int select)
    {
        App.Settings.KnobMenuItems = [.. _items];
        App.Settings.Save();
        ShowItems(select);
    }

    private void OnSelect(object sender, SelectionChangedEventArgs e)
    {
        EditPanel.IsEnabled = Selected >= 0;
        NameBox.Text = Selected >= 0 ? _items[Selected].DisplayLabel : "";
        // merken, zu welchem Eintrag der Text gehoert: Der Fokus geht oft erst nach dem Auswahlwechsel verloren
        NameBox.Tag = Selected;
    }

    private void OnMove(object sender, RoutedEventArgs e)
    {
        ApplyName();
        var from = Selected;
        var to = from + int.Parse((string)((Button)sender).Tag);
        if (from < 0 || to < 0 || to >= _items.Count) return;
        (_items[from], _items[to]) = (_items[to], _items[from]);
        Save(to);
    }

    private void OnRemove(object sender, RoutedEventArgs e)
    {
        var i = Selected;
        if (i < 0) return;
        _items.RemoveAt(i);
        Save(i);
    }

    private void OnRename(object sender, KeyboardFocusChangedEventArgs e) => ApplyName();

    private void OnNameKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) ApplyName();
    }

    private void ApplyName()
    {
        if (NameBox.Tag is not int i || i < 0 || i >= _items.Count || i != Selected) return;
        var text = NameBox.Text.Trim();
        // leer oder unveraendert = Standardname
        var label = text.Length == 0 || text == _items[i].DefaultLabel ? null : text;
        if (label == _items[i].Label) return;
        _items[i] = _items[i] with { Label = label };
        Save(i);
    }

    private void OnDefaults(object sender, RoutedEventArgs e)
    {
        var r = MessageBox.Show(Main, "Alle Einträge durch die Vorgabe ersetzen? Eigene Programme und Namen gehen dabei verloren.",
            "Knopf-Menü", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (r != MessageBoxResult.Yes) return;
        _items.Clear();
        _items.AddRange(KnobMenu.DefaultItems());
        Save(-1);
    }

    private void Add(MenuItemConfig item)
    {
        ApplyName();
        // hinter dem ausgewaehlten Eintrag einfuegen, sonst ans Ende
        var at = Selected >= 0 ? Selected + 1 : _items.Count;
        _items.Insert(at, item);
        Save(at);
        ItemList.ScrollIntoView(ItemList.SelectedItem);
    }

    private void OnAddProgram(object sender, RoutedEventArgs e)
    {
        if (ProgramPickerWindow.Pick(Main) is { } item) Add(item);
    }

    private void OnAdd(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = AddBtn, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };

        MenuItem Entry(string header, Action click)
        {
            var m = new MenuItem { Header = header };
            m.Click += (_, _) => click();
            return m;
        }

        MenuItem Group(string header, IEnumerable<MenuItemConfig> items)
        {
            var g = new MenuItem { Header = header };
            foreach (var i in items) g.Items.Add(Entry(i.Kind is MenuItemKind.HardwareEffects or MenuItemKind.LiveEffects
                ? i.DefaultLabel + " (Untermenü mit allen)" : i.DefaultLabel, () => Add(i)));
            return g;
        }

        menu.Items.Add(Group("Medien", Enum.GetValues<MediaCommand>().Select(MenuItemConfig.Media)));
        menu.Items.Add(Group("Lichteffekt", HardwareEffects.All
            .Select(x => new MenuItemConfig(MenuItemKind.HardwareEffect, x.Id.ToString())).Prepend(new(MenuItemKind.HardwareEffects))));
        menu.Items.Add(Group("Live-Effekt", App.LiveCtl.Effects
            .Select(x => new MenuItemConfig(MenuItemKind.LiveEffect, x.Name)).Prepend(new(MenuItemKind.LiveEffects))
            .Append(new(MenuItemKind.LiveEffect))));
        menu.Items.Add(Group("Windows", Enum.GetValues<SystemCommand>().Select(MenuItemConfig.System)));
        menu.IsOpen = true;
    }
}
