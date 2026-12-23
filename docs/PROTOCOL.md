# RK R98Pro (258A:0215) – HID-Protokoll

Ermittelt am 21.12.2026 durch Mitschnitt der offiziellen RK-Software V4.6 (Frida-Hook auf
`HidD_SetFeature`/`HidD_GetFeature`, Rohdaten in `research/capture.jsonl`) und Lesetests am Gerät.
Ausgangspunkt für Licht: [jandre0815/rk-r98pro-tools](https://github.com/jandre0815/rk-r98pro-tools).

## Transport

| Eigenschaft | Wert |
|---|---|
| Schnittstelle | MI_01, Collection mit Usage-Page `0xFF02`, **Feature-Report-Länge 520** (auf Windows COL08) |
| Report-ID | `0x09`, 1 + 519 Byte |
| Schreiben | `HidD_SetFeature` |
| Lesen | Lesebefehl (`cmd | 0x80`) per SetFeature senden, ~120 ms warten, dann `HidD_GetFeature` |

Paketkopf (Offsets ab Byte 1, also nach der Report-ID):

| Offset | Bedeutung |
|---|---|
| 0 | Befehl (`0x80` gesetzt = lesen) |
| 1 | Unterbefehl (z. B. Ebene bei Tastenbelegung) |
| 2 | Profil 0–3 |
| 3 | Paketanzahl (immer 1) |
| 4 | Paketindex (immer 0) |
| 5–6 | Nutzdatenlänge, little-endian |
| 7… | Nutzdaten, mit Nullen aufgefüllt |

Antworten auf Lesebefehle haben denselben Kopf; Nutzdaten ab Offset 7.

## Befehle

| Schreiben | Lesen | Länge | Inhalt | Flash? |
|---|---|---|---|---|
| – | `0x82` (sub 1, len 10) | 10 | Handshake | nein |
| `0x03` | `0x83` | 504 | Tastenbelegung einer Ebene (sub = Ebene) | **ja** |
| `0x04` | `0x84` | 128 | Einstellungsblock (Effekt, Helligkeit, Tempo …) | **ja** |
| `0x05` | `0x85` | variabel, max. 512 | alle Makros in einem Puffer | **ja** |
| `0x06` | `0x86` | 378 | eigene Farben pro Taste (planar) | **ja** |
| `0x08` | – | 378 | Live-Bild (GRB, nicht gespeichert) | nein |
| `0x0A` | `0x8A` | 420 | Farbe je Effekt | **ja** |

Alles außer `0x08` landet sofort im Flash. **Nie per 0x04/0x06/0x0A animieren** – dafür gibt es `0x08`.

`0x08` auf der echten Tastatur geprüft (21.12.2026): Reihenfolge G, R, B je LED stimmt (rot/grün/blau kamen
richtig an), die Zuordnung LED-Index → Taste ebenfalls (Feuer brennt von der Leertastenreihe nach oben).
Live-Bilder wirken bei jedem aktiven Effekt, ohne dass vorher ein Modus gesetzt werden muss. 30 Bilder/s
werden ohne Fehler übertragen.
Kommen keine neuen `0x08`-Bilder mehr, hält die Tastatur das letzte Bild noch **etwa 5–6 s** und kehrt dann
von selbst zum gespeicherten Effekt zurück (per Kamera gemessen, 21.12.2026). Ein Live-Effekt muss also
laufend senden, auch wenn sich das Bild nicht ändert; zum Beenden genügt es, aufzuhören.

Sichtprüfung per Kamera (21.12.2026, `tools/HardwareCheck --kamera`), alles wie erwartet:

- Dauerlicht (Effekt 1) leuchtet in der Effektfarbe aus `0x0A`.
- Regenbogen (Effekt 3) färbt die ganze Tastatur gleichmäßig und wechselt dabei laufend die Farbe.
- Eigene Farben (Effekt 19) erscheinen korrekt, egal ob zuerst `0x06` und dann der Modus geschrieben wird oder
  umgekehrt. Neue `0x06`-Farben gelten bei aktivem Modus sofort.
- Wellenringe (Effekt 7) ist reaktiv: Ohne Tastendruck bleibt die Tastatur dunkel.

Die offizielle Software liest vor jedem `0x04` den Block frisch (`0x84`) und schreibt ihn geändert zurück.

## LED- bzw. Tastenindex

126 Plätze, `index = spalte * 6 + zeile` (Zeile 0 = F-Reihe … 5 = Leertastenreihe). Derselbe Index gilt
für Farben, Live-Bilder und Tastenbelegung. 99 belegte Plätze (98 Tasten + Drehknopf-LED). Zusätzlich
Knopf-Aktionen in der Tastenbelegung: 111 = Druck, 123 = links drehen, 125 = rechts drehen.
Die vollständige Tabelle steht in `src/RK98Studio.Core/Layout/R98ProLayout.cs`.

## Einstellungsblock (0x04/0x84, 128 Byte)

| Byte | Bedeutung |
|---|---|
| 33 | aktiver Effekt (siehe unten) |
| 83 + 2·id | Helligkeit von Effekt `id`: 0, 5, 10, 15, 20 |
| 84 + 2·id | obere 4 Bit: Tempo 0–4; untere 4 Bit: Farbe (0 = Farbe aus 0x0A-Block, 7 = Farbmix) |
| 126–127 | `5A A5` (Endmarke) |

Übrige Bytes unbekannt → immer lesen, gezielt ändern, zurückschreiben.

Effekt-IDs (Namen wie in der RK-Software):

| ID | Effekt | Tempo | Farbe |
|---|---|---|---|
| 0 | OFF | – | – |
| 1 | Fixed_on | – | ja |
| 2 | Respire | ja | ja |
| 3 | Rainbow | ja | – |
| 4 | Flash_away | ja | ja |
| 5 | Raindrops | ja | ja |
| 6 | Rainbow_wheel | ja | ja |
| 7 | Ripples_shining | ja | ja |
| 8 | Stars_twinkle | ja | ja |
| 9 | Retro_snake | ja | ja |
| 10 | Neon_stream | ja | ja |
| 11 | Reaction | ja | ja |
| 12 | Sine_wave | ja | ja |
| 13 | Rotating windmill | ja | – |
| 14 | Colorful waterfall | ja | – |
| 15 | Blossoming | ja | – |
| 19 | Self-define (Farben aus 0x06) | – | – |

„Music“ ist kein Hardware-Effekt: Die RK-Software setzt Effekt 0 und streamt `0x08`-Bilder.
Eine Richtungseinstellung gibt es bei der R98Pro nicht.

## Effektfarben (0x0A/0x8A, 420 Byte)

20 Einträge à 21 Byte (Index = Effekt-ID). Jeder Eintrag: 7 RGB-Tripel. Tripel 0 ist die gewählte Farbe
(die RK-Software schreibt die Farbe aus dem Farbrad hierhin), Tripel 1–6 sind die Werkspalette
(Grün, Blau, Gelb, Magenta, Cyan, Weiß).

## Eigene Farben (0x06/0x86, 378 Byte)

Planar: `R[126]`, dann `G[126]`, dann `B[126]`, Index = LED-Index. Wirksam bei Effekt 19.

## Live-Bild (0x08, 378 Byte)

Verschachtelt `G, R, B` je LED. Wird nicht gespeichert. Ein Bild hält gut 1 s, danach kehrt die Tastatur
zum gespeicherten Effekt zurück → mindestens alle 250 ms senden. Ein komplett schwarzes Bild wird nicht
gehalten. Sinnvolle Rate: 30 fps (≥ 33 ms Abstand).

## Tastenbelegung (0x03/0x83, 504 Byte)

Unterbefehl = Ebene: 0 = Default, 1 = FN1, 2 = FN2, 3 = Tap (2/3 ab Werk leer). 126 Einträge à 4 Byte,
Index = LED-Index. Eintrag `[Typ, A, B, C]`:

| Typ | Bedeutung | Beispiel |
|---|---|---|
| `00` | Tastatur: A = Modifier-Bitmaske, C = HID-Usage (Page 7) | `00 00 00 04` = A, `00 01 00 06` = Strg+C, `00 02 00 00` = LShift |
| `02` | Consumer (Medien): B,C = 16-Bit-Usage (Page 0x0C) | `02 00 00 E9` = Lauter |
| `03` | Makro: A = Modus, B = Anzahl, C = Makro-Nr. | `03 01 03 00` = Makro 0, 3 Durchläufe |
| `07` | Sonderfunktion (Win-Sperre, WASD-Tausch …) | `07 00 00 01` |
| `08` | Gerätefunktion (Bluetooth-Kanal, Licht-Tasten …) | `08 09 13 00` |
| `0D` | Fn-Taste | `0D 00 00 00` |
| `00 00 00 00` | keine Funktion | |

Modifier-Bits: 01 LStrg, 02 LShift, 04 LAlt, 08 LWin, 10 RStrg, 20 RShift, 40 AltGr, 80 RWin.
Makro-Modi: `01` = Anzahl Durchläufe (B = Anzahl), `04` = wiederholen solange gedrückt,
`02` = wiederholen bis zum nächsten Druck.

Die RK-Software liest die Belegung nie, schreibt immer die ganze Ebene. Lesen per `0x83` funktioniert.

## Makros (0x05/0x85)

Ein Puffer für alle Makros (Unterbefehl 0, Lesen ignoriert den Unterbefehl):

```
Kopf:   pro Makro (Offset u16 LE, Länge u16 LE); Offset des ersten = 4 * Anzahl
Makro:  [NamensLänge in Byte u8][Name UTF-16LE][Ereignisse à 4 Byte]
Ereignis: [Flags][Pause hi][Pause lo][HID-Usage]
          Flags 0x00 = drücken, 0x80 = loslassen; Pause in ms NACH dem Ereignis (big-endian)
```

Beispiel aus dem Mitschnitt („Test“: H↓ 125 ms, H↑ 547 ms, I↓ 140 ms, I↑; „Zwei“: J↓ 30 ms, J↑):

```
08 00 19 00 21 00 11 00
08 54 00 65 00 73 00 74 00  00 00 7D 0B  80 02 23 0B  00 00 8C 0C  80 00 00 0C
08 5A 00 77 00 65 00 69 00  00 00 1E 0D  80 00 00 0D
```

## Offen / nicht untersucht

- Bedeutung der übrigen Bytes im Einstellungsblock (vermutlich Entprellzeit, Ruhezustand, Profilwahl)
- Profile 2 und 3 (Profilfeld im Kopf), Ebenen FN2/Tap im Betrieb
- Maustasten in Makros
- Funkbetrieb (2,4 GHz/Bluetooth) – nur USB-Kabel ist untersucht
