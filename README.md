<img src="docs/images/icon.svg" alt="" width="72" align="right">

# CRG Monitor

[![Tests](https://github.com/Codectra/CRG-Monitor/blob/badges/tests.svg?raw=true)](https://github.com/Codectra/CRG-Monitor/actions/workflows/tests.yml)
[![Coverage](https://github.com/Codectra/CRG-Monitor/blob/badges/coverage.svg?raw=true)](https://github.com/Codectra/CRG-Monitor/actions/workflows/tests.yml)
[![Release](https://github.com/Codectra/CRG-Monitor/blob/badges/release.svg?raw=true)](https://github.com/Codectra/CRG-Monitor/releases/latest)
[![Downloads](https://github.com/Codectra/CRG-Monitor/blob/badges/downloads.svg?raw=true)](https://github.com/Codectra/CRG-Monitor/releases)
[![Stars](https://github.com/Codectra/CRG-Monitor/blob/badges/stars.svg?raw=true)](https://github.com/Codectra/CRG-Monitor)
[![Support: Ko-fi](docs/images/support.svg)](https://ko-fi.com/codectra)

The load and temperature of the CPU, GPU, RAM and drive, right on the taskbar of Windows 10 and 11.

![The strip during a game in different looks and colors, on dark and light taskbars and floating vertically at the sides](docs/images/strip.gif)

- **Light:** two native programs, no framework, together under 20 MB of memory and about 1 % of one core.
- **Any temperature:** motherboard sensors, NVMe drives or single memory modules, with your own names and red limits.
- **Your look:** 5 layouts, 3 widths, 5 graph types and 5 color sets, for dark and light taskbars. Any item can look different from the others.
- **On the taskbar or off it:** left, center or right, in the free places between the icons of a taskbar at any edge of the screen. With a full taskbar, let the strip float in any corner of any screen, horizontally or vertically.
- **14 languages.**
- **Updates in one click,** signed by the author. It looks for them once a day, or when you ask it to. Nothing installs by itself.
- **No telemetry.** It only asks GitHub for a new version, and you can turn even that off.

## Installation

```
winget install Codectra.CRGMonitor
```

Or download `CrgMonitorSetup.exe` from the [latest release](../../releases/latest) and run it. You need 64-bit Windows 11, or Windows 10 21H2 or newer, on an Intel or AMD processor.

- CPU, RAM and motherboard temperatures need the [PawnIO](https://pawnio.eu/) driver. winget installs it too, the installer offers it.
- The installer is not signed, so SmartScreen may warn you.
- **Portable version:** unpack `CrgMonitorPortable.zip` from the [latest release](../../releases/latest) into a folder where you can save files and run `CrgMonitorPortable.exe`. See [what is different](#portable-version).
- Uninstall it in Windows Settings. It asks whether to remove the PawnIO that the installer added, a silent uninstall removes it only with `/REMOVEPAWNIO`. PawnIO from winget stays, uninstall it there separately.

## Using it

<img src="docs/images/menu.png" alt="The menu" width="240" align="right">

Right-click the strip:

- **Drag** an item by its dots to move it.
- **Each item** shows a number, a graph, both, or nothing. It can also have a look, graph type and width of its own, for example only a number for an SSD, whose temperature changes slowly.
- **Add temperature** lists every sensor with its value now. Name it and choose when it turns red. Motherboards rarely say what a sensor measures, so compare the value with what you expect.
- **Placement:** on the taskbar at the left, in the center or at the right, always in the closest free place between the icons, or floating, horizontal or vertical. On a taskbar at the left or right edge of the screen the strip shows numbers below each other. Drag a floating strip with the left button, close to an edge or a corner it snaps to it. It stays above other windows and hides while an app covers the whole screen. When another program hides the taskbar of Windows, the strip floats by itself until the taskbar is back, and the places on the taskbar are gray in the menu.
- **Width:** narrow leaves room for icons, wide has longer graphs. If there is less room between the icons, or the strip would take over 40 % of the taskbar, it narrows itself.
- **Look, Graph type, Colors:** see the pictures below. Any colors go with any graph type.
- **Finding your look:** point at a look, graph type, width or colors and the strip shows it at once. A click keeps it and leaves the menu open, so you can go on with the next one.
- **Refresh interval:** from half a second to ten seconds. Half a second needs about twice as much of the processor as the usual one second.

Settings are in `%LOCALAPPDATA%\CrgMonitor\settings.ini`, those of the portable version in `data\settings.ini` next to it.

<br clear="right">

![The five looks, the five graph types and the five color sets, on a dark and a light taskbar](docs/images/looks.png)

![The floating strip, horizontal and vertical, in different looks on a dark and a light panel](docs/images/floating.png)

## What it can read

| Value | Works with | Needs PawnIO |
|---|---|---|
| CPU and RAM load | everything | no |
| GPU load and temperature | graphics cards whose driver reports them to Windows | no |
| NVMe drive temperature | NVMe drives | no |
| CPU temperature | AMD Ryzen; Intel Core of the 2nd generation (2011) or newer; most AMD FX, A-series and Athlon processors since 2012 | yes |
| RAM temperature | DDR5 modules, and those DDR4 and DDR3 modules that have a sensor | yes |
| Motherboard sensors | boards with a Nuvoton NCT6683, NCT6686, NCT6687, NCT6701 or NCT6775 to NCT6799 chip, or an ITE IT86xx or IT87xx chip | yes |

A value that cannot be read shows `–`, never a made-up number. Not supported: liquid coolers that report only over USB, the memory of Intel workstations and servers, and most notebook motherboards.

## Portable version

It keeps its settings and everything else in the folder `data` next to the program, so you can copy the whole folder to another computer.

- **Temperatures of the CPU, RAM and motherboard** are off at first, because reading them needs administrator rights. Turn them on with **All temperatures (admin)** in the menu. If the PawnIO driver is missing, the program offers to download it from its author. Windows then asks for the rights every time the strip starts, only an installed service can do without that.
- **PawnIO stays in Windows** when you delete the portable version, and another computer needs its own. Uninstall it in Windows Settings.
- **Updates in one click** work here too. The program replaces its files and keeps `data`.
- **Start with Windows** adds a shortcut to your Startup folder. Apart from PawnIO it is the only thing that the program ever puts outside its own folder. Turn it off before you delete the program.
- Only one strip runs at a time, installed or portable. In a read-only folder it works, but it does not keep your settings.
- Keep the word `Portable` in the name of the program, that is how it knows.

## Tested on

| Computer | What is inside | Result |
|---|---|---|
| **Desktop**<br>Windows 11 Pro 26H2 | AMD Ryzen 7 9800X3D, AMD Radeon RX 9070 XT, DDR5 memory, Samsung 990 PRO drive, ASRock X870 Steel Legend WiFi with a Nuvoton NCT6686 sensor chip | Everything&nbsp;works |
| **Notebook**<br>Windows 11 | Intel Core i9-14900HX, NVIDIA GeForce RTX 5070 Laptop and Intel UHD Graphics, 32 GB memory, NVMe drive | Everything&nbsp;works |
| **Notebook MSI GE72 2QF Apache Pro**<br>Windows 10 Pro 22H2 | Intel Core i7-5700HQ, NVIDIA GeForce GTX 970M, DDR3L memory | Everything&nbsp;works |

Something does not work, or you tried it on hardware that is not in the table? [Tell us](../../issues), good news too. Right-click the strip, choose **Report a problem**, write what you want to say and choose **Send to GitHub**. Your browser opens a new issue with your message and the details of the computer already filled in, and nothing is sent until you confirm it there. It needs a GitHub account and everyone can read it, but the details hold no names and no serial numbers. **Copy** puts the same text into the clipboard.

## How it works

- `CrgMonitor.exe` draws the strip, without administrator rights.
- `CrgMonitorTemp.exe` is a small Windows service that reads the temperatures which need PawnIO. It publishes them in shared memory that the app can only read, accepts no commands and never changes fans or pumps. The portable version starts the same program without a service, and it ends with the strip.
- If the anti-cheat of a game objects to PawnIO, uninstall PawnIO and restart Windows. CRG Monitor keeps working without those temperatures.

## Building

On Windows 11 with the [.NET 11 SDK](https://dotnet.microsoft.com/download), the *Desktop development with C++* workload of Visual Studio or its Build Tools, and for the installer [Inno Setup 6](https://jrsoftware.org/isinfo.php):

```powershell
.\build.ps1
```

It runs the tests and creates `artifacts\CrgMonitorSetup.exe` and `artifacts\CrgMonitorPortable.zip`. A version you build yourself offers the official updates too, empty the key in `UpdateKey.cs` if you do not want that. [Releasing](docs/releasing.md) is described separately.

| Folder | Content |
|---|---|
| `src/CrgMonitor` | the app: strip, menu, GPU and drive sensors |
| `src/CrgMonitor.TempService` | the temperature service |
| `src/CrgMonitor.Core` | layout, colors, settings and sensor decoding, without Windows calls |
| `tests` | tests with a pretend driver and taskbar, they change nothing on your computer |
| `installer` | the installer, the readme of the portable version, their checks, and the scripts for signing updates and for winget |

The translations were not checked by native speakers. Corrections in [MenuTexts.cs](src/CrgMonitor.Core/MenuTexts.cs) and [CrgMonitor.iss](installer/CrgMonitor.iss) are welcome.

## Support

CRG Monitor is free. If you like it, you can buy the author a coffee:

[![Support: Ko-fi](docs/images/support.svg)](https://ko-fi.com/codectra)

## License

[MIT](LICENSE). The PawnIO modules in [third_party/pawnio](third_party/pawnio) are by namazso and contributors, under LGPL-2.1-or-later. The PawnIO driver itself is a separate program and not part of this repository.
