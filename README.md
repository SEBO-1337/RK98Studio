# RK98 Studio

A custom Windows app for the **RK ROYAL KLUDGE R98Pro** keyboard (German ISO layout, USB `258A:0215`), replacing the
official RK software: lighting, key mapping and macros, plus things the keyboard cannot do on its own – live effects, a
menu on the knob and keys that start programs.

![“Lighting” page](docs/bilder/beleuchtung.png)

> Unofficial project, not affiliated with RK ROYAL KLUDGE. The USB protocol was worked out by recording the traffic of the
> official software. Use at your own risk, and preferably create a [backup](#backup-and-reset) first.

## Contents

- [Features at a glance](#features-at-a-glance)
- [Requirements](#requirements)
- [Install and start](#install-and-start)
- [Usage](#usage)
- [What is stored where?](#what-is-stored-where)
- [How it works](#how-it-works)
- [Project structure](#project-structure)
- [Development](#development)
- [Troubleshooting](#troubleshooting)
- [Limitations](#limitations)
- [License](#license)

## Features at a glance

| Area | What you can do | Stored in |
|---|---|---|
| Lighting | all 15 built-in effects, brightness, speed, fixed color or color mix | keyboard |
| Custom colors | paint a color per key, with a live preview on the keyboard | keyboard |
| Key mapping | default and Fn layer, knob; keys, combinations, media, macros, factory default | keyboard |
| Macros | record, edit (delays, order), memory display | keyboard |
| Live effects | Fire, Rainbow wave, Typing ripples, Music, CPU load | only while the app is running |
| Knob menu | pressing the knob opens a menu at the mouse pointer: media, lighting and live effects, programs, folders, websites | mapping: keyboard, menu: app |
| Program keys | any key (including Fn+key) opens a program, folder or website, up to 12 different ones | mapping: keyboard, program: app |
| Other | backup/restore as a file, factory key mapping, system tray, autostart | – |

Everything stored in the keyboard also works while the app is not running.

## Requirements

- Windows (64-bit)
- RK R98Pro with the German layout, connected by **USB cable**

Other RK models or layouts are not supported: key positions and the factory mapping are hard-coded for the R98Pro DE.

You only need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) if you build the app yourself.

## Install and start

1. **Close the official RK software.** Both programs talk to the keyboard over the same channel, so RK98 Studio waits as
   long as the RK software is running.
2. Connect the keyboard with its USB cable.
3. Download the ZIP file from [Releases](https://github.com/SEBO-1337/RK98Studio/releases), extract it to its own folder
   and start `RK98Studio.exe`. .NET does not have to be installed.

The program is not signed, so Windows SmartScreen may show a warning on first start. Version 0.1.0 still has a German user
interface; the English one is newer than that release.

To start the app from source, run this in the project folder:

```powershell
dotnet run --project src\RK98Studio.App
```

The bottom left corner shows whether the keyboard is connected. The app detects plugging and unplugging by itself. Starting
it a second time only brings the running window to the front.

| Option | Effect |
|---|---|
| `--tray` | starts hidden in the system tray (autostart uses this) |
| `--offline` | does not connect to the keyboard and neither reads nor saves settings |

More options for testing are listed under [Development](#development).

## Usage

### Lighting

Choose an effect on the left, then set brightness, speed and color. **Color mix** uses many colors instead of a fixed one.
Not every effect has every setting; Rainbow, for example, has no selectable color. Changes go straight to the keyboard.

The name used by the RK software is shown next to each effect: Static, Breathing, Rainbow, Flash, Raindrops, Rainbow wheel,
Ripples, Starry sky, Retro snake, Neon stream, Reaction, Sine wave, Windmill, Color waterfall and Blossom.

**Custom colors:** pick a color, then click keys or paint over them with the mouse button held. The keyboard previews this
immediately; it is only stored when you click **Save to keyboard**.

### Key mapping

![“Key mapping” page](docs/bilder/tastenbelegung.png)

Click a key in the picture (or press it on the keyboard), choose the new function on the right and click **Apply**. Switch
between the default layer and the Fn layer at the top right. Keys with colored labels differ from the factory default. The
knob has three slots of its own: turn left, press, turn right.

| Function | Meaning |
|---|---|
| Key | a key, optionally with Ctrl, Shift, Alt, AltGr or Win |
| Media | volume, playback and similar |
| Macro | plays a stored macro: a fixed number of times, while held, or until pressed again |
| Program | see [Program keys](#program-keys) |
| Knob menu | opens the [knob menu](#knob-menu) |
| Factory default | restores the original function |
| Disable | the key no longer does anything |

### Macros

Create a macro with **New**, click **Record**, type, then stop the recording. Delays can be kept as typed, set to a fixed
value or left out, and changed afterwards one by one or all at once. Assign the macro to a key under
**Key mapping → Macro**.

All macros share **512 bytes** in the keyboard; the app shows how much is used. A key press takes 8 bytes (4 each for press
and release), plus 5 bytes per macro and 2 bytes per character of its name. Short names save space.

### Live effects

![“Live effects” page](docs/bilder/live-effekte.png)

The PC calculates these effects and sends them to the keyboard at about 30 frames per second:

| Effect | What it shows |
|---|---|
| Fire | flames rising from the space bar; colors Fire, Ice, Toxic, Plasma |
| Rainbow wave | a moving color gradient, optionally reversed or diagonal |
| Typing ripples | glowing rings spreading from every key you press |
| Music | frequency spectrum of whatever the PC is playing |
| CPU load | color depending on processor load, plus a bar on the number row |

They only run while RK98 Studio is running; the system tray is enough. After that the keyboard returns to its stored effect
within about 5–6 seconds. With **Start with the app** the selected effect starts automatically.

### Knob menu

![“Knob menu” page](docs/bilder/knopf-menue.png)

Click “Assign to the knob” on the **Knob menu** page. After that: press to open the menu, turn to select, press again to
confirm, Esc or a click outside closes it. While the menu is closed, the knob controls the volume as usual. Pressing twice
mutes, just like the factory setting, because “Mute” comes first.

Entries can be added, renamed, reordered and removed. “Close” is always added at the end.

How it works: when pressed, the keyboard sends **Ctrl+Alt+F11**, and the app catches exactly this shortcut
(`RegisterHotKey`, no listening to all keys). Volume up/down, arrow keys, Enter and Esc belong to the app only while the menu
is open. RK98 Studio has to be running for this; the system tray is enough. F13–F24 would be nicer triggers, but the
R98Pro's keyboard report does not include them (only HID codes `00`–`67`).

### Program keys

Click a key under **Key mapping**, choose **Program** and pick an app from the Start menu (including Store apps and Steam
games), a file, a folder or a website. On the Fn layer the key keeps its normal function; then only Fn+F1, for example,
starts the program.

The keyboard itself cannot start programs. A program key therefore sends **Ctrl+Alt+Shift+F1 … F12** (12 slots), and
RK98 Studio starts the program set for that slot in the app settings. Two keys with the same program share a slot. The app
has to be running, otherwise pressing the key starts nothing.

### Backup and reset

Under **Settings**:

- **Create / restore backup** – everything stored in the keyboard as a file: lighting, effect colors, custom colors, all
  key mapping layers and macros. The app settings are not included, that is, the knob menu entries and the programs behind
  the program keys.
- **Reset key mapping** – factory default for the default and Fn layer including the knob.
- **Delete all macros.**
- **Autostart**, and whether the app keeps running in the system tray when closed.

## What is stored where?

| Place | Content |
|---|---|
| Keyboard flash memory | lighting, colors, key mapping, macros |
| `%APPDATA%\RK98Studio\settings.json` | knob menu, program keys, live effects, app behavior |
| Registry, `HKCU\…\CurrentVersion\Run` | only the autostart entry, if enabled |

**Privacy:** The app only listens to key presses globally when it has to: while recording a macro, on the “Key mapping” page
(selecting a key by pressing it) and while Typing ripples is running. It never blocks any keys while doing so.

## How it works

```
 RK98Studio.App (WPF)            RK98Studio.Core                       R98Pro
┌──────────────────────┐    ┌──────────────────────────┐    USB   ┌───────────────┐
│ Pages, system tray   │───▶│ KeyboardService          │          │ Flash memory  │
│ Knob menu, hotkeys   │    │  └ R98Keyboard/R98Packet │─────────▶│ Live frame    │
│ Keyboard hook        │───▶│ LiveEngine (30 frames/s) │ Feature  │ (volatile)    │
└──────────────────────┘    └──────────────────────────┘ report 9 └───────────────┘
```

- **Connection:** `KeyboardService` looks for the keyboard every 2 seconds, detects plugging and unplugging, and pauses while
  the RK software (`DeviceDriver.exe`) is running.
- **Protocol:** The app and the keyboard exchange 520-byte HID feature reports. The first payload byte is the command; with
  its highest bit set (`0x80`) it reads instead of writes.
- **Changing settings:** The block is always read first, changed selectively and written back, because not all of its bytes
  have been decoded.
- **Keys and LEDs** share the same index: `column * 6 + row`, 126 slots.

| Command | Content | Writes to flash |
|---|---|---|
| `0x03` | key mapping of one layer | yes |
| `0x04` | settings (effect, brightness, speed) | yes |
| `0x05` | all macros | yes |
| `0x06` | custom colors per key | yes |
| `0x08` | live frame | no |
| `0x0A` | color per effect | yes |

All details are in [docs/PROTOCOL.md](docs/PROTOCOL.md) (in German). The starting point for the lighting part was
[jandre0815/rk-r98pro-tools](https://github.com/jandre0815/rk-r98pro-tools).

## Project structure

```
src/RK98Studio.Core/          protocol, layout, macro encoding, live effects (no user interface)
src/RK98Studio.App/           WPF user interface, system tray, keyboard hook
tests/RK98Studio.Core.Tests/  checks the encoding byte by byte against the recording
tools/HardwareCheck/          write test and visual check by camera on the real keyboard
tools/IconGen/                generates the application icon
docs/PROTOCOL.md              the decoded USB protocol (German)
docs/research/                recording of the RK software (without other devices) and analysis scripts (Python, Frida)
docs/bilder/                  images for this README
backup/                       state of the keyboard before the first experiments
pruefung/                     camera images of the visual check
```

It uses C# with .NET 10, WPF, [NAudio](https://github.com/naudio/NAudio) for the Music effect and xUnit for the tests. Code
comments and the output of the tools are in German.

## Development

```powershell
dotnet build RK98Studio.sln
dotnet test RK98Studio.sln
```

The tests do not need a keyboard.

### Test options of the app

- `RK98Studio.exe --render <folder>` saves all pages as PNG and exits (for checking the layout).
- `--offline` may start next to the running app and leaves the keyboard and settings alone.
- `--offline --render <folder> --menutest` also operates the knob menu and a program key with real key signals, captures the
  program picker and the menu, and writes the result to `menu.txt`. The test uses Ctrl+Alt+F10 as the menu trigger so that a
  running RK98 Studio does not react.
- `--offline --render <folder> --colortest` checks the color picker, captures it on all pages and writes the result to
  `color.txt`.

### Testing on the real keyboard

```powershell
dotnet run --project tools\HardwareCheck -- backup
```

First saves everything to the given folder, then changes each memory area once, reads it back and restores the previous
state. This costs about 12 flash writes. The variants with a camera are described at the top of
`tools/HardwareCheck/Program.cs` and need `ffmpeg`.

### Regenerating the application icon

Rebuild the app afterwards:

```powershell
dotnet run --project tools\IconGen -- src\RK98Studio.App\Assets\RK98Studio.ico preview.png
```

**Careful when experimenting:** All write commands except the live frame (`0x08`) go to the keyboard's flash memory. Never
use them in a loop or for animations – that is what the live effects are for.

## Troubleshooting

| Problem | Solution |
|---|---|
| “Waiting – the RK software is running” | Close the RK software via its system tray icon. If it runs with administrator rights, RK98 Studio cannot close it. |
| Keyboard is not found | Use the USB cable instead of 2.4 GHz or Bluetooth |
| Knob menu or program key does not react | RK98 Studio has to be running; the system tray is enough. Otherwise check whether another program uses the same shortcut. |
| Live effect stops | The app has to keep running in the system tray when you close the window (Settings) |
| Macros do not fit into memory | Shorten names or remove steps; 512 bytes are available in total |
| Key mapping messed up | Settings → “Reset key mapping”, or restore a backup |

## Limitations

- Configuration only works over the USB cable; 2.4 GHz and Bluetooth have not been examined.
- Only the first keyboard profile and the default and Fn layers can be edited.
- No mouse buttons in macros.
- Some bytes of the settings block are still unknown (probably debounce time, sleep, profile selection).

## License

[MIT](LICENSE). Licenses of the included libraries are listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
