using RK98Studio.Core.Hid;
using RK98Studio.Core.Layout;
using RK98Studio.Core.Model;

namespace RK98Studio.Core.Protocol;

public sealed class KeyboardNotFoundException(string message) : Exception(message);

/// <summary>
/// Verbindung zur RK R98Pro (258A:0215) ueber Feature-Report 9.
/// Alle Zugriffe laufen nacheinander (eine Sperre), weil Anfrage und Antwort zusammengehoeren.
/// </summary>
public sealed class R98Keyboard : IDisposable
{
    public const ushort VendorId = 0x258A;
    public const ushort ProductId = 0x0215;

    /// <summary>Wartezeit zwischen Leseanfrage und Abholen der Antwort (RK-Software: 100–230 ms).</summary>
    private static readonly TimeSpan ReadDelay = TimeSpan.FromMilliseconds(120);

    /// <summary>Pause nach Schreibbefehlen, die im Flash landen.</summary>
    private static readonly TimeSpan FlashWriteDelay = TimeSpan.FromMilliseconds(150);

    private readonly HidDevice _dev;
    private readonly object _lock = new();

    public string DevicePath => _dev.Path;

    private R98Keyboard(HidDevice dev) => _dev = dev;

    /// <summary>Sucht die Konfigurations-Schnittstelle (Vendor-Page, Feature-Report 520 Byte).</summary>
    public static string? FindPath()
    {
        var hits = HidDevice.Enumerate(VendorId, ProductId)
            .Where(i => i.UsagePage >= 0xFF00 && i.FeatureLength == R98Packet.ReportLength)
            .ToList();
        return hits.Count == 1 ? hits[0].Path : null;
    }

    public static R98Keyboard Open()
    {
        var path = FindPath() ?? throw new KeyboardNotFoundException(
            "RK R98Pro nicht gefunden. Ist sie per USB-Kabel verbunden (nicht per Funk)?");
        return new R98Keyboard(HidDevice.Open(path));
    }

    // ---------------- Grundoperationen ----------------

    private byte[] Read(byte cmd, byte sub, int profile, int length, TimeSpan? delay = null)
    {
        lock (_lock)
        {
            var readCmd = (byte)(cmd | R98Command.ReadFlag);
            for (var attempt = 0; ; attempt++)
            {
                _dev.SetFeature(R98Packet.Build(readCmd, sub, profile, length));
                Thread.Sleep(delay ?? ReadDelay);
                var resp = _dev.GetFeature(R98Packet.ReportId, R98Packet.ReportLength);
                if (resp[1] == readCmd && resp[2] == sub)
                    return R98Packet.Payload(resp, length).ToArray();
                if (attempt >= 2)
                    throw new IOException($"Unerwartete Antwort der Tastatur (Befehl {resp[1]:X2} statt {readCmd:X2}).");
            }
        }
    }

    private void Write(byte cmd, byte sub, int profile, ReadOnlySpan<byte> payload, bool flash = true)
    {
        lock (_lock)
        {
            _dev.SetFeature(R98Packet.Build(cmd, sub, profile, payload.Length, payload));
            if (flash) Thread.Sleep(FlashWriteDelay);
        }
    }

    // ---------------- Befehle ----------------

    /// <summary>Handshake wie die RK-Software; liefert die Rohantwort.</summary>
    public byte[] Handshake() => Read(0x02, 1, 0, 10, TimeSpan.FromMilliseconds(300));

    public LightingSettings ReadSettings(int profile = 0) => new(Read(R98Command.Settings, 0, profile, LightingSettings.Length));

    public void WriteSettings(LightingSettings s, int profile = 0)
    {
        if (!s.LooksValid) throw new InvalidOperationException("Einstellungsblock ist unplausibel, Schreiben abgebrochen.");
        Write(R98Command.Settings, 0, profile, s.ToArray());
    }

    public EffectColors ReadEffectColors(int profile = 0) => new(Read(R98Command.EffectColors, 0, profile, EffectColors.Length));

    public void WriteEffectColors(EffectColors c, int profile = 0) => Write(R98Command.EffectColors, 0, profile, c.ToArray());

    public Rgb[] ReadCustomColors(int profile = 0) =>
        R98Packet.DecodePlanar(Read(R98Command.CustomColors, 0, profile, R98Packet.ColorLength));

    public void WriteCustomColors(IReadOnlyList<Rgb> leds, int profile = 0) =>
        Write(R98Command.CustomColors, 0, profile, R98Packet.EncodePlanar(leds));

    /// <summary>Live-Bild, wird nicht gespeichert. Etwa alle 33 ms senden, spaetestens alle 250 ms.</summary>
    public void WriteLiveFrame(IReadOnlyList<Rgb> leds) =>
        Write(R98Command.LiveFrame, 0, 0, R98Packet.EncodeLiveFrame(leds), flash: false);

    public KeyAction[] ReadKeymap(int layer, int profile = 0) =>
        R98Packet.DecodeKeymap(Read(R98Command.Keymap, (byte)layer, profile, R98Packet.KeymapLength));

    public void WriteKeymap(int layer, IReadOnlyList<KeyAction> actions, int profile = 0)
    {
        if (layer is < 0 or > 3) throw new ArgumentOutOfRangeException(nameof(layer));
        Write(R98Command.Keymap, (byte)layer, profile, R98Packet.EncodeKeymap(actions));
    }

    public List<Macro> ReadMacros(int profile = 0) =>
        MacroCodec.Decode(Read(R98Command.Macros, 0, profile, MacroCodec.Capacity));

    public void WriteMacros(IReadOnlyList<Macro> macros, int profile = 0) =>
        Write(R98Command.Macros, 0, profile, MacroCodec.Encode(macros));

    // ---------------- Komfort ----------------

    /// <summary>Alles einlesen, was die App kennt – z. B. fuer eine Sicherung.</summary>
    public KeyboardSnapshot ReadAll(int profile = 0) => new()
    {
        Settings = ReadSettings(profile).ToArray(),
        EffectColors = ReadEffectColors(profile).ToArray(),
        CustomColors = R98Packet.EncodePlanar(ReadCustomColors(profile)),
        Keymaps = [.. Enumerable.Range(0, 4).Select(l => R98Packet.EncodeKeymap(ReadKeymap(l, profile)))],
        Macros = MacroCodec.Encode(ReadMacros(profile)),
    };

    public void WriteAll(KeyboardSnapshot s, int profile = 0)
    {
        var settings = new LightingSettings(s.Settings);
        WriteSettings(settings, profile);
        WriteEffectColors(new EffectColors(s.EffectColors), profile);
        WriteCustomColors(R98Packet.DecodePlanar(s.CustomColors), profile);
        for (var l = 0; l < s.Keymaps.Length && l < 4; l++)
            WriteKeymap(l, R98Packet.DecodeKeymap(s.Keymaps[l]), profile);
        WriteMacros(MacroCodec.Decode(s.Macros), profile);
    }

    public void Dispose() => _dev.Dispose();
}

/// <summary>Rohzustand der Tastatur fuer Sicherung/Wiederherstellung (als JSON speicherbar).</summary>
public sealed class KeyboardSnapshot
{
    public string Device { get; set; } = "258A:0215";
    public DateTime Created { get; set; } = DateTime.Now;
    public byte[] Settings { get; set; } = [];
    public byte[] EffectColors { get; set; } = [];
    public byte[] CustomColors { get; set; } = [];
    public byte[][] Keymaps { get; set; } = [];
    public byte[] Macros { get; set; } = [];
}
