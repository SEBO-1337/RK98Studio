using RK98Studio.Core.Layout;
using RK98Studio.Core.Model;

namespace RK98Studio.Core.Protocol;

/// <summary>Befehlscodes von Feature-Report 9. Lesebefehle = Schreibbefehl | 0x80.</summary>
public static class R98Command
{
    public const byte Handshake = 0x82;
    public const byte Keymap = 0x03;
    public const byte Settings = 0x04;
    public const byte Macros = 0x05;
    public const byte CustomColors = 0x06;
    public const byte LiveFrame = 0x08;
    public const byte EffectColors = 0x0A;
    public const byte ReadFlag = 0x80;
}

/// <summary>Baut und zerlegt die 520-Byte-Pakete (Report-ID 9 + 519 Byte).</summary>
public static class R98Packet
{
    public const byte ReportId = 0x09;
    public const int ReportLength = 520;
    public const int HeaderLength = 7;
    public const int MaxPayload = ReportLength - 1 - HeaderLength; // 512

    public const int KeymapLength = R98ProLayout.SlotCount * 4;  // 504
    public const int ColorLength = R98ProLayout.SlotCount * 3;   // 378

    public static byte[] Build(byte cmd, byte sub, int profile, int length, ReadOnlySpan<byte> payload = default)
    {
        if (length > MaxPayload || payload.Length > MaxPayload)
            throw new ArgumentOutOfRangeException(nameof(length), "Payload too long");
        var p = new byte[ReportLength];
        p[0] = ReportId;
        p[1] = cmd;
        p[2] = sub;
        p[3] = (byte)(profile & 3);
        p[4] = 1; // Paketanzahl
        p[5] = 0; // Paketindex
        p[6] = (byte)length;
        p[7] = (byte)(length >> 8);
        payload.CopyTo(p.AsSpan(1 + HeaderLength));
        return p;
    }

    /// <summary>Nutzdaten einer Antwort (ab Byte 8).</summary>
    public static ReadOnlySpan<byte> Payload(byte[] response, int length) => response.AsSpan(1 + HeaderLength, length);

    public static byte[] EncodeKeymap(IReadOnlyList<KeyAction> actions)
    {
        if (actions.Count != R98ProLayout.SlotCount) throw new ArgumentException("A key mapping needs 126 entries");
        var b = new byte[KeymapLength];
        for (var i = 0; i < actions.Count; i++) actions[i].WriteTo(b.AsSpan(i * 4, 4));
        return b;
    }

    public static KeyAction[] DecodeKeymap(ReadOnlySpan<byte> data)
    {
        var a = new KeyAction[R98ProLayout.SlotCount];
        for (var i = 0; i < a.Length; i++) a[i] = KeyAction.ReadFrom(data.Slice(i * 4, 4));
        return a;
    }

    /// <summary>Eigene Farben: planar R[126], G[126], B[126].</summary>
    public static byte[] EncodePlanar(IReadOnlyList<Rgb> leds)
    {
        var b = new byte[ColorLength];
        for (var i = 0; i < R98ProLayout.SlotCount && i < leds.Count; i++)
        {
            b[i] = leds[i].R;
            b[R98ProLayout.SlotCount + i] = leds[i].G;
            b[2 * R98ProLayout.SlotCount + i] = leds[i].B;
        }
        return b;
    }

    public static Rgb[] DecodePlanar(ReadOnlySpan<byte> data)
    {
        var a = new Rgb[R98ProLayout.SlotCount];
        for (var i = 0; i < a.Length; i++)
            a[i] = new Rgb(data[i], data[R98ProLayout.SlotCount + i], data[2 * R98ProLayout.SlotCount + i]);
        return a;
    }

    /// <summary>Live-Bild: verschachtelt G, R, B je LED.</summary>
    public static byte[] EncodeLiveFrame(IReadOnlyList<Rgb> leds)
    {
        var b = new byte[ColorLength];
        for (var i = 0; i < R98ProLayout.SlotCount && i < leds.Count; i++)
        {
            b[3 * i] = leds[i].G;
            b[3 * i + 1] = leds[i].R;
            b[3 * i + 2] = leds[i].B;
        }
        return b;
    }
}
