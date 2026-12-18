<img src="docs/images/icon.svg" alt="" width="72" align="right">

# CRG Monitor

[![Tests](https://github.com/Codectra/CRG-Monitor/blob/badges/tests.svg?raw=true)](https://github.com/Codectra/CRG-Monitor/actions/workflows/tests.yml)
[![Coverage](https://github.com/Codectra/CRG-Monitor/blob/badges/coverage.svg?raw=true)](https://github.com/Codectra/CRG-Monitor/actions/workflows/tests.yml)
[![Release](https://github.com/Codectra/CRG-Monitor/blob/badges/release.svg?raw=true)](https://github.com/Codectra/CRG-Monitor/releases/latest)
[![Downloads](https://github.com/Codectra/CRG-Monitor/blob/badges/downloads.svg?raw=true)](https://github.com/Codectra/CRG-Monitor/releases)

A small, light monitor for the taskbar of Windows 10 and 11. It shows the load and temperature of the CPU, GPU and RAM and the temperature of your drive right on the taskbar, next to the tray arrow, so you never have to open anything to see them.

![Three of the looks with every graph type, in different colors](docs/images/graphs-and-colors.png)

- **Light.** Two native programs without a framework to install. Together they use less than 20 MB of private memory and less than 1 % of one processor core.
- **Any temperature you like.** Add motherboard sensors, NVMe drives or single memory modules, give them your own names and choose the temperature at which they turn red.
- **Your look.** Five layouts in three widths, five graph types and five color sets, for dark and light taskbars.
- **14 languages.** English by default, the others are in the menu.
- **Updates with one click.** The strip tells you about a new version. Nothing pops up and nothing is installed by itself.
- **No telemetry.** The app connects to the internet only to ask GitHub for the newest version and to download it when you click. It sends nothing about you or your computer, and you can turn it off.

## Installation

You need 64-bit Windows 11, or Windows 10 version 21H2 or newer, on an Intel or AMD processor.

1. Download `CrgMonitorSetup.exe` from the [latest release](../../releases/latest) and run it. Windows asks for administrator rights once.
2. If the computer does not have the [PawnIO](https://pawnio.eu/) driver yet, the installer offers to download it from its author. Without it you will not see CPU, RAM and motherboard temperatures, everything else works.
3. The strip appears on the taskbar and starts with Windows from now on. You can turn that off in the menu.

The installer is not digitally signed, so Windows SmartScreen may show a warning before it starts.

### Updates

A minute after it starts and then once a day, the app asks GitHub whether there is a newer version. If there is one, a small orange dot appears in the corner of the strip and the menu offers **Update to** with its number. One click downloads it and starts the installer, Windows asks for administrator rights, and the strip comes back by itself. Your settings stay. If somebody else is signed in to the same computer, their strip comes back when they sign in again.

Every update is signed by the author, and the app refuses one without the right signature. Turn off **Check for updates** in the menu and the app never connects to the internet.

### Uninstalling

You can uninstall CRG Monitor in Windows Settings. Your settings are deleted too. If the installer of CRG Monitor installed the PawnIO driver, you are asked whether to remove it as well. The answer is No unless you pick Yes, because other programs may be using it. A silent uninstall, for example with winget, keeps it; add `/REMOVEPAWNIO` to remove it too.

## Using it

<img src="docs/images/menu.png" alt="The menu" width="250" align="right">

Right-click the strip to open the menu.

- **Order:** drag an item by the dots on its left.
- **What to show:** each item can show a number, a graph or both, or be hidden. The NVMe drive with Windows is there from the first start, you can also remove it.
- **Add temperature:** lists every sensor that can be read right now with its current value. Pick one and name it. Most motherboards do not say what a sensor measures, so compare the value with what you expect, for example the water in your cooler.
- **Red from:** the temperature at which an added sensor turns red.
- **Width:** narrow leaves more room for icons on a small screen, wide has longer graphs. If the strip would take more than 40 % of the taskbar, it gets narrower by itself.
- **Look, Graph type, Colors:** the picture at the top has every graph type and color set, the one below has all five looks.
- **Support CRG Monitor:** opens the [Ko-fi page](https://ko-fi.com/codectra) of the project in your browser. The app itself sends nothing.

<br clear="right">

![The five looks, and the first one on a light taskbar](docs/images/looks.png)

Settings are stored in `%LOCALAPPDATA%\CrgMonitor\settings.ini`.

## What it can read

| Value | Works with | Needs PawnIO |
|---|---|---|
| CPU and RAM load | everything | no |
| GPU load and temperature | graphics cards whose driver reports them to Windows | no |
| NVMe drive temperature | NVMe drives | no |
| CPU temperature | AMD Ryzen; Intel Core of the 2nd generation (2011) or newer; most AMD FX, A-series and Athlon processors since 2012 | yes |
| RAM temperature | DDR5 modules, and those DDR4 and DDR3 modules that have a sensor | yes |
| Motherboard sensors | boards with a Nuvoton NCT6683, NCT6686, NCT6687 or NCT6775 to NCT6799 chip, or an ITE IT86xx or IT87xx chip | yes |

A value that cannot be read is shown as `–`, never as a made-up number. When a sensor stops answering, its last value stays for a few seconds, for memory at most a minute.

Not supported: liquid coolers that report their temperature only over USB, the memory of Intel workstations and servers, and the sensors of most notebook motherboards.

## Tested on

| Computer | What is inside | Result |
|---|---|---|
| **Desktop**<br>Windows 11 Pro 26H2 | AMD Ryzen 7 9800X3D<br>AMD Radeon RX 9070 XT<br>DDR5 memory, Samsung 990 PRO drive<br>ASRock X870 Steel Legend WiFi<br>Nuvoton NCT6686 sensor chip | Everything works |
| **Notebook**<br>Windows 11 | Intel Core i9-14900HX<br>NVIDIA GeForce RTX 5070 Laptop<br>Intel UHD Graphics<br>32 GB memory, NVMe drive | Everything works |
| **Notebook MSI GE72 2QF Apache Pro**<br>Windows 10 Pro 22H2 | Intel Core i7-5700HQ<br>NVIDIA GeForce GTX 970M<br>DDR3L memory | Everything works |

Every change is also installed, run and removed on clean virtual computers with Windows Server 2025 and Windows Server 2022, the second one with the taskbar of Windows 10. They have no sensors.

**Not tried on a real computer yet:** Intel processors of other generations than the 5th and the 14th, AMD processors before Ryzen, computers with only Intel graphics, the temperature of DDR4 and DDR3 memory, and all other motherboard chips. Reading these processors, memory modules and chips follows what the Linux drivers and LibreHardwareMonitor know about them, and is tested only with pretend hardware.

If you have such a computer, please [tell us](../../issues) how it went, also when everything works. This prints what the service can read, run it in PowerShell as administrator:

```powershell
& "$env:ProgramFiles\CRG Monitor\CrgMonitorTemp.exe" --once
```

## How it works

- `CrgMonitor.exe` draws the strip and runs without administrator rights.
- For a check or an update it starts itself once more for a moment, so the strip stays small and a problem with the network cannot stop it.
- `CrgMonitorTemp.exe` is a small Windows service that reads the temperatures which need the driver. It publishes them in shared memory that the app can only read, and it accepts no commands.
- The service only reads sensors. The motherboard chip also controls fans and pumps, so tests make sure that the service writes to it only to choose what to read. The one exception is a setting by which some Nuvoton chips hide their sensors, the service turns it off.

Some anti-cheat systems are known to object to low-level drivers such as PawnIO. If a game complains, uninstall PawnIO and restart Windows. CRG Monitor keeps working without those temperatures.

## Building

You need Windows 11, the [.NET 11 SDK](https://dotnet.microsoft.com/download), the *Desktop development with C++* workload of Visual Studio or its Build Tools (for Native AOT), and [Inno Setup 6](https://jrsoftware.org/isinfo.php) for the installer. Signing updates also needs PowerShell 7.

```powershell
.\build.ps1
```

This runs the tests and creates `artifacts\CrgMonitorSetup.exe`. Without Inno Setup it builds only the two programs.

<details>
<summary>Releasing a new version (for the author)</summary>

1. Before the very first release, run `installer\new-update-key.ps1` in PowerShell 7. It creates the private key for signing updates and writes its public half into `UpdateKey.cs`. Back up the file with the key and its password. Without them no installed copy can ever be updated again.
2. Change the version in `Directory.Build.props` and merge it.
3. Run `.\build.ps1` and then `installer\sign-update.ps1`, which asks for the password and creates `artifacts\update.txt`.
4. Create a release with the tag `v` and the version, for example `v1.1.0`, and add `CrgMonitorSetup.exe` and `update.txt` to it.
5. For winget, run `installer\winget-manifest.ps1`, which describes the release in `artifacts\winget`, and after the release is public `installer\winget-submit.ps1`. It checks that the installer in the release is the described one and opens a pull request at [microsoft/winget-pkgs](https://github.com/microsoft/winget-pkgs) from the account that `gh` is signed in to. The first time a bot asks you to agree to the Contributor License Agreement of Microsoft there. Every version needs its own pull request.

A version that you build yourself offers the official updates too. If you do not want that, empty the key in `UpdateKey.cs`.

</details>

| Folder | Content |
|---|---|
| `src/CrgMonitor` | the app: strip, menu, GPU and drive sensors |
| `src/CrgMonitor.TempService` | the temperature service |
| `src/CrgMonitor.Core` | layout, colors, settings and sensor decoding without Windows calls |
| `tests` | tests of all three parts. They use a pretend driver and a pretend taskbar, so they change nothing on your computer |
| `installer` | the installer script, its check, which runs only on the clean computers of GitHub Actions, and the scripts that sign updates and describe them for winget |
| `docs/superpowers` | design notes, in Slovak |

The translations were not checked by native speakers. Corrections are welcome, the menu texts are in [MenuTexts.cs](src/CrgMonitor.Core/MenuTexts.cs) and the installer messages in [CrgMonitor.iss](installer/CrgMonitor.iss).

## Support

CRG Monitor is free. If it is useful to you, you can buy the author a coffee on [Ko-fi](https://ko-fi.com/codectra). It helps to keep the app updated and to add more hardware.

## License

CRG Monitor is released under the [MIT License](LICENSE).

The PawnIO modules in [third_party/pawnio](third_party/pawnio) are by namazso and contributors and are licensed under LGPL-2.1-or-later. The PawnIO driver is a separate program with its own license and is not part of this repository.
