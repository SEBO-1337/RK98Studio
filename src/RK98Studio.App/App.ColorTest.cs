using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using RK98Studio.App.Controls;
using RK98Studio.Core.Model;

namespace RK98Studio.App;

/// <summary>
/// Entwicklerhilfe (--render Ordner --offline --colortest): prueft den Farbwaehler ohne Tastatur
/// und schreibt Bilder und color.txt.
/// </summary>
public partial class App
{
    private async Task ColorTest(MainWindow win, string dir)
    {
        var log = new List<string>();
        void Check(string what, bool ok, string detail = "") => log.Add($"{(ok ? "OK    " : "FEHLER")} {what}{(detail.Length > 0 ? " – " + detail : "")}");

        async Task Shot(string name)
        {
            win.Offline.Visibility = Visibility.Collapsed;
            await Task.Delay(400);
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            Snap(win, Path.Combine(dir, name));
        }

        // Die neue Seite gilt erst nach dem Layout als sichtbar
        async Task<T> Open<T>(string page) where T : UserControl
        {
            win.Navigate(page);
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            return (T)win.CurrentPage!;
        }

        // ---------- Verhalten ----------
        var live = await Open<Pages.LivePage>("live");
        live.SelectForTest("Tipp-Reaktion");
        await Shot("farbe-live.png");
        var picker = Descendants<ColorPicker>(live).First();
        var surfaces = Descendants<FrameworkElement>(picker).Where(x => x.GetType().DeclaringType == typeof(ColorPicker)).ToList();
        var (field, hue) = (surfaces[0], surfaces[1]);
        var hex = Descendants<TextBox>(picker).First();
        var events = 0;
        picker.ColorPicked += _ => events++;

        // Wie ein Mausklick an der Stelle (Anteile 0..1 der Flaeche)
        static void Click(FrameworkElement s, double x, double y) =>
            s.GetType().GetMethod("MoveTo", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(s, [new Point(x * s.ActualWidth, y * s.ActualHeight)]);

        picker.Color = new Rgb(255, 0, 0);
        Check("Setzen per Code meldet nichts", events == 0);
        Click(hue, 0.5, 0.5);
        Check("Mitte des Farbton-Balkens ist Cyan", picker.Color == new Rgb(0, 255, 255), picker.Color.Hex);
        Click(field, 1, 0.5);
        Check("rechts Mitte ist halbe Helligkeit", picker.Color == new Rgb(0, 128, 128), picker.Color.Hex);
        Check("Hex-Feld folgt", hex.Text == picker.Color.Hex, hex.Text);
        Check("Live-Effekt übernimmt die Farbe", LiveCtl.Reactive.Color == picker.Color, LiveCtl.Reactive.Color.Hex);
        Click(field, 0, 1);
        Check("unten links ist Schwarz", picker.Color.IsBlack, picker.Color.Hex);
        Click(field, 5, -5);
        Check("Farbton überlebt Schwarz, Ziehen über den Rand wird begrenzt", picker.Color == new Rgb(0, 255, 255), picker.Color.Hex);
        Click(hue, 1, 0.5);
        Check("rechtes Ende des Balkens ist Rot", picker.Color == new Rgb(255, 0, 0), picker.Color.Hex);
        events = 0;
        Click(hue, 1, 0.5);
        Check("gleiche Farbe meldet nichts", events == 0);
        void Enter(string text)
        {
            hex.Text = text;
            hex.RaiseEvent(new RoutedEventArgs(UIElement.LostFocusEvent, hex));
        }
        Enter("#B12704");
        Check("Hex-Eingabe wird übernommen", picker.Color == new Rgb(0xB1, 0x27, 0x04) && events == 1, picker.Color.Hex);
        Enter("quatsch");
        Check("ungültige Eingabe wird zurückgesetzt", hex.Text == "#B12704" && events == 1, hex.Text);

        // ---------- Bilder ----------
        async Task Shots(string suffix)
        {
            var page = await Open<Pages.LightingPage>("lighting");
            page.ShowSampleForTest(2, new Rgb(0xFF, 0x4A, 0x1E));
            await Shot($"farbe-effekt{suffix}.png");
            page.ShowSampleForTest(3, Rgb.White);
            await Shot($"farbe-ohne{suffix}.png");
            page.ShowSampleForTest(HardwareEffects.CustomId, Rgb.White);
            await Shot($"farbe-malen{suffix}.png");
            win.Navigate("live");
            await Shot($"farbe-live{suffix}.png");
        }
        await Shots("");
        (win.Width, win.Height) = (win.MinWidth, win.MinHeight);
        await Shots("-klein");
        await File.WriteAllLinesAsync(Path.Combine(dir, "color.txt"), log);
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var c = VisualTreeHelper.GetChild(root, i);
            if (c is T t) yield return t;
            foreach (var d in Descendants<T>(c)) yield return d;
        }
    }
}
