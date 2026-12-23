// Schreibtest an der echten R98Pro.
// Ablauf: alles sichern -> jeden Speicherbereich einmal aendern und zuruecklesen -> sofort wiederherstellen
// -> am Ende pruefen, dass die Tastatur exakt wie vorher ist. Etwa 12 Flash-Schreibvorgaenge.
//
// Aufruf: dotnet run --project tools/HardwareCheck -- <Ordner fuer die Sicherung>
// Sichtpruefung mit Kamera:  -- --kamera "<Kameraname>" <Sicherungsordner> <Fotoordner>
// Live-Bild-Nachlauf messen: -- --live-dauer "<Kameraname>" <Fotoordner> <Sekunden>
// Kameranamen anzeigen:      ffmpeg -list_devices true -f dshow -i dummy

using System.Text.Json;
using RK98Studio.Core.Layout;
using RK98Studio.Core.Model;
using RK98Studio.Core.Protocol;

Console.OutputEncoding = System.Text.Encoding.UTF8;

// Sichtpruefung mit Kamera (siehe VisualCheck.cs)
if (args.Length >= 4 && args[0] == "--kamera")
    return VisualCheck.Run(args[1], args[2], args[3]);
if (args.Length >= 4 && args[0] == "--live-dauer")
    return VisualCheck.RunLiveTimeout(args[1], args[2], int.Parse(args[3]));

var backupDir = args.Length > 0 ? args[0] : ".";
const int ShowMs = 5000; // so lange bleibt eine sichtbare Aenderung stehen

if (KeyboardService.IsRkSoftwareRunning())
{
    Console.WriteLine("Abbruch: Die RK-Software läuft. Bitte zuerst beenden.");
    return 2;
}

using var kb = R98Keyboard.Open();
Console.WriteLine("Handshake: " + Convert.ToHexString(kb.Handshake()));

// 0) Sicherung – im selben Format wie „Sicherung erstellen“ der App
var backup = kb.ReadAll();
Directory.CreateDirectory(backupDir);
var backupFile = Path.Combine(backupDir, $"vor-schreibtest-{DateTime.Now:yyyyMMdd-HHmmss}.rk98.json");
File.WriteAllText(backupFile, JsonSerializer.Serialize(backup, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine("Sicherung: " + backupFile);

Console.WriteLine("Start in 3 Sekunden …");
Thread.Sleep(3000);

var failures = 0;
void Check(string name, bool ok, string detail = "")
{
    Console.WriteLine($"{(ok ? "OK    " : "FEHLER")} {name}{(detail.Length > 0 ? " – " + detail : "")}");
    if (!ok) failures++;
}

static string Diff(byte[] a, byte[] b) =>
    string.Join(", ", Enumerable.Range(0, Math.Min(a.Length, b.Length)).Where(i => a[i] != b[i]).Take(8)
        .Select(i => $"[{i}] {a[i]:X2}->{b[i]:X2}"));

try
{
    // 1) Einstellungsblock: Effekt auf Regenbogen
    var s0 = kb.ReadSettings();
    var orig = s0.ToArray();
    var s = new LightingSettings(orig);
    s.ActiveEffect = 3;
    kb.WriteSettings(s);
    var back = kb.ReadSettings().ToArray();
    Check("Einstellungen schreiben (Effekt → Regenbogen)", back.AsSpan().SequenceEqual(s.ToArray()), Diff(s.ToArray(), back));
    Console.WriteLine("       … jetzt sollte der Regenbogen laufen");
    Thread.Sleep(ShowMs);
    kb.WriteSettings(new LightingSettings(orig));
    Check("Einstellungen wiederhergestellt", kb.ReadSettings().ToArray().AsSpan().SequenceEqual(orig));

    // 2) Effektfarbe des aktiven Effekts auf Rot
    var active = s0.ActiveEffect;
    var c0 = kb.ReadEffectColors().ToArray();
    var c = new EffectColors(c0);
    c.SetColor(active, new Rgb(255, 0, 0));
    kb.WriteEffectColors(c);
    var cBack = kb.ReadEffectColors();
    Check($"Effektfarbe schreiben (Effekt {active} → rot)", cBack.ToArray().AsSpan().SequenceEqual(c.ToArray()),
        Diff(c.ToArray(), cBack.ToArray()));
    Console.WriteLine("       … jetzt sollte der Effekt rot sein (falls er eine feste Farbe nutzt)");
    Thread.Sleep(ShowMs);
    kb.WriteEffectColors(new EffectColors(c0));
    Check("Effektfarben wiederhergestellt", kb.ReadEffectColors().ToArray().AsSpan().SequenceEqual(c0));

    // 3) Eigene Farben: jede Reihe eine Farbe, kurz anzeigen
    var custom0 = kb.ReadCustomColors();
    Rgb[] rowColors = [new(255, 0, 0), new(255, 120, 0), new(255, 255, 0), new(0, 255, 0), new(0, 80, 255), new(180, 0, 255)];
    var pattern = new Rgb[R98ProLayout.SlotCount];
    foreach (var k in R98ProLayout.Keys) pattern[k.Index] = rowColors[k.Row];
    kb.WriteCustomColors(pattern);
    var pBack = kb.ReadCustomColors();
    Check("Eigene Farben schreiben (Reihen bunt)", pBack.AsSpan().SequenceEqual(pattern));
    var sc = new LightingSettings(orig) { ActiveEffect = HardwareEffects.CustomId };
    kb.WriteSettings(sc);
    Console.WriteLine("       … Muster A (erst Farben, dann Modus): Reihen rot, orange, gelb, grün, blau, lila");
    Thread.Sleep(ShowMs);
    // Muster B: Farben schreiben, waehrend der Modus schon aktiv ist (so macht es die RK-Software)
    var patternB = new Rgb[R98ProLayout.SlotCount];
    foreach (var k in R98ProLayout.Keys) patternB[k.Index] = k.Column < 10 ? new Rgb(0, 255, 0) : new Rgb(0, 0, 255);
    kb.WriteCustomColors(patternB);
    Check("Eigene Farben schreiben im Modus (links grün, rechts blau)", kb.ReadCustomColors().AsSpan().SequenceEqual(patternB));
    Console.WriteLine("       … Muster B (Modus aktiv, dann Farben): links grün, rechts blau");
    Thread.Sleep(ShowMs);
    kb.WriteSettings(new LightingSettings(orig));
    kb.WriteCustomColors(custom0);
    Check("Eigene Farben wiederhergestellt", kb.ReadCustomColors().AsSpan().SequenceEqual(custom0));

    // 4) Tastenbelegung: F12 kurz auf F13, sofort zurueck
    var f12 = R98ProLayout.Keys.First(k => k.Label == "F12").Index;
    var map0 = kb.ReadKeymap(0);
    var map = (KeyAction[])map0.Clone();
    map[f12] = KeyAction.Key(0x68); // F13
    kb.WriteKeymap(0, map);
    var mBack = kb.ReadKeymap(0);
    Check("Tastenbelegung schreiben (F12 → F13)", mBack.AsSpan().SequenceEqual(map), $"gelesen: {mBack[f12]}");
    kb.WriteKeymap(0, map0);
    Check("Tastenbelegung wiederhergestellt", kb.ReadKeymap(0).AsSpan().SequenceEqual(map0));

    // 5) Makros: eines anhaengen, zuruecklesen, wieder entfernen
    var macros0 = kb.ReadMacros();
    var test = new Macro
    {
        Name = "Prüfung",
        Events = [new(true, 0x04, 20), new(false, 0x04, 20), new(true, 0x05, 20), new(false, 0x05, 0)],
    };
    var macros = macros0.Select(m => m.Clone()).Append(test).ToList();
    kb.WriteMacros(macros);
    var macBack = kb.ReadMacros();
    Check("Makros schreiben (+ „Prüfung“)", MacroCodec.Encode(macBack).AsSpan().SequenceEqual(MacroCodec.Encode(macros)),
        $"{macBack.Count} Makros gelesen: {string.Join(", ", macBack.Select(m => m.Name))}");
    kb.WriteMacros(macros0);
    Check("Makros wiederhergestellt", MacroCodec.Encode(kb.ReadMacros()).AsSpan().SequenceEqual(MacroCodec.Encode(macros0)));
}
catch (Exception ex)
{
    failures++;
    Console.WriteLine("FEHLER Ausnahme: " + ex.Message);
    Console.WriteLine("       Stelle Sicherung wieder her …");
    kb.WriteAll(backup);
}

// 6) Endkontrolle: alles wie vorher?
var after = kb.ReadAll();
Check("Endzustand Einstellungen", after.Settings.AsSpan().SequenceEqual(backup.Settings));
Check("Endzustand Effektfarben", after.EffectColors.AsSpan().SequenceEqual(backup.EffectColors));
Check("Endzustand eigene Farben", after.CustomColors.AsSpan().SequenceEqual(backup.CustomColors));
for (var l = 0; l < 4; l++) Check($"Endzustand Ebene {l}", after.Keymaps[l].AsSpan().SequenceEqual(backup.Keymaps[l]));
Check("Endzustand Makros", after.Macros.AsSpan().SequenceEqual(backup.Macros));

Console.WriteLine(failures == 0 ? "\nAlles bestanden, Tastatur ist wie vorher." : $"\n{failures} Fehler.");
return failures == 0 ? 0 : 1;
