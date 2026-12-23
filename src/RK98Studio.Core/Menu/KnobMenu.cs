using System.Text.Json.Serialization;
using RK98Studio.Core.Model;

namespace RK98Studio.Core.Menu;

/// <summary>Was ein Eintrag im Knopf-Menue tut.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<MenuItemKind>))]
public enum MenuItemKind
{
    /// <summary>Medientaste; Arg = Name aus <see cref="MediaCommand"/>.</summary>
    Media,
    /// <summary>Untermenue mit allen eingebauten Lichteffekten.</summary>
    HardwareEffects,
    /// <summary>Untermenue mit allen Live-Effekten und „Aus“.</summary>
    LiveEffects,
    /// <summary>Ein bestimmter eingebauter Lichteffekt; Arg = Effekt-ID.</summary>
    HardwareEffect,
    /// <summary>Ein bestimmter Live-Effekt; Arg = Name, leer = aus.</summary>
    LiveEffect,
    /// <summary>Programm, Datei, Ordner oder Webseite oeffnen; Arg = Pfad oder Adresse.</summary>
    Open,
    /// <summary>Windows- oder App-Funktion; Arg = Name aus <see cref="SystemCommand"/>.</summary>
    System,
    /// <summary>Menue schliessen (wird immer automatisch angehaengt).</summary>
    Close,
}

public enum MediaCommand { Mute, PlayPause, Next, Previous, Stop }

public enum SystemCommand { Screenshot, TaskView, Lock, OpenStudio }

/// <summary>Ein Eintrag, wie er in den App-Einstellungen gespeichert wird.</summary>
public sealed record MenuItemConfig(MenuItemKind Kind, string Arg = "", string? Label = null)
{
    public static MenuItemConfig Media(MediaCommand c) => new(MenuItemKind.Media, c.ToString());
    public static MenuItemConfig System(SystemCommand c) => new(MenuItemKind.System, c.ToString());

    /// <summary>Anzeigename: eigener Name, sonst ein passender Standardname.</summary>
    [JsonIgnore]
    public string DisplayLabel => string.IsNullOrWhiteSpace(Label) ? DefaultLabel : Label.Trim();

    [JsonIgnore]
    public string DefaultLabel => Kind switch
    {
        MenuItemKind.Media => Enum.TryParse<MediaCommand>(Arg, out var m)
            ? m switch
            {
                MediaCommand.Mute => "Stumm",
                MediaCommand.PlayPause => "Wiedergabe/Pause",
                MediaCommand.Next => "Nächster Titel",
                MediaCommand.Previous => "Vorheriger Titel",
                _ => "Wiedergabe stoppen",
            }
            : "Medien",
        MenuItemKind.HardwareEffects => "Lichteffekt",
        MenuItemKind.LiveEffects => "Live-Effekt",
        MenuItemKind.HardwareEffect => "Licht: " + (byte.TryParse(Arg, out var id) ? HardwareEffects.Get(id)?.Name ?? Arg : Arg),
        MenuItemKind.LiveEffect => Arg.Length == 0 ? "Live-Effekt aus" : "Live: " + Arg,
        MenuItemKind.Open => OpenLabel(Arg),
        MenuItemKind.System => Enum.TryParse<SystemCommand>(Arg, out var s)
            ? s switch
            {
                SystemCommand.Screenshot => "Screenshot",
                SystemCommand.TaskView => "Alle Fenster",
                SystemCommand.Lock => "PC sperren",
                _ => "RK98 Studio öffnen",
            }
            : "System",
        _ => "Schließen",
    };

    /// <summary>Vorsilbe fuer Apps aus dem Startmenue (auch Store-Apps), gestartet ueber die Shell.</summary>
    public const string AppsFolderPrefix = @"shell:AppsFolder\";

    public static bool IsAppsFolder(string s) => s.StartsWith(AppsFolderPrefix, StringComparison.OrdinalIgnoreCase) && s.Length > AppsFolderPrefix.Length;

    /// <summary>Ist die Adresse eine Webseite? Nur http und https gelten, alles andere ist ein Pfad.</summary>
    public static bool IsWebAddress(string s) =>
        Uri.TryCreate(s, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps);

    private static string OpenLabel(string target)
    {
        if (IsWebAddress(target)) return new Uri(target).Host is var h && h.StartsWith("www.") ? h[4..] : h;
        if (IsAppsFolder(target))
        {
            // Name steht normalerweise im Label; sonst wenigstens etwas Lesbares
            var id = target[AppsFolderPrefix.Length..];
            var bang = id.LastIndexOf('!');
            if (bang >= 0) id = id[..bang];
            var dot = id.IndexOf('.');
            if (dot >= 0 && !id.Contains('\\')) id = id[(dot + 1)..].Split('_')[0];
            target = id;
        }
        var trimmed = target.TrimEnd('\\', '/');
        var name = Path.GetFileNameWithoutExtension(trimmed);
        return name.Length > 0 ? name : target;
    }
}

/// <summary>Ein Menuepunkt zur Laufzeit; mit <see cref="Children"/> ist er ein Untermenue.</summary>
public sealed record MenuNode(string Label, MenuItemConfig Action, IReadOnlyList<MenuNode>? Children = null, bool Checked = false)
{
    public bool IsBack { get; init; }
}

public static class KnobMenu
{
    /// <summary>
    /// „Stumm“ steht vorn: Der Knopf macht ab Werk beim Druecken stumm, mit Menue geht das durch zweimal Druecken.
    /// </summary>
    public static List<MenuItemConfig> DefaultItems() =>
    [
        MenuItemConfig.Media(MediaCommand.Mute),
        MenuItemConfig.Media(MediaCommand.PlayPause),
        MenuItemConfig.Media(MediaCommand.Next),
        MenuItemConfig.Media(MediaCommand.Previous),
        new(MenuItemKind.HardwareEffects),
        new(MenuItemKind.LiveEffects),
        MenuItemConfig.System(SystemCommand.Screenshot),
        MenuItemConfig.System(SystemCommand.OpenStudio),
    ];

    /// <summary>Baut das Menue. Der aktive Licht- bzw. Live-Effekt bekommt einen Haken.</summary>
    /// <param name="activeHardware">aktiver Effekt der Tastatur, null = unbekannt</param>
    /// <param name="activeLive">laufender Live-Effekt, null = keiner</param>
    public static List<MenuNode> Build(IEnumerable<MenuItemConfig> items, IEnumerable<string> liveEffects,
        byte? activeHardware, string? activeLive)
    {
        var live = liveEffects.ToList();
        var nodes = new List<MenuNode>();
        foreach (var i in items)
        {
            switch (i.Kind)
            {
                case MenuItemKind.HardwareEffects:
                    nodes.Add(new MenuNode(i.DisplayLabel, i, HardwareEffects.All
                        .Select(e => new MenuNode(e.Name, new MenuItemConfig(MenuItemKind.HardwareEffect, e.Id.ToString()),
                            Checked: activeLive == null && e.Id == activeHardware)).ToList()));
                    break;
                case MenuItemKind.LiveEffects:
                    nodes.Add(new MenuNode(i.DisplayLabel, i, live
                        .Select(n => new MenuNode(n, new MenuItemConfig(MenuItemKind.LiveEffect, n), Checked: n == activeLive))
                        .Append(new MenuNode("Aus", new MenuItemConfig(MenuItemKind.LiveEffect), Checked: activeLive == null))
                        .ToList()));
                    break;
                case MenuItemKind.Close:
                    break; // kommt unten immer genau einmal
                default:
                    nodes.Add(new MenuNode(i.DisplayLabel, i));
                    break;
            }
        }
        nodes.Add(new MenuNode("Schließen", new MenuItemConfig(MenuItemKind.Close)));
        return nodes;
    }
}

/// <summary>Auswahl und Untermenues – bedient wird nur mit „weiter“, „zurueck“ und „druecken“.</summary>
public sealed class MenuNavigator
{
    private readonly record struct Level(IReadOnlyList<MenuNode> Items, int Selected);

    private readonly Stack<Level> _parents = [];

    public MenuNavigator(IReadOnlyList<MenuNode> root)
    {
        if (root.Count == 0) throw new ArgumentException("Das Menü braucht mindestens einen Eintrag");
        Items = root;
    }

    public IReadOnlyList<MenuNode> Items { get; private set; }
    public int Selected { get; private set; }
    public int Depth => _parents.Count;

    /// <summary>Auswahl verschieben; am Ende geht es vorn weiter.</summary>
    public void Move(int delta) => Selected = ((Selected + delta) % Items.Count + Items.Count) % Items.Count;

    public void Select(int index)
    {
        if (index >= 0 && index < Items.Count) Selected = index;
    }

    /// <summary>
    /// Gewaehlten Punkt druecken. Untermenues und „Zurueck“ erledigt der Navigator selbst (Ergebnis null),
    /// sonst kommt die auszufuehrende Aktion zurueck.
    /// </summary>
    public MenuItemConfig? Press()
    {
        var node = Items[Selected];
        if (node.IsBack)
        {
            Back();
            return null;
        }
        if (node.Children is not { } children) return node.Action;

        _parents.Push(new Level(Items, Selected));
        Items = [new MenuNode("Zurück", node.Action) { IsBack = true }, .. children];
        // beim aktiven Eintrag starten, sonst beim ersten nach „Zurueck“
        var active = Items.ToList().FindIndex(n => n.Checked);
        Selected = active >= 0 ? active : Math.Min(1, Items.Count - 1);
        return null;
    }

    /// <summary>Eine Ebene zurueck; false, wenn schon ganz oben.</summary>
    public bool Back()
    {
        if (!_parents.TryPop(out var p)) return false;
        Items = p.Items;
        Selected = p.Selected;
        return true;
    }
}
