using RK98Studio.Core.Layout;
using RK98Studio.Core.Model;
using RK98Studio.Core.Protocol;

namespace RK98Studio.Core.Tests;

/// <summary>
/// Prueft die Kodierung gegen echte Bytes aus dem Mitschnitt der RK-Software (docs/research/capture.jsonl).
/// </summary>
public class ProtocolTests
{
    private static byte[] Hex(string s) => Convert.FromHexString(s.Replace(" ", ""));

    [Fact]
    public void Paketkopf_entspricht_dem_Mitschnitt()
    {
        // SET r9 cmd=84 len=128 aus dem Mitschnitt: 09 84 00 00 01 00 80 00 ...
        var p = R98Packet.Build(0x84, 0, 0, 128);
        Assert.Equal(520, p.Length);
        Assert.Equal(Hex("09 84 00 00 01 00 80 00"), p[..8]);
        Assert.All(p[8..], b => Assert.Equal(0, b));
    }

    [Fact]
    public void Makros_werden_byte_genau_wie_von_der_RK_Software_kodiert()
    {
        // „Test“: H↓ 125 ms, H↑ 547 ms, I↓ 140 ms, I↑ – und „Zwei“: J↓ 30 ms, J↑
        var macros = new List<Macro>
        {
            new()
            {
                Name = "Test",
                Events = [new(true, 0x0B, 125), new(false, 0x0B, 547), new(true, 0x0C, 140), new(false, 0x0C, 0)],
            },
            new() { Name = "Zwei", Events = [new(true, 0x0D, 30), new(false, 0x0D, 0)] },
        };
        var expected = Hex("08 00 19 00 21 00 11 00" +
                           "08 54 00 65 00 73 00 74 00 00 00 7d 0b 80 02 23 0b 00 00 8c 0c 80 00 00 0c" +
                           "08 5a 00 77 00 65 00 69 00 00 00 1e 0d 80 00 00 0d");
        Assert.Equal(expected, MacroCodec.Encode(macros));
    }

    [Fact]
    public void Makros_lassen_sich_zuruecklesen()
    {
        var buf = Hex("04 00 19 00 08 54 00 65 00 73 00 74 00 00 00 7d 0b 80 02 23 0b 00 00 8c 0c 80 00 00 0c")
            .Concat(new byte[483]).ToArray();
        var m = Assert.Single(MacroCodec.Decode(buf));
        Assert.Equal("Test", m.Name);
        Assert.Equal(4, m.Events.Count);
        Assert.Equal(new MacroEvent(false, 0x0B, 547), m.Events[1]);
    }

    [Fact]
    public void Leere_oder_ungueltige_Makrodaten_ergeben_keine_Makros()
    {
        Assert.Empty(MacroCodec.Decode(new byte[512]));
        Assert.Empty(MacroCodec.Decode(Enumerable.Repeat((byte)0xFF, 512).ToArray()));
        Assert.Equal(new byte[4], MacroCodec.Encode([]));
    }

    [Fact]
    public void Zu_grosse_Makros_werden_abgelehnt()
    {
        var big = new Macro { Name = "Lang", Events = [.. Enumerable.Range(0, 130).Select(_ => new MacroEvent(true, 4, 10))] };
        Assert.Throws<InvalidOperationException>(() => MacroCodec.Encode([big]));
    }

    [Fact]
    public void Makro_Zuweisungen_entsprechen_dem_Mitschnitt()
    {
        Assert.Equal(0x03010300u, KeyAction.Macro(0, MacroRepeatMode.Count, 3).Value);
        Assert.Equal(0x03040100u, KeyAction.Macro(0, MacroRepeatMode.WhileHeld).Value);
        Assert.Equal(0x03020100u, KeyAction.Macro(0, MacroRepeatMode.UntilPressedAgain).Value);
        Assert.Equal(0x03010301u, KeyAction.Macro(1, MacroRepeatMode.Count, 3).Value);
    }

    [Fact]
    public void Tastenbelegung_kodiert_vier_Byte_je_Platz()
    {
        var map = R98ProLayout.DefaultLayer();
        map[9] = KeyAction.Key(0x05); // A -> B, wie im Test mit der RK-Software
        var bytes = R98Packet.EncodeKeymap(map);
        Assert.Equal(504, bytes.Length);
        Assert.Equal(Hex("00 00 00 29 00 00 00 35 00 00 00 2b 00 00 00 39 00 02 00 00 00 01 00 00"), bytes[..24]);
        Assert.Equal(Hex("00 00 00 05"), bytes[36..40]);
        Assert.Equal(map, R98Packet.DecodeKeymap(bytes));
    }

    [Fact]
    public void Werksbelegung_ist_vollstaendig()
    {
        var map = R98ProLayout.DefaultLayer();
        Assert.Equal(102, map.Count(a => !a.IsNone)); // so viele Eintraege las 0x83 von der Tastatur
        Assert.Equal(KeyActionType.Fn, map[R98ProLayout.FnKey].Kind);
        Assert.Equal(34, R98ProLayout.DefaultFnLayer().Count(a => !a.IsNone));
        foreach (var k in R98ProLayout.Keys)
            Assert.False(map[k.Index].IsNone, $"Taste {k.Label} ({k.Index}) hat keine Werksbelegung");
    }

    [Fact]
    public void Einstellungsblock_liest_und_setzt_bekannte_Felder()
    {
        // Ausschnitt des echten Blocks: Effekt 7, Effekt 2 mit Helligkeit 20, Tempo 3, Farbmix
        var raw = new byte[128];
        raw[33] = 0x07;
        raw[87] = 0x14;
        raw[88] = 0x37;
        raw[126] = 0x5A;
        raw[127] = 0xA5;
        var s = new LightingSettings(raw);
        Assert.True(s.LooksValid);
        Assert.Equal(7, s.ActiveEffect);
        Assert.Equal(4, s.GetBrightnessLevel(2));
        Assert.Equal(3, s.GetSpeed(2));
        Assert.True(s.GetColorMix(2));

        // wie im Mitschnitt: Helligkeit 5, Tempo 4, feste Farbe -> 05 40
        s.SetBrightnessLevel(2, 1);
        s.SetSpeed(2, 4);
        s.SetColorMix(2, false);
        var o = s.ToArray();
        Assert.Equal(0x05, o[87]);
        Assert.Equal(0x40, o[88]);
        Assert.Equal(raw.Where((_, i) => i is not 87 and not 88), o.Where((_, i) => i is not 87 and not 88));
    }

    [Fact]
    public void Effektfarbe_liegt_bei_id_mal_21()
    {
        var raw = new byte[420];
        var c = new EffectColors(raw);
        c.SetColor(2, new Rgb(0, 0, 255)); // Blau fuer „Atmen“ wie im Mitschnitt ([42..44])
        var o = c.ToArray();
        Assert.Equal(new byte[] { 0, 0, 255 }, o[42..45]);
    }

    [Fact]
    public void Live_Bild_ist_GRB_und_eigene_Farben_planar()
    {
        var leds = new Rgb[126];
        leds[0] = new Rgb(1, 2, 3);
        leds[125] = new Rgb(4, 5, 6);
        var live = R98Packet.EncodeLiveFrame(leds);
        Assert.Equal(new byte[] { 2, 1, 3 }, live[..3]);
        Assert.Equal(new byte[] { 5, 4, 6 }, live[375..378]);

        var planar = R98Packet.EncodePlanar(leds);
        Assert.Equal(1, planar[0]);
        Assert.Equal(2, planar[126]);
        Assert.Equal(3, planar[252]);
        Assert.Equal(leds, R98Packet.DecodePlanar(planar));
    }

    [Fact]
    public void Scancodes_finden_die_richtige_LED()
    {
        Assert.Equal(9, R98ProLayout.IndexFromScanCode(0x1E, false));   // A
        Assert.Equal(38, R98ProLayout.IndexFromScanCode(0x15, false));  // Z (deutsch)
        Assert.Equal(16, R98ProLayout.IndexFromScanCode(0x2C, false));  // Y (deutsch)
        Assert.Equal(112, R98ProLayout.IndexFromScanCode(0x1C, true));  // Ziffernblock-Enter
        Assert.Equal(81, R98ProLayout.IndexFromScanCode(0x1C, false));  // Enter
        Assert.Equal(53, R98ProLayout.IndexFromScanCode(0x38, true));   // AltGr
    }
}
