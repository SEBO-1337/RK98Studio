// Sichtpruefung mit Kamera: jedes Lichtmuster wird gesetzt, fotografiert und danach zurueckgesetzt.
// Die Kamera laeuft die ganze Zeit ueber ffmpeg mit (2 Bilder/s), damit die Belichtung stabil bleibt;
// fuer jedes Muster wird das neueste vollstaendige Bild unter einem sprechenden Namen abgelegt.
//
// Aufruf: HardwareCheck --kamera "<DirectShow-Name>" <Sicherungsordner> <Fotoordner>
// Flash-Schreibvorgaenge: etwa 9 (Live-Bilder schreiben nicht in den Flash).

using System.Diagnostics;
using System.Text.Json;
using RK98Studio.Core.Layout;
using RK98Studio.Core.Model;
using RK98Studio.Core.Protocol;

internal static class VisualCheck
{
    private const int HoldMs = 3500;          // so lange steht ein Muster, bevor das Foto entsteht
    private const int LiveFrameMs = 66;       // Live-Bilder mit ~15 Bildern/s
    private const string CameraFilter = "fps=2,crop=540:720:370:0,transpose=1"; // Hochkant-Bild ausschneiden und drehen

    public static int Run(string camera, string backupDir, string photoDir)
    {
        if (KeyboardService.IsRkSoftwareRunning())
        {
            Console.WriteLine("Abbruch: Die RK-Software läuft. Bitte zuerst beenden.");
            return 2;
        }

        var frameDir = Path.Combine(photoDir, "frames");
        if (Directory.Exists(frameDir)) Directory.Delete(frameDir, true);
        Directory.CreateDirectory(frameDir);

        using var cam = StartCamera(camera, frameDir);
        if (!WaitForFrames(frameDir, 6, TimeSpan.FromSeconds(30)))
        {
            Console.WriteLine("Abbruch: Die Kamera liefert keine Bilder.");
            return 3;
        }

        using var kb = R98Keyboard.Open();
        Console.WriteLine("Handshake: " + Convert.ToHexString(kb.Handshake()));

        var backup = kb.ReadAll();
        Directory.CreateDirectory(backupDir);
        var backupFile = Path.Combine(backupDir, $"vor-sichtpruefung-{DateTime.Now:yyyyMMdd-HHmmss}.rk98.json");
        File.WriteAllText(backupFile, JsonSerializer.Serialize(backup, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine("Sicherung: " + backupFile);

        var log = new List<string>();
        void Photo(string name, string expect)
        {
            Thread.Sleep(HoldMs);
            var frame = LatestCompleteFrame(frameDir);
            File.Copy(frame, Path.Combine(photoDir, name + ".jpg"), true);
            var line = $"{name}: erwartet {expect}";
            log.Add(line);
            Console.WriteLine(line);
        }

        var orig = backup.Settings;
        var effectColors0 = backup.EffectColors;
        var custom0 = kb.ReadCustomColors();
        var failures = 0;

        // Muster A: jede Reihe eine Farbe; Muster B: links gruen, rechts blau
        Rgb[] rowColors = [new(255, 0, 0), new(255, 120, 0), new(255, 255, 0), new(0, 255, 0), new(0, 80, 255), new(180, 0, 255)];
        var patternA = new Rgb[R98ProLayout.SlotCount];
        var patternB = new Rgb[R98ProLayout.SlotCount];
        foreach (var k in R98ProLayout.Keys)
        {
            patternA[k.Index] = rowColors[k.Row];
            patternB[k.Index] = k.Column < 10 ? new Rgb(0, 255, 0) : new Rgb(0, 0, 255);
        }

        LightingSettings With(byte effect)
        {
            var s = new LightingSettings(orig) { ActiveEffect = effect };
            if (effect != HardwareEffects.OffId) s.SetBrightnessLevel(effect, 4);
            return s;
        }

        try
        {
            Photo("00-ausgang", $"Ausgangszustand, Effekt {new LightingSettings(orig).ActiveEffect}");

            // 1) Live-Bild (0x08): kein Flash, muss laufend gesendet werden
            using (var live = new LiveSender(kb, patternA, LiveFrameMs))
                Photo("01-live-reihen", "Live-Bild: Reihen rot, orange, gelb, grün, blau, lila (von oben)");
            Photo("02-nach-live", "nach Ende der Live-Bilder: zurück zum Ausgangseffekt");

            // 2) Dauerlicht mit gespeicherter Effektfarbe, dann Effektfarbe rot
            var s1 = With(1);
            s1.SetColorMix(1, false);
            kb.WriteSettings(s1);
            Photo("03-dauerlicht", $"Dauerlicht in der gespeicherten Farbe {new EffectColors(effectColors0).GetColor(1)}");
            var red = new EffectColors(effectColors0);
            red.SetColor(1, new Rgb(255, 0, 0));
            kb.WriteEffectColors(red);
            Photo("04-dauerlicht-rot", "Dauerlicht komplett rot");
            kb.WriteEffectColors(new EffectColors(effectColors0));

            // 3) Regenbogen
            kb.WriteSettings(With(3));
            Photo("05-regenbogen", "Regenbogen läuft");

            // 4) Eigene Farben, zwei Reihenfolgen
            kb.WriteCustomColors(patternA);
            kb.WriteSettings(With(HardwareEffects.CustomId));
            Photo("06-eigene-A", "eigene Farben (erst Farben, dann Modus): Reihen rot, orange, gelb, grün, blau, lila");
            kb.WriteCustomColors(patternB);
            Photo("07-eigene-B", "eigene Farben (Modus aktiv, dann Farben): links grün, rechts blau");
        }
        catch (Exception ex)
        {
            failures++;
            Console.WriteLine("FEHLER Ausnahme: " + ex.Message);
        }
        finally
        {
            // Nur zurueckschreiben, was sich unterscheidet – spart Flash-Schreibvorgaenge
            if (!kb.ReadSettings().ToArray().AsSpan().SequenceEqual(orig)) kb.WriteSettings(new LightingSettings(orig));
            if (!kb.ReadEffectColors().ToArray().AsSpan().SequenceEqual(effectColors0)) kb.WriteEffectColors(new EffectColors(effectColors0));
            if (!kb.ReadCustomColors().AsSpan().SequenceEqual(custom0)) kb.WriteCustomColors(custom0);
        }

        Photo("08-wiederhergestellt", "wieder wie am Anfang");

        var after = kb.ReadAll();
        var same = after.Settings.AsSpan().SequenceEqual(backup.Settings)
                   && after.EffectColors.AsSpan().SequenceEqual(backup.EffectColors)
                   && after.CustomColors.AsSpan().SequenceEqual(backup.CustomColors);
        if (!same) failures++;
        log.Add(same ? "Endkontrolle: Licht-Einstellungen wie vorher" : "Endkontrolle: FEHLER, Zustand weicht ab");
        Console.WriteLine(log[^1]);
        File.WriteAllLines(Path.Combine(photoDir, "ablauf.txt"), log);
        return failures == 0 ? 0 : 1;
    }

    /// <summary>
    /// Misst, wie lange das letzte Live-Bild stehen bleibt, wenn keine neuen mehr kommen.
    /// Schreibt nichts in den Flash. Danach die Bilder in &lt;Fotoordner&gt;/frames auswerten.
    /// </summary>
    public static int RunLiveTimeout(string camera, string photoDir, int watchSeconds)
    {
        if (KeyboardService.IsRkSoftwareRunning())
        {
            Console.WriteLine("Abbruch: Die RK-Software läuft. Bitte zuerst beenden.");
            return 2;
        }

        var frameDir = Path.Combine(photoDir, "frames");
        if (Directory.Exists(frameDir)) Directory.Delete(frameDir, true);
        Directory.CreateDirectory(frameDir);

        using var cam = StartCamera(camera, frameDir);
        if (!WaitForFrames(frameDir, 6, TimeSpan.FromSeconds(30))) return 3;

        using var kb = R98Keyboard.Open();
        kb.Handshake();
        var white = Enumerable.Repeat(new Rgb(255, 255, 255), R98ProLayout.SlotCount).ToArray();
        int Frames() => Directory.GetFiles(frameDir, "f_*.jpg").Length;

        Console.WriteLine($"Live an bei Bild {Frames()}");
        using (new LiveSender(kb, white, LiveFrameMs)) Thread.Sleep(3000);
        Console.WriteLine($"Live aus bei Bild {Frames()}");
        Thread.Sleep(watchSeconds * 1000);
        Console.WriteLine($"Ende bei Bild {Frames()}");
        return 0;
    }

    private static CameraProcess StartCamera(string camera, string frameDir)
    {
        var psi = new ProcessStartInfo("ffmpeg")
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        foreach (var a in new[] { "-hide_banner", "-loglevel", "error", "-f", "dshow", "-i", "video=" + camera,
                     "-vf", CameraFilter, "-q:v", "3", Path.Combine(frameDir, "f_%05d.jpg") })
            psi.ArgumentList.Add(a);
        var p = Process.Start(psi) ?? throw new InvalidOperationException("ffmpeg startet nicht");
        p.ErrorDataReceived += (_, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) Console.WriteLine("ffmpeg: " + e.Data); };
        p.BeginErrorReadLine();
        return new CameraProcess(p);
    }

    private static bool WaitForFrames(string dir, int count, TimeSpan timeout)
    {
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < timeout)
        {
            if (Directory.GetFiles(dir, "f_*.jpg").Length >= count) return true;
            Thread.Sleep(250);
        }
        return false;
    }

    /// <summary>Das vorletzte Bild ist sicher fertig geschrieben, das letzte evtl. noch nicht.</summary>
    private static string LatestCompleteFrame(string dir)
    {
        var files = Directory.GetFiles(dir, "f_*.jpg").Order(StringComparer.Ordinal).ToArray();
        return files.Length >= 2 ? files[^2] : files[^1];
    }

    private sealed class CameraProcess(Process p) : IDisposable
    {
        public void Dispose()
        {
            try
            {
                p.StandardInput.Write('q'); // ffmpeg sauber beenden
                if (!p.WaitForExit(5000)) p.Kill();
            }
            catch { /* schon beendet */ }
            p.Dispose();
        }
    }

    /// <summary>Sendet ein festes Live-Bild in einer Schleife, bis es freigegeben wird.</summary>
    private sealed class LiveSender : IDisposable
    {
        private readonly CancellationTokenSource _cts = new();
        private readonly Thread _thread;

        public LiveSender(R98Keyboard kb, Rgb[] frame, int intervalMs)
        {
            _thread = new Thread(() =>
            {
                while (!_cts.IsCancellationRequested)
                {
                    kb.WriteLiveFrame(frame);
                    Thread.Sleep(intervalMs);
                }
            }) { IsBackground = true };
            _thread.Start();
        }

        public void Dispose()
        {
            _cts.Cancel();
            _thread.Join(2000);
        }
    }
}
