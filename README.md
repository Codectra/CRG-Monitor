<img src="docs/images/icon.svg" alt="" width="72" align="right">

# CRG Monitor

[![Tests](https://github.com/Codectra/CRG-Monitor/actions/workflows/tests.yml/badge.svg)](https://github.com/Codectra/CRG-Monitor/actions/workflows/tests.yml)
[![Coverage](https://github.com/Codectra/CRG-Monitor/blob/badges/coverage.svg?raw=true)](https://github.com/Codectra/CRG-Monitor/actions/workflows/tests.yml)

A small, light monitor for the Windows 11 taskbar. It shows the load and temperature of the CPU, GPU and RAM right on the taskbar, next to the tray arrow, so you never have to open anything to see them.

![The five looks, and the first one on a light taskbar](docs/images/looks.png)

- **Light.** Two native programs without a framework to install. Together they use about 15 MB of private memory and less than 0.1 % of the processor.
- **Any temperature you like.** Add motherboard sensors, NVMe drives or single memory modules, give them your own names and choose the temperature at which they turn red.
- **Your look.** Five layouts, five graph types and five color sets, for dark and light taskbars.
- **14 languages.** English by default, the others are in the menu.
- **No telemetry.** The app never connects to the internet. Only the installer does, and only to download the PawnIO driver if you let it.

## Installation

1. Download `CrgMonitorSetup.exe` from the [latest release](../../releases/latest) and run it. Windows asks for administrator rights once.
2. If the computer does not have the [PawnIO](https://pawnio.eu/) driver yet, the installer offers to download it from its author. Without it you will not see CPU, RAM and motherboard temperatures, everything else works.
3. The strip appears on the taskbar and starts with Windows from now on. You can turn that off in the menu.

The installer is not digitally signed, so Windows SmartScreen may show a warning before it starts.

You can uninstall CRG Monitor in Windows Settings. The PawnIO driver stays, because other programs may be using it.

## Using it

<img src="docs/images/menu.png" alt="The menu" width="300" align="right">

Right-click the strip to open the menu.

- **Order:** drag an item by the dots on its left.
- **What to show:** each item can show a number, a graph or both, or be hidden.
- **Add temperature:** lists every sensor that can be read right now with its current value. Pick one and name it. Most motherboards do not say what a sensor measures, so compare the value with what you expect, for example the water in your cooler.
- **Red from:** the temperature at which an added sensor turns red.
- **Look, Graph type, Colors:** see the picture below.

![The graph types in different colors](docs/images/graphs-and-colors.png)

Settings are stored in `%LOCALAPPDATA%\CrgMonitor\settings.ini`.

## What it can read

| Value | Works with | Needs PawnIO |
|---|---|---|
| CPU and RAM load | everything | no |
| GPU load and temperature | graphics cards whose driver reports them to Windows | no |
| NVMe drive temperature | NVMe drives | no |
| CPU temperature | AMD Ryzen | yes |
| RAM temperature | DDR5 modules with a sensor on boards with an AMD processor | yes |
| Motherboard sensors | boards with a Nuvoton NCT6683, NCT6686 or NCT6687 chip | yes |

A value that cannot be read is shown as `–`, never as an old or made-up number.

So far it has been tested only on one desktop with a Ryzen processor, a Radeon graphics card, DDR5 memory and an NCT6686 chip. Reports from other computers are welcome.

Windows 10 (21H2 or newer) is only checked automatically, on a Windows Server with the same taskbar. Nobody has used CRG Monitor on it yet.

Not supported: temperatures of Intel processors, and liquid coolers that report their temperature only over USB.

## How it works

- `CrgMonitor.exe` draws the strip and runs without administrator rights.
- `CrgMonitorTemp.exe` is a small Windows service that reads the temperatures which need the driver. It publishes them in shared memory that the app can only read, and it accepts no commands.
- The service only reads sensors. The motherboard chip also controls fans and pumps, so a test makes sure that the service never writes to its value registers.

Some anti-cheat systems are known to object to low-level drivers such as PawnIO. If a game complains, uninstall PawnIO and restart Windows. CRG Monitor keeps working without those temperatures.

## Building

You need Windows 11, the [.NET 11 SDK](https://dotnet.microsoft.com/download), the *Desktop development with C++* workload of Visual Studio or its Build Tools (for Native AOT), and [Inno Setup 6](https://jrsoftware.org/isinfo.php) for the installer.

```powershell
.\build.ps1
```

This runs the tests and creates `artifacts\CrgMonitorSetup.exe`. Without Inno Setup it builds only the two programs.

| Folder | Content |
|---|---|
| `src/CrgMonitor` | the app: strip, menu, GPU and drive sensors |
| `src/CrgMonitor.TempService` | the temperature service |
| `src/CrgMonitor.Core` | layout, colors, settings and sensor decoding without Windows calls |
| `tests` | tests of all three parts. They use a pretend driver and a pretend taskbar, so they change nothing on your computer |
| `installer` | the installer script and its check, which runs only on the clean computers of GitHub Actions |
| `docs/superpowers` | design notes, in Slovak |

The translations were not checked by native speakers. Corrections are welcome, the menu texts are in [MenuTexts.cs](src/CrgMonitor.Core/MenuTexts.cs) and the installer messages in [CrgMonitor.iss](installer/CrgMonitor.iss).

## License

CRG Monitor is released under the [MIT License](LICENSE).

The PawnIO modules in [third_party/pawnio](third_party/pawnio) are by namazso and contributors and are licensed under LGPL-2.1-or-later. The PawnIO driver is a separate program with its own license and is not part of this repository.
