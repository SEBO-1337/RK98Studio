# RK98 Studio

Eigene Windows-App für die Tastatur **RK ROYAL KLUDGE R98Pro** (deutsches ISO-Layout, USB `258A:0215`), als Ersatz für
die offizielle RK-Software: Beleuchtung, Tastenbelegung, Makros und dazu Dinge, die die Tastatur allein nicht kann –
Live-Effekte, ein Menü auf dem Drehknopf und Tasten, die Programme starten.

![Seite „Beleuchtung“](docs/bilder/beleuchtung.png)

> Inoffizielles Projekt ohne Verbindung zu RK ROYAL KLUDGE. Das USB-Protokoll wurde durch Mitschneiden der offiziellen
> Software ermittelt. Benutzung auf eigene Gefahr, am besten zuerst eine [Sicherung](#sicherung-und-zurücksetzen) anlegen.

## Inhalt

- [Funktionen im Überblick](#funktionen-im-überblick)
- [Voraussetzungen](#voraussetzungen)
- [Installieren und starten](#installieren-und-starten)
- [Bedienung](#bedienung)
- [Was wird wo gespeichert?](#was-wird-wo-gespeichert)
- [Wie es funktioniert](#wie-es-funktioniert)
- [Projektaufbau](#projektaufbau)
- [Entwicklung](#entwicklung)
- [Problemlösung](#problemlösung)
- [Grenzen](#grenzen)
- [Lizenz](#lizenz)

## Funktionen im Überblick

| Bereich | Was geht | Gespeichert in |
|---|---|---|
| Beleuchtung | alle 15 eingebauten Effekte, Helligkeit, Tempo, feste Farbe oder Farbmix | Tastatur |
| Eigene Farben | Farbe pro Taste malen, mit Live-Vorschau auf der Tastatur | Tastatur |
| Tastenbelegung | Standard- und Fn-Ebene, Drehknopf; Tasten, Kombinationen, Medien, Makros, Werksbelegung | Tastatur |
| Makros | aufnehmen, bearbeiten (Pausen, Reihenfolge), Speicheranzeige | Tastatur |
| Live-Effekte | Feuer, Regenbogenwelle, Tipp-Reaktion, Musik, CPU-Last | nur solange die App läuft |
| Knopf-Menü | Drehknopf drücken öffnet ein Menü am Mauszeiger: Medien, Licht- und Live-Effekte, Programme, Ordner, Webseiten | Belegung: Tastatur, Menü: App |
| Programmtasten | jede Taste (auch Fn+Taste) startet ein Programm, einen Ordner oder eine Webseite, bis zu 12 verschiedene | Belegung: Tastatur, Programm: App |
| Sonstiges | Sicherung/Wiederherstellung als Datei, Werksbelegung, Infobereich, Autostart | – |

Alles, was in der Tastatur gespeichert ist, funktioniert auch ohne laufende App.

## Voraussetzungen

- Windows (64 Bit)
- RK R98Pro in der deutschen Ausführung, per **USB-Kabel** angeschlossen

Andere RK-Modelle oder Layouts werden nicht unterstützt: Tastenpositionen und Werksbelegung sind fest für die R98Pro DE
hinterlegt.

Nur wer die App selbst baut, braucht das [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

## Installieren und starten

1. **Die offizielle RK-Software beenden.** Beide Programme sprechen über denselben Kanal mit der Tastatur;
   RK98 Studio wartet deshalb, solange die RK-Software läuft.
2. Tastatur per USB-Kabel anschließen.
3. Unter [Releases](https://github.com/SEBO-1337/RK98Studio/releases) die ZIP-Datei herunterladen, in einen eigenen
   Ordner entpacken und `RK98Studio.exe` starten. .NET muss dafür nicht installiert sein.

Das Programm ist nicht signiert, deshalb kann Windows SmartScreen beim ersten Start warnen.

Aus dem Quelltext startet die App im Projektordner so:

```powershell
dotnet run --project src\RK98Studio.App
```

Unten links zeigt die App, ob die Tastatur verbunden ist. An- und Abstecken erkennt sie von selbst. Ein zweiter Start
holt nur das schon laufende Fenster nach vorn.

| Startoption | Wirkung |
|---|---|
| `--tray` | startet unsichtbar im Infobereich (so nutzt sie auch der Autostart) |
| `--offline` | verbindet sich nicht mit der Tastatur, liest und speichert keine Einstellungen |

Weitere Optionen für Tests stehen unter [Entwicklung](#entwicklung).

## Bedienung

### Beleuchtung

Effekt links wählen, dann Helligkeit, Tempo und Farbe einstellen. **Farbmix** nimmt bunte Farben statt einer festen.
Nicht jeder Effekt kennt alle Einstellungen, der Regenbogen hat zum Beispiel keine wählbare Farbe. Änderungen landen
direkt in der Tastatur.

Neben den deutschen Namen steht der Name aus der RK-Software: Dauerlicht, Atmen, Regenbogen, Aufblitzen, Regentropfen,
Regenbogenrad, Wellenringe, Sternenhimmel, Retro-Schlange, Neonstrom, Reaktion, Sinuswelle, Windmühle, Farbwasserfall und
Aufblühen.

**Eigene Farben:** Farbe wählen, dann Tasten anklicken oder mit gedrückter Maus übermalen. Die Tastatur zeigt das sofort
als Vorschau, gespeichert wird erst auf Knopfdruck.

### Tastenbelegung

![Seite „Tastenbelegung“](docs/bilder/tastenbelegung.png)

Taste im Bild anklicken (oder auf der Tastatur drücken), rechts die neue Funktion wählen und **Übernehmen**. Oben rechts
wechselt man zwischen Standard-Ebene und Fn-Ebene. Farbig beschriftete Tasten weichen von der Werksbelegung ab. Der
Drehknopf hat drei eigene Plätze: links drehen, drücken, rechts drehen.

| Funktion | Bedeutung |
|---|---|
| Taste | eine Taste, auf Wunsch mit Strg, Shift, Alt, AltGr oder Win |
| Medien | Lautstärke, Wiedergabe und Ähnliches |
| Makro | spielt ein gespeichertes Makro ab: feste Anzahl, solange gedrückt oder bis zum nächsten Druck |
| Programm | siehe [Programmtasten](#programmtasten) |
| Knopf-Menü | öffnet das [Knopf-Menü](#knopf-menü) |
| Werksbelegung | stellt die ursprüngliche Funktion wieder her |
| Deaktivieren | die Taste tut nichts mehr |

### Makros

Mit **Neu** ein Makro anlegen, **Aufnehmen** klicken, tippen, Aufnahme beenden. Pausen lassen sich wie getippt oder mit
festem Wert übernehmen und danach einzeln oder alle zusammen ändern. Auf eine Taste kommt das Makro unter
**Tastenbelegung → Makro**.

Alle Makros teilen sich **512 Byte** in der Tastatur, die App zeigt die Belegung an. Ein Tastendruck braucht 8 Byte
(drücken und loslassen je 4), dazu kommen je Makro 5 Byte und 2 Byte pro Zeichen des Namens. Kurze Namen sparen also Platz.

### Live-Effekte

![Seite „Live-Effekte“](docs/bilder/live-effekte.png)

Diese Effekte berechnet der PC und schickt sie mit rund 30 Bildern pro Sekunde an die Tastatur:

| Effekt | Was er zeigt |
|---|---|
| Feuer | Flammen steigen von der Leertaste nach oben; Farben Feuer, Eis, Gift, Plasma |
| Regenbogenwelle | wandernder Farbverlauf, auch umgekehrt oder diagonal |
| Tipp-Reaktion | von jeder gedrückten Taste breiten sich leuchtende Ringe aus |
| Musik | Frequenzspektrum von dem, was der PC gerade abspielt |
| CPU-Last | Farbe je nach Prozessorlast, dazu ein Balken auf der Ziffernreihe |

Sie laufen nur, solange RK98 Studio läuft, im Infobereich reicht. Danach kehrt die Tastatur nach etwa 5–6 Sekunden zu
ihrem gespeicherten Effekt zurück. Mit **Mit der App starten** beginnt der gewählte Effekt automatisch.

### Knopf-Menü

![Seite „Knopf-Menü“](docs/bilder/knopf-menue.png)

Auf der Seite **Knopf-Menü** „Auf den Drehknopf legen“ klicken. Danach: drücken öffnet das Menü, drehen wählt aus,
nochmal drücken bestätigt, Esc oder ein Klick daneben schließt es. Ist das Menü zu, regelt der Knopf wie gewohnt die
Lautstärke. Zweimal drücken schaltet stumm wie ab Werk, weil „Stumm“ vorn steht.

Einträge lassen sich hinzufügen, umbenennen, sortieren und entfernen. „Schließen“ steht immer automatisch am Ende.

So funktioniert es: Die Tastatur sendet beim Drücken **Strg+Alt+F11**, die App fängt genau dieses Kürzel ab
(`RegisterHotKey`, kein Mitlesen aller Tasten). Lauter, Leiser, Pfeile, Enter und Esc gehören der App nur, solange das
Menü offen ist. RK98 Studio muss dafür laufen, im Infobereich reicht. F13–F24 wären als Auslöser schöner, stehen
aber nicht im Tastatur-Report der R98Pro (nur HID-Codes `00`–`67`).

### Programmtasten

Unter **Tastenbelegung** eine Taste anklicken, **Programm** wählen und im Programmwähler eine App aus dem Startmenü
(auch Store-Apps und Steam-Spiele), eine Datei, einen Ordner oder eine Webseite aussuchen. Auf der Fn-Ebene behält
die Taste ihre normale Funktion, dann startet z. B. erst Fn+F1 das Programm.

Die Tastatur selbst kann keine Programme starten. Eine Programmtaste sendet deshalb **Strg+Alt+Shift+F1 … F12**
(12 Plätze), und RK98 Studio startet das Programm, das in den App-Einstellungen für diesen Platz hinterlegt ist. Zwei
Tasten mit demselben Programm teilen sich einen Platz. Die App muss dafür laufen, sonst startet beim Drücken nichts.

### Sicherung und Zurücksetzen

Unter **Einstellungen**:

- **Sicherung erstellen / einspielen** – alles, was in der Tastatur liegt, als Datei: Licht, Effektfarben, eigene
  Farben, alle Ebenen der Tastenbelegung und Makros. Nicht enthalten sind die App-Einstellungen, also die Einträge des
  Knopf-Menüs und die Programme hinter den Programmtasten.
- **Tastenbelegung zurücksetzen** – Werksbelegung für Standard- und Fn-Ebene samt Drehknopf.
- **Alle Makros löschen.**
- **Autostart** und ob die App beim Schließen im Infobereich weiterläuft.

## Was wird wo gespeichert?

| Ort | Inhalt |
|---|---|
| Flash-Speicher der Tastatur | Licht, Farben, Tastenbelegung, Makros |
| `%APPDATA%\RK98Studio\settings.json` | Knopf-Menü, Programmtasten, Live-Effekte, Verhalten der App |
| Registry, `HKCU\…\CurrentVersion\Run` | nur der Autostart-Eintrag, falls eingeschaltet |

**Datenschutz:** Die App liest Tastendrücke nur dann global mit, wenn es nötig ist: während einer Makro-Aufnahme, auf der
Seite „Tastenbelegung“ (Taste durch Drücken auswählen) und solange die Tipp-Reaktion läuft. Sie blockiert dabei nichts.

## Wie es funktioniert

```
 RK98Studio.App (WPF)            RK98Studio.Core                       R98Pro
┌──────────────────────┐    ┌──────────────────────────┐    USB   ┌───────────────┐
│ Seiten, Infobereich  │───▶│ KeyboardService          │          │ Flash-Speicher│
│ Knopf-Menü, Hotkeys  │    │  └ R98Keyboard/R98Packet │─────────▶│ Live-Bild     │
│ Tastatur-Hook        │───▶│ LiveEngine (30 Bilder/s) │ Feature- │ (flüchtig)    │
└──────────────────────┘    └──────────────────────────┘ Report 9 └───────────────┘
```

- **Verbindung:** `KeyboardService` sucht alle 2 Sekunden nach der Tastatur, erkennt An- und Abstecken und pausiert,
  solange die RK-Software (`DeviceDriver.exe`) läuft.
- **Protokoll:** Die App tauscht mit der Tastatur 520 Byte große HID-Feature-Reports aus. Das erste Nutzbyte ist der
  Befehl; mit gesetztem höchsten Bit (`0x80`) liest er, statt zu schreiben.
- **Einstellungen ändern:** Der Block wird immer erst gelesen, gezielt geändert und zurückgeschrieben, weil nicht alle Bytes
  entschlüsselt sind.
- **Tasten und LEDs** haben denselben Index: `Spalte * 6 + Zeile`, 126 Plätze.

| Befehl | Inhalt | Schreibt in den Flash |
|---|---|---|
| `0x03` | Tastenbelegung einer Ebene | ja |
| `0x04` | Einstellungen (Effekt, Helligkeit, Tempo) | ja |
| `0x05` | alle Makros | ja |
| `0x06` | eigene Farben pro Taste | ja |
| `0x08` | Live-Bild | nein |
| `0x0A` | Farbe je Effekt | ja |

Alle Einzelheiten stehen in [docs/PROTOCOL.md](docs/PROTOCOL.md). Ausgangspunkt für das Licht war
[jandre0815/rk-r98pro-tools](https://github.com/jandre0815/rk-r98pro-tools).

## Projektaufbau

```
src/RK98Studio.Core/          Protokoll, Layout, Makro-Kodierung, Live-Effekte (ohne Oberfläche)
src/RK98Studio.App/           WPF-Oberfläche, Infobereich, Tastatur-Hook
tests/RK98Studio.Core.Tests/  prüft die Kodierung byte-genau gegen den Mitschnitt
tools/HardwareCheck/          Schreibtest und Sichtprüfung per Kamera an der echten Tastatur
tools/IconGen/                erzeugt das Programmsymbol
docs/PROTOCOL.md              das entschlüsselte USB-Protokoll
docs/research/                Mitschnitt der RK-Software (ohne fremde Geräte) und Analyse-Skripte (Python, Frida)
docs/bilder/                  Bilder für diese README
backup/                       Zustand der Tastatur vor den ersten Versuchen
pruefung/                     Kamerabilder der Sichtprüfung
```

Verwendet werden C# mit .NET 10, WPF, [NAudio](https://github.com/naudio/NAudio) für den Musik-Effekt und xUnit für die
Tests.

## Entwicklung

```powershell
dotnet build RK98Studio.sln
dotnet test RK98Studio.sln
```

Die Tests brauchen keine Tastatur.

### Prüfoptionen der App

- `RK98Studio.exe --render <Ordner>` speichert alle Seiten als PNG und beendet sich (zum Prüfen des Layouts).
- `--offline` darf neben der laufenden App starten und lässt Tastatur und Einstellungen in Ruhe.
- `--offline --render <Ordner> --menutest` bedient zusätzlich das Knopf-Menü und eine Programmtaste mit echten
  Tastensignalen, fotografiert Programmwähler und Menü und schreibt das Ergebnis nach `menu.txt`. Als Menü-Auslöser nimmt
  der Test Strg+Alt+F10, damit ein laufendes RK98 Studio nicht reagiert.
- `--offline --render <Ordner> --colortest` prüft den Farbwähler, fotografiert ihn auf allen Seiten und schreibt das
  Ergebnis nach `color.txt`.

### Test an der echten Tastatur

```powershell
dotnet run --project tools\HardwareCheck -- backup
```

Sichert zuerst alles in den angegebenen Ordner, ändert dann jeden Speicherbereich einmal, liest ihn zurück und stellt den
alten Stand wieder her. Das kostet etwa 12 Schreibvorgänge im Flash. Die Varianten mit Kamera stehen am Anfang von
`tools/HardwareCheck/Program.cs` und brauchen `ffmpeg`.

### Programmsymbol neu erzeugen

Danach die App neu bauen:

```powershell
dotnet run --project tools\IconGen -- src\RK98Studio.App\Assets\RK98Studio.ico vorschau.png
```

**Vorsicht beim Experimentieren:** Alle Schreibbefehle außer dem Live-Bild (`0x08`) landen im Flash-Speicher der
Tastatur. Nie in einer Schleife oder für Animationen benutzen – dafür gibt es die Live-Effekte.

## Problemlösung

| Problem | Lösung |
|---|---|
| „Wartet – die RK-Software läuft“ | RK-Software über ihr Symbol im Infobereich beenden. Läuft sie mit Administratorrechten, kann RK98 Studio sie nicht selbst schließen. |
| Tastatur wird nicht gefunden | USB-Kabel statt Funk oder Bluetooth benutzen |
| Knopf-Menü oder Programmtaste reagiert nicht | RK98 Studio muss laufen, im Infobereich reicht. Sonst prüfen, ob ein anderes Programm dasselbe Tastenkürzel belegt. |
| Live-Effekt hört auf | Beim Schließen des Fensters muss die App im Infobereich weiterlaufen (Einstellungen) |
| Makros passen nicht in den Speicher | Namen kürzen oder Ereignisse entfernen, zusammen sind 512 Byte möglich |
| Tastenbelegung verstellt | Einstellungen → „Tastenbelegung zurücksetzen“ oder eine Sicherung einspielen |

## Grenzen

- Einrichten geht nur per USB-Kabel; 2,4-GHz-Funk und Bluetooth sind nicht untersucht.
- Nur das erste Tastaturprofil sowie Standard- und Fn-Ebene lassen sich bearbeiten.
- Keine Maustasten in Makros.
- Einige Bytes im Einstellungsblock sind noch unbekannt (vermutlich Entprellzeit, Ruhezustand, Profilwahl).

## Lizenz

[MIT](LICENSE). Lizenzen der mitgelieferten Bibliotheken stehen in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
