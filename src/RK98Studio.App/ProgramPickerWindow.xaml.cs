using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using RK98Studio.App.Services;
using RK98Studio.Core.Menu;

namespace RK98Studio.App;

/// <summary>Zeile im Programmwaehler; das Symbol kommt nach, sobald die Shell es geliefert hat.</summary>
public sealed class AppRow(InstalledApp app) : INotifyPropertyChanged
{
    private ImageSource? _image = ShellIcons.Cached(app.Target);

    public InstalledApp App { get; } = app;
    public string Name => App.Name;

    public ImageSource? Image
    {
        get => _image;
        set
        {
            _image = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Image)));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

/// <summary>Programm, Datei, Ordner oder Webseite auswaehlen – fuer das Knopf-Menue und fuer Programmtasten.</summary>
public partial class ProgramPickerWindow : Window
{
    private List<AppRow> _all = [];

    public MenuItemConfig? Result { get; private set; }

    public ProgramPickerWindow()
    {
        InitializeComponent();
        Loaded += async (_, _) =>
        {
            Search.Focus();
            await LoadAsync();
        };
    }

    /// <summary>Zeigt den Dialog; null = abgebrochen.</summary>
    public static MenuItemConfig? Pick(Window owner)
    {
        var w = new ProgramPickerWindow { Owner = owner };
        return w.ShowDialog() == true ? w.Result : null;
    }

    private async Task LoadAsync()
    {
        try
        {
            _all = (await InstalledApps.LoadAsync()).Select(a => new AppRow(a)).ToList();
            Status.Visibility = Visibility.Collapsed;
            ApplyFilter();
        }
        catch (Exception ex)
        {
            Status.Text = "Die Programmliste konnte nicht gelesen werden (" + ex.Message + ").\nÜber „Datei …“ geht es trotzdem.";
            return;
        }
        // Symbole der Reihe nach nachladen; die oberen Zeilen kommen zuerst
        foreach (var row in _all.Where(r => r.Image == null))
        {
            if (!IsVisible && IsLoaded) break;
            row.Image = await ShellIcons.GetAsync(row.App.Target);
        }
    }

    private void OnSearch(object sender, TextChangedEventArgs e)
    {
        SearchHint.Visibility = Search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        var q = Search.Text.Trim();
        var rows = q.Length == 0
            ? _all
            // Treffer am Wortanfang zuerst: „co“ soll „Code“ vor „Discord“ bringen
            : _all.Where(r => r.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase))
                .OrderBy(r => r.Name.StartsWith(q, StringComparison.CurrentCultureIgnoreCase) ? 0
                    : r.Name.Contains(" " + q, StringComparison.CurrentCultureIgnoreCase) ? 1 : 2)
                .ToList();
        List.ItemsSource = rows;
        if (q.Length > 0 && rows.Count > 0) List.SelectedIndex = 0;
        if (List.SelectedItem != null) List.ScrollIntoView(List.SelectedItem);
        if (_all.Count > 0)
        {
            Status.Text = "Nichts gefunden. Steht das Programm nicht im Startmenü, geht es über „Datei …“.";
            Status.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private void OnSearchKey(object sender, KeyEventArgs e)
    {
        // Pfeiltasten im Suchfeld bewegen die Auswahl in der Liste
        var delta = e.Key switch { Key.Down => 1, Key.Up => -1, Key.PageDown => 8, Key.PageUp => -8, _ => 0 };
        if (delta == 0 || List.Items.Count == 0) return;
        List.SelectedIndex = Math.Clamp(List.SelectedIndex + delta, 0, List.Items.Count - 1);
        List.ScrollIntoView(List.SelectedItem);
        e.Handled = true;
    }

    private void OnSelection(object sender, SelectionChangedEventArgs e) => OkBtn.IsEnabled = List.SelectedItem != null;

    private void OnDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject d && ItemsControl.ContainerFromElement(List, d) is ListBoxItem) OnOk(sender, e);
    }

    private void OnOk(object sender, RoutedEventArgs e)
    {
        if (List.SelectedItem is not AppRow r) return;
        Done(new MenuItemConfig(MenuItemKind.Open, r.App.Target, r.Name));
    }

    private void Done(MenuItemConfig result)
    {
        Result = result;
        DialogResult = true;
    }

    private void OnFile(object sender, RoutedEventArgs e)
    {
        // DereferenceLinks aus: Verknuepfungen behalten ihre Startparameter
        var d = new OpenFileDialog
        {
            Title = "Programm oder Datei auswählen",
            Filter = "Programme und Verknüpfungen|*.exe;*.lnk;*.url;*.bat;*.cmd|Alle Dateien|*.*",
            DereferenceLinks = false,
        };
        if (d.ShowDialog(this) == true) Done(new MenuItemConfig(MenuItemKind.Open, d.FileName));
    }

    private void OnFolder(object sender, RoutedEventArgs e)
    {
        var d = new OpenFolderDialog { Title = "Ordner auswählen" };
        if (d.ShowDialog(this) == true) Done(new MenuItemConfig(MenuItemKind.Open, d.FolderName));
    }

    private void OnWebsite(object sender, RoutedEventArgs e)
    {
        if (AskWebsite(this) is { } url) Done(new MenuItemConfig(MenuItemKind.Open, url));
    }

    /// <summary>Kleiner Dialog fuer eine Webadresse; null = abgebrochen.</summary>
    public static string? AskWebsite(Window owner)
    {
        var box = new TextBox { Text = "https://", MinWidth = 380 };
        var ok = new Button { Content = "Hinzufügen", IsDefault = true, Style = (Style)owner.FindResource("AccentButton"), Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = "Abbrechen", IsCancel = true };
        var hint = new TextBlock { Text = "Adresse der Webseite", Style = (Style)owner.FindResource("Hint"), Margin = new Thickness(0, 0, 0, 6) };
        var dlg = new Window
        {
            Title = "Webseite",
            Owner = owner,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            SizeToContent = SizeToContent.WidthAndHeight,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            Background = (Brush)owner.FindResource("BgBrush"),
            Content = new StackPanel
            {
                Margin = new Thickness(20),
                Children =
                {
                    hint, box,
                    new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 16, 0, 0), Children = { ok, cancel } },
                },
            },
        };
        string? address = null;
        ok.Click += (_, _) =>
        {
            var text = box.Text.Trim();
            if (!text.Contains("://")) text = "https://" + text;
            if (!MenuItemConfig.IsWebAddress(text))
            {
                hint.Text = "Das ist keine gültige Webadresse, z. B. https://www.beispiel.de";
                hint.Foreground = (Brush)owner.FindResource("WarnBrush");
                return;
            }
            address = text;
            dlg.DialogResult = true;
        };
        dlg.Loaded += (_, _) =>
        {
            box.Focus();
            box.CaretIndex = box.Text.Length;
        };
        return dlg.ShowDialog() == true ? address : null;
    }
}
