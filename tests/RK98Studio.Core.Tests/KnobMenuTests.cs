using System.Text.Json;
using RK98Studio.Core.Menu;
using RK98Studio.Core.Model;

namespace RK98Studio.Core.Tests;

public class KnobMenuTests
{
    private static readonly string[] Live = ["Feuer", "Regenbogenwelle"];

    private static MenuNavigator Nav(byte? hw = 7, string? live = null) =>
        new(KnobMenu.Build(KnobMenu.DefaultItems(), Live, hw, live));

    [Fact]
    public void Drehen_laeuft_an_beiden_Enden_herum()
    {
        var n = Nav();
        Assert.Equal(0, n.Selected);
        n.Move(-1);
        Assert.Equal(n.Items.Count - 1, n.Selected);
        Assert.Equal("Schließen", n.Items[n.Selected].Label);
        n.Move(1);
        Assert.Equal(0, n.Selected);
        n.Move(-3 * n.Items.Count - 1);
        Assert.Equal(n.Items.Count - 1, n.Selected);
    }

    [Fact]
    public void Zweimal_druecken_macht_stumm_wie_ab_Werk()
    {
        // 1. Druck oeffnet, 2. Druck fuehrt den ersten Eintrag aus
        Assert.Equal(MenuItemConfig.Media(MediaCommand.Mute), Nav().Press());
    }

    [Fact]
    public void Untermenue_startet_beim_aktiven_Effekt_und_kehrt_an_die_alte_Stelle_zurueck()
    {
        var n = Nav(hw: 7);
        n.Move(4);
        Assert.Equal("Lichteffekt", n.Items[n.Selected].Label);
        Assert.Null(n.Press());
        Assert.Equal(1, n.Depth);
        Assert.Equal(HardwareEffects.All.Count + 1, n.Items.Count);
        Assert.Equal("Wellenringe", n.Items[n.Selected].Label);

        n.Select(0);
        Assert.True(n.Items[0].IsBack);
        Assert.Null(n.Press());
        Assert.Equal(0, n.Depth);
        Assert.Equal(4, n.Selected);
        Assert.False(n.Back());
    }

    [Fact]
    public void Auswahl_im_Untermenue_liefert_den_Effekt()
    {
        var n = Nav(hw: null);
        n.Move(4);
        n.Press();
        Assert.Equal(1, n.Selected); // nichts aktiv: erster Effekt, nicht „Zurueck“
        Assert.Equal(new MenuItemConfig(MenuItemKind.HardwareEffect, "1"), n.Press());
    }

    [Fact]
    public void Laufender_Live_Effekt_verdeckt_den_Haken_beim_Lichteffekt()
    {
        var nodes = KnobMenu.Build(KnobMenu.DefaultItems(), Live, 7, "Feuer");
        Assert.DoesNotContain(nodes.Single(x => x.Action.Kind == MenuItemKind.HardwareEffects).Children!, c => c.Checked);
        Assert.Equal("Feuer", nodes.Single(x => x.Action.Kind == MenuItemKind.LiveEffects).Children!.Single(c => c.Checked).Label);
    }

    [Fact]
    public void Schliessen_steht_genau_einmal_am_Ende_auch_ohne_Eintraege()
    {
        Assert.Equal("Schließen", Assert.Single(KnobMenu.Build([], Live, null, null)).Label);
        var twice = KnobMenu.Build([new(MenuItemKind.Close), MenuItemConfig.Media(MediaCommand.Mute)], Live, null, null);
        Assert.Equal(["Stumm", "Schließen"], twice.Select(n => n.Label));
    }

    [Theory]
    [InlineData(@"C:\Program Files\Spotify\Spotify.exe", "Spotify")]
    [InlineData(@"C:\Users\x\Bilder\", "Bilder")]
    [InlineData(@"D:\", @"D:\")]
    [InlineData("https://www.twitch.tv/directory", "twitch.tv")]
    public void Name_fuer_Programme_und_Webseiten(string target, string label) =>
        Assert.Equal(label, new MenuItemConfig(MenuItemKind.Open, target).DisplayLabel);

    [Fact]
    public void Eigener_Name_gewinnt_und_uebersteht_das_Speichern()
    {
        var items = new List<MenuItemConfig> { new(MenuItemKind.Open, @"C:\a.exe", "Mein Spiel"), new(MenuItemKind.LiveEffects) };
        var json = JsonSerializer.Serialize(items);
        Assert.Contains("\"Open\"", json);
        var back = JsonSerializer.Deserialize<List<MenuItemConfig>>(json)!;
        Assert.Equal(items, back);
        Assert.Equal("Mein Spiel", back[0].DisplayLabel);
    }

    [Fact]
    public void Ausloeser_ist_StrgAltF11_und_wird_als_Menue_beschriftet()
    {
        Assert.Equal(0x00050044u, KeyAction.OpenKnobMenu.Value);
        Assert.Equal("☰ Menü", KeyAction.OpenKnobMenu.ShortLabel());
        Assert.Contains("Knopf-Menü", KeyAction.OpenKnobMenu.Describe());
    }
}

public class LaunchKeysTests
{
    [Fact]
    public void Plaetze_sind_StrgAltShift_mit_F1_bis_F12()
    {
        Assert.Equal(0x0007003Au, LaunchKeys.Trigger(0).Value);  // [00 07 00 3A] = Strg+Shift+Alt+F1
        Assert.Equal(0x00070045u, LaunchKeys.Trigger(11).Value); // … F12
        Assert.Equal(0x70, LaunchKeys.VirtualKey(0));
        Assert.Equal(0x7B, LaunchKeys.VirtualKey(11));
        Assert.Throws<ArgumentOutOfRangeException>(() => LaunchKeys.Trigger(12));
    }

    [Fact]
    public void Platz_wird_erkannt_aber_nicht_bei_aehnlichen_Kombinationen()
    {
        for (var i = 0; i < LaunchKeys.SlotCount; i++) Assert.Equal(i, LaunchKeys.SlotOf(LaunchKeys.Trigger(i)));
        Assert.Null(LaunchKeys.SlotOf(KeyAction.OpenKnobMenu));                // Strg+Alt+F11 ohne Shift
        Assert.Null(LaunchKeys.SlotOf(KeyAction.Key(0x3A)));                    // nur F1
        Assert.Null(LaunchKeys.SlotOf(KeyAction.Key(0x46, LaunchKeys.Modifiers))); // Druck
        Assert.Null(LaunchKeys.SlotOf(KeyAction.Consumer(0x3A)));
    }

    [Fact]
    public void Freie_und_benutzte_Plaetze()
    {
        KeyAction[] l0 = [KeyAction.Key(4), LaunchKeys.Trigger(0), LaunchKeys.Trigger(2)];
        KeyAction[] l1 = [LaunchKeys.Trigger(2), LaunchKeys.Trigger(5)];
        Assert.Equal([0, 2, 5], LaunchKeys.UsedSlots(l0, l1).Order());
        Assert.Equal(1, LaunchKeys.FreeSlot([0, 2, 5]));
        Assert.Null(LaunchKeys.FreeSlot(Enumerable.Range(0, LaunchKeys.SlotCount)));
    }

    [Theory]
    [InlineData(@"shell:AppsFolder\SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify", "SpotifyMusic")]
    [InlineData(@"shell:AppsFolder\Microsoft.WindowsCalculator_8wekyb3d8bbwe!App", "WindowsCalculator")]
    [InlineData(@"shell:AppsFolder\{6D809377-6AF0-444B-8957-A3773F02200E}\Steam\steam.exe", "steam")]
    public void Startmenue_Apps_bekommen_einen_lesbaren_Ersatznamen(string target, string label)
    {
        Assert.True(MenuItemConfig.IsAppsFolder(target));
        Assert.Equal(label, new MenuItemConfig(MenuItemKind.Open, target).DisplayLabel);
        Assert.Equal("Spotify", new MenuItemConfig(MenuItemKind.Open, target, "Spotify").DisplayLabel);
    }

    [Fact]
    public void Nur_echte_Startmenue_Adressen_gelten()
    {
        Assert.False(MenuItemConfig.IsAppsFolder(@"shell:AppsFolder\"));
        Assert.False(MenuItemConfig.IsAppsFolder(@"shell:Startup"));
        Assert.False(MenuItemConfig.IsAppsFolder(@"C:\shell:AppsFolder\x"));
    }
}

public class ChooseSlotTests
{
    private static MenuItemConfig Prog(string path) => new(MenuItemKind.Open, path);

    private static KeyAction[][] Layers(params (int Layer, int Index, KeyAction Action)[] keys)
    {
        KeyAction[][] l = [new KeyAction[10], new KeyAction[10]];
        foreach (var (layer, index, action) in keys) l[layer][index] = action;
        return l;
    }

    [Fact]
    public void Gleiches_Programm_teilt_sich_den_Platz()
    {
        var programs = new Dictionary<int, MenuItemConfig> { [4] = Prog(@"C:\a.exe") };
        var layers = Layers((0, 1, LaunchKeys.Trigger(4)));
        Assert.Equal(4, LaunchKeys.ChooseSlot(@"c:\A.EXE", programs, layers, 1, 2));
    }

    [Fact]
    public void Neues_Programm_bekommt_den_kleinsten_freien_Platz()
    {
        var programs = new Dictionary<int, MenuItemConfig> { [0] = Prog("a"), [1] = Prog("b") };
        var layers = Layers((0, 1, LaunchKeys.Trigger(0)), (1, 5, LaunchKeys.Trigger(1)));
        Assert.Equal(2, LaunchKeys.ChooseSlot("c", programs, layers, 0, 3));
    }

    [Fact]
    public void Eigener_Platz_der_Taste_wird_frei_und_alte_Eintraege_werden_geschont()
    {
        // Taste 3 hat Platz 0 und bekommt ein anderes Programm; Platz 1 hat noch einen alten Eintrag
        var programs = new Dictionary<int, MenuItemConfig> { [0] = Prog("a"), [1] = Prog("b") };
        var layers = Layers((0, 3, LaunchKeys.Trigger(0)));
        Assert.Equal(2, LaunchKeys.ChooseSlot("c", programs, layers, 0, 3));
    }

    [Fact]
    public void Ohne_unbenutzten_Platz_wird_ein_alter_Eintrag_ueberschrieben_sonst_null()
    {
        var programs = Enumerable.Range(0, LaunchKeys.SlotCount).ToDictionary(i => i, i => Prog("p" + i));
        var layers = Layers((0, 0, LaunchKeys.Trigger(0)));
        Assert.Equal(1, LaunchKeys.ChooseSlot("neu", programs, layers, 1, 0));

        KeyAction[][] full = [Enumerable.Range(0, LaunchKeys.SlotCount).Select(LaunchKeys.Trigger).ToArray(), []];
        Assert.Null(LaunchKeys.ChooseSlot("neu", programs, full, 1, 0));
        // die Taste, die selbst einen Platz hat, darf ihn weiterverwenden
        Assert.Equal(5, LaunchKeys.ChooseSlot("neu", programs, full, 0, 5));
    }
}
