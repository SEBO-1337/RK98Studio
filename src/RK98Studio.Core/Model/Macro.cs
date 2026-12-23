using System.Text;

namespace RK98Studio.Core.Model;

/// <summary>Ein Makro-Ereignis: Taste druecken oder loslassen, danach Pause.</summary>
public sealed record MacroEvent(bool Down, byte Usage, ushort DelayAfterMs)
{
    public string Label => (Down ? "↓ " : "↑ ") + HidKeys.LabelOf(Usage);
}

public sealed class Macro
{
    public const int MaxNameLength = 24;

    public string Name { get; set; } = "Makro";
    public List<MacroEvent> Events { get; set; } = [];

    public Macro Clone() => new() { Name = Name, Events = [.. Events] };

    /// <summary>Gesamtdauer eines Durchlaufs in Millisekunden.</summary>
    public int DurationMs => Events.Sum(e => e.DelayAfterMs);
}

/// <summary>
/// Kodiert alle Makros in den einen Puffer, den die Tastatur speichert (Befehl 0x05/0x85):
/// Kopf mit (Offset, Laenge) je Makro, danach je Makro [Namenslaenge][Name UTF-16LE][Ereignisse à 4 Byte].
/// Ereignis: [0x00 druecken | 0x80 loslassen][Pause hi][Pause lo][HID-Code].
/// </summary>
public static class MacroCodec
{
    /// <summary>Platz fuer Makros in einem Paket (519 Byte Nutzlast minus 7 Byte Kopf).</summary>
    public const int Capacity = 512;
    public const int MaxMacros = 64;

    public static int EncodedSize(IReadOnlyList<Macro> macros) => macros.Count == 0
        ? EmptyLength
        : macros.Count * 4 + macros.Sum(m => 1 + NameBytes(m.Name).Length + 4 * m.Events.Count);

    /// <summary>Ohne Makros wird ein leerer Kopf (4 Nullbytes) geschrieben, damit alte Makros verschwinden.</summary>
    private const int EmptyLength = 4;

    public static byte[] Encode(IReadOnlyList<Macro> macros)
    {
        if (macros.Count > MaxMacros) throw new InvalidOperationException($"Höchstens {MaxMacros} Makros möglich.");
        var size = EncodedSize(macros);
        if (size > Capacity)
            throw new InvalidOperationException($"Die Makros sind zusammen {size} Byte groß, in die Tastatur passen {Capacity} Byte.");

        var buf = new byte[size];
        if (macros.Count == 0) return buf;
        var offset = macros.Count * 4;
        for (var i = 0; i < macros.Count; i++)
        {
            var name = NameBytes(macros[i].Name);
            var len = 1 + name.Length + 4 * macros[i].Events.Count;
            WriteU16(buf, i * 4, offset);
            WriteU16(buf, i * 4 + 2, len);
            buf[offset] = (byte)name.Length;
            name.CopyTo(buf, offset + 1);
            var p = offset + 1 + name.Length;
            foreach (var e in macros[i].Events)
            {
                buf[p] = (byte)(e.Down ? 0x00 : 0x80);
                buf[p + 1] = (byte)(e.DelayAfterMs >> 8);
                buf[p + 2] = (byte)e.DelayAfterMs;
                buf[p + 3] = e.Usage;
                p += 4;
            }
            offset += len;
        }
        return buf;
    }

    /// <summary>Liest den Makro-Puffer. Unplausible Daten (z. B. nie beschriebener Speicher) ergeben eine leere Liste.</summary>
    public static List<Macro> Decode(ReadOnlySpan<byte> buf)
    {
        var result = new List<Macro>();
        if (buf.Length < 4) return result;
        int first = ReadU16(buf, 0);
        if (first == 0 || first % 4 != 0 || first > buf.Length) return result;
        var count = first / 4;
        if (count > MaxMacros) return result;
        for (var i = 0; i < count; i++)
        {
            int off = ReadU16(buf, i * 4), len = ReadU16(buf, i * 4 + 2);
            if (len < 1 || off < first || off + len > buf.Length) return [];
            var nameLen = buf[off];
            if (nameLen % 2 != 0 || 1 + nameLen > len || (len - 1 - nameLen) % 4 != 0) return [];
            var m = new Macro { Name = Encoding.Unicode.GetString(buf.Slice(off + 1, nameLen)) };
            for (var p = off + 1 + nameLen; p < off + len; p += 4)
                m.Events.Add(new MacroEvent((buf[p] & 0x80) == 0, buf[p + 3], (ushort)(buf[p + 1] << 8 | buf[p + 2])));
            result.Add(m);
        }
        return result;
    }

    private static byte[] NameBytes(string name)
    {
        var n = name.Length > Macro.MaxNameLength ? name[..Macro.MaxNameLength] : name;
        return Encoding.Unicode.GetBytes(n);
    }

    private static void WriteU16(byte[] b, int o, int v)
    {
        b[o] = (byte)v;
        b[o + 1] = (byte)(v >> 8);
    }

    private static int ReadU16(ReadOnlySpan<byte> b, int o) => b[o] | b[o + 1] << 8;
}
