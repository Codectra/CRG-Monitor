# Údaje o počítači – plán

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Riadok „Údaje o počítači“ v menu pásika otvorí okno so správou o počítači, ktorú sa dá jedným tlačidlom skopírovať, a `--once` zmizne.

**Architecture:** Čisté časti sú v `CrgMonitor.Core`: čítanie tabuľky SMBIOS, stav služby v zdieľanej pamäti, zostavenie textu správy. Aplikácia zbiera údaje bez práv správcu (register, SMBIOS, D3DKMT, posledné meranie pásika) a ukazuje ich v okne zostavenom z DLGTEMPLATE ako `NameDialog`. Služba pridá na koniec zdieľanej pamäte čísla čipov a krátky text o tom, čo nefunguje.

**Tech Stack:** C# .NET net11.0-windows, NativeAOT, Win32 cez LibraryImport, xunit.

**Spec:** `docs/superpowers/specs/2026-12-18-udaje-o-pocitaci-design.md`

## Global Constraints

- NativeAOT: žiadne WMI ani `System.Management`, žiadne nové NuGet balíky. Win32 cez `LibraryImport` v `Native.cs`. `Microsoft.Win32.Registry` sa už používa a je v poriadku.
- `CrgMonitor.Core` nevolá Win32, iba čisté funkcie.
- Kód, komentáre, názvy testov a commity sú po anglicky, jednoduchými vetami ako doterajší kód.
- Text správy je po anglicky. Texty okna a menu sú vo všetkých jazykoch `Language` (14).
- Správa nikdy neobsahuje názov počítača, meno používateľa, sériové čísla, IP ani MAC adresu.
- Služba neprijíma príkazy. Zdieľaná pamäť ostáva pre používateľov len na čítanie (`D:P(A;;GA;;;SY)(A;;GR;;;IU)`).
- Nové hodnoty idú na koniec rámca a celý rámec sa zmestí do jednej stránky (4096 bajtov), lebo `Sampler` mapuje celé stránky a pri staršej službe číta nuly.
- Pracovné súbory majú CRLF, overiť `git ls-files --eol`. Na úpravy používať nástroj Edit, nie `sed -i`.
- Lokálne nespúšťať testy `[ServerFact]` ani inštalátor. Nesiahať na bežiaci pásik, službu `CrgMonitorTemp` ani PawnIO.
- Oba programy spolu pod 20 MB (kontroluje `test-install.ps1`).
- Celé testy: `dotnet test tests/CrgMonitor.Tests`, očakávané `Failed: 0`.

## Review Focus

1. Poškodená alebo skrátená tabuľka SMBIOS, index reťazca 0 alebo mimo zoznamu: parser nehádže, chýbajúce pole je `null`. Test v úlohe 1.
2. Zástupné texty výrobcov („To Be Filled By O.E.M.“, „Default string“, „System Product Name“…) sa berú ako chýbajúce. Test v úlohe 1.
3. Služba nebeží, nie je nainštalovaná alebo je staršia: správa to povie slovami a nič nehádže. Testy v úlohách 3 a 4.
4. Schránku práve drží iný program: Kopírovať nespadne, skúsi to znova niekoľkokrát a potom to vzdá. Úloha 5.
5. Notebook s dvoma grafikami: teplota je pri tej, ktorú meria pásik, druhá je bez teploty. Test v úlohe 3.

---

### Task 1: Tabuľka SMBIOS

**Files:**
- Create: `src/CrgMonitor.Core/Smbios.cs`
- Test: `tests/CrgMonitor.Tests/SmbiosTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  public sealed record MemoryModule(int SizeMb, string Type); // Type "DDR5", "LPDDR4"…, "" keď nie je známy
  public sealed record MachineInfo(string? Maker, string? Model, string? BoardMaker, string? BoardModel, bool? IsNotebook, IReadOnlyList<MemoryModule> Memory)
  {
      public static readonly MachineInfo Unknown = new(null, null, null, null, null, []);
  }
  public static class Smbios { public static MachineInfo Parse(ReadOnlySpan<byte> raw); }
  ```

Formát, ktorý vracia `GetSystemFirmwareTable('RSMB')`: 8 bajtov hlavičky (4 bajty, potom `uint` dĺžka tabuľky), potom štruktúry. Štruktúra: typ (1 B), dĺžka formátovanej časti (1 B), handle (2 B), formátovaná časť, za ňou reťazce ukončené nulou, celé ukončené dvoma nulami. Index reťazca 1 je prvý, 0 znamená žiadny. Typ 127 je koniec.

| Typ | Pole | Posun |
|-----|------|-------|
| 1 | Maker, Model | 0x04, 0x05 |
| 2 | BoardMaker, BoardModel | 0x04, 0x05 |
| 3 | typ skrinky = bajt & 0x7F | 0x05 |
| 17 | veľkosť (word) | 0x0C |
| 17 | rozšírená veľkosť v MB (dword), keď je veľkosť 0x7FFF | 0x1C |
| 17 | typ pamäte (byte) | 0x12 |

- Veľkosť 0 je prázdny slot, 0xFFFF neznáma: oba sa preskočia. Nastavený bit 15 znamená kilobajty.
- Typy pamäte: 0x12 DDR, 0x13 DDR2, 0x18 DDR3, 0x1A DDR4, 0x1B LPDDR, 0x1C LPDDR2, 0x1D LPDDR3, 0x1E LPDDR4, 0x22 DDR5, 0x23 LPDDR5, inak "".
- Notebook sú skrinky {8, 9, 10, 14, 30, 31, 32}. Iný známy typ je `false`, chýbajúci typ 3 je `null`.
- Sériové čísla sa nečítajú vôbec.
- Zástupné texty sú `null` (bez ohľadu na veľkosť písmen a medzery na okrajoch): "", "To Be Filled By O.E.M.", "Default string", "System Product Name", "System manufacturer", "Not Applicable", "Not Specified", "O.E.M.", "None".

- [ ] **Step 1: Napísať testy.** Pomocníci v testovom súbore: `static byte[] Structure(byte type, byte[] formatted, params string[] strings)` (formatted začína za 4-bajtovou hlavičkou štruktúry) a `static byte[] Table(params byte[][] structures)` (pridá 8-bajtovú hlavičku a typ 127).
  - `A_desktop_board_and_two_ddr5_modules_are_read`:
    - vstup: typ 1 s dvomi „To Be Filled By O.E.M.“, typ 2 „ASRock“ / „X870 Steel Legend WiFi“, typ 3 skrinka 3, dva typy 17 s veľkosťou 32768 a typom 0x22, jeden typ 17 s veľkosťou 0;
    - očakávané: `Maker` a `Model` null, doska „ASRock“ a „X870 Steel Legend WiFi“, `IsNotebook == false`, `Memory` je dvakrát `(32768, "DDR5")`.
  - `A_notebook_is_recognized_by_its_chassis`:
    - vstup: typ 1 „Micro-Star International Co., Ltd.“ / „GE72 2QF“, skrinka 10, modul s veľkosťou 0x7FFF, rozšírenou 16384 a typom 0x18;
    - očakávané: `IsNotebook == true`, `Memory == [(16384, "DDR3")]`.
  - `Serial_numbers_never_leave_the_table`: typ 1 so sériovým číslom „SN-SECRET-1“ (index na 0x07), typ 2 s „SN-SECRET-2“ (0x07), typ 17 s „SN-SECRET-3“ (0x18). `Smbios.Parse(...).ToString()` a každý reťazec v `Memory` neobsahujú „SECRET“.
  - `A_broken_table_gives_what_it_can`:
    - vstup: platný typ 2, potom štruktúra s indexom reťazca 9 pri jednom reťazci, potom štruktúra, ktorej dĺžka presahuje koniec poľa;
    - očakávané: žiadna výnimka, doska z prvej štruktúry je prečítaná. `Smbios.Parse([])` vráti `MachineInfo.Unknown`.
- [ ] **Step 2: Spustiť a vidieť zlyhanie.** `dotnet test tests/CrgMonitor.Tests --filter SmbiosTests`. Očakávané: nekompiluje sa, `Smbios` neexistuje.
- [ ] **Step 3: Implementovať `Smbios.Parse`** podľa tabuľky vyššie. Každé čítanie kontroluje hranice a nič nehádže.
- [ ] **Step 4: Spustiť znova.** Očakávané: 4 prešli.
- [ ] **Step 5: Commit** `Read the maker, board, chassis and memory from the SMBIOS table`.

### Task 2: Stav služby v zdieľanej pamäti

**Files:**
- Modify: `src/CrgMonitor.Core/Temperatures.cs` (`TemperatureFrame`)
- Modify: `src/CrgMonitor.TempService/Publisher.cs`
- Create: `src/CrgMonitor/ServiceInfo.cs`
- Test: `tests/CrgMonitor.Tests/TemperatureTests.cs`, `tests/CrgMonitor.Tests/ServiceTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  // Core
  /// <param name="Text">One line in English for each part that does not work, for example "RAM: no sensor found.".</param>
  public sealed record ServiceState(IReadOnlyList<int> ChipIds, string Text);
  public static void TemperatureFrame.Write(Span<byte> frame, Temperatures values, long tickMs, ServiceState? state = null);
  /// Null when there is no fresh frame, or the service is older and does not publish its state.
  public static ServiceState? TemperatureFrame.ReadState(ReadOnlySpan<byte> frame, long nowMs, int maxAgeMs = 5000);
  // App
  internal static class ServiceInfo { public static (bool Publishes, ServiceState? State) Read(string section = TemperatureFrame.SectionName); }
  ```

Za doterajšie bajty druhov snímačov pribudne, každé ako `int`:
- značka stavu `0x53475243` („CRGS“),
- počet čipov (najviac 2),
- dve čísla čipov,
- dĺžka textu v bajtoch,
- 400 bajtov textu v UTF-8.

Dlhší text sa skráti tak, aby nerozdelil znak. Zápis je v tom istom zámku sekvencie ako teploty. Rámec bez značky znamená `null`. `Read` ostáva, ako je.

`Publisher.Run` zapíše stav pri každom zápise:
- čipy z `_board.ChipIds`,
- riadok pre každú časť, ktorej čítanie vrátilo `null`:
  - `CPU: {_cpu.Problem ?? "no temperature."}`,
  - `RAM: {_ram.Problem ?? "no sensor found."}`,
  - `Board: {_board.Problem ?? "no sensors found."}`,
- riadky sú spojené `\n`.

`ServiceInfo.Read` otvorí mapovanie iba na čítanie (`OpenFileMappingW`, `MapViewOfFile` s veľkosťou 0, ako `Sampler.ReadService`) a hneď ho zavrie:
- `Publishes` je true, keď `TemperatureFrame.Read` vráti čerstvý rámec, teda keď je aspoň jedna hodnota nenulová alebo je prítomná značka stavu;
- výnimky aj neexistujúce mapovanie dávajú `(false, null)`.

- [ ] **Step 1: Napísať testy.**
  - `TemperatureTests.The_state_of_the_service_travels_with_the_temperatures`: `Write` s `new ServiceState([0xD441], "RAM: no sensor found.")`. `ReadState` vráti rovnaké čipy aj text a `Read` rovnaké teploty ako predtým.
  - `TemperatureTests.A_frame_without_a_state_reads_as_an_older_service`: `Write` bez stavu do poľa veľkosti 4096 vráti `ReadState == null` a `Read` stále vráti teploty.
  - `TemperatureTests.The_state_comes_after_everything_older_apps_read`: dva rámce, s otvoreným a bez stavu, majú rovnakých prvých `TemperatureFrame.Size - StateSize` bajtov. `StateSize` je `internal const`. Platí `TemperatureFrame.Size <= 4096`.
  - `TemperatureTests.A_long_text_is_cut_between_letters`: text z 1000 znakov „é“. Prečítaný text má najviac 400 bajtov v UTF-8, neobsahuje `'�'` a končí sa „é“.
  - `ServiceTests.The_service_tells_which_chip_it_found_and_what_does_not_work`:
    - príprava: rovnaké falošné ovládače ako v `Temperatures_travel_from_the_driver_through_the_service_to_the_strip`, ale bez pamätí v `ram`;
    - postup: `RunningStrip.WaitUntil(() => ServiceInfo.Read(section).State is { } state && state.ChipIds.SequenceEqual([0xD441]) && state.Text.Contains("RAM: "))`;
    - po zastavení služby `ServiceInfo.Read(section)` vráti `(false, null)`.
- [ ] **Step 2: Spustiť a vidieť zlyhanie.** `--filter "TemperatureTests|ServiceTests"`. Očakávané: nekompiluje sa.
- [ ] **Step 3: Implementovať** `ServiceState`, `Write` s parametrom `state`, `ReadState`, zápis stavu v `Publisher.Run` a `ServiceInfo.Read`.
- [ ] **Step 4: Spustiť znova.** Očakávané: všetky prešli, aj doterajšie testy služby.
- [ ] **Step 5: Commit** `Publish which board chip the service found and what it cannot read`.

### Task 3: Text správy

**Files:**
- Create: `src/CrgMonitor.Core/PcReport.cs`
- Test: `tests/CrgMonitor.Tests/PcReportTests.cs`

**Interfaces:**
- Consumes: `MachineInfo`, `MemoryModule` (úloha 1), `ServiceState` (úloha 2), `SensorReading`, `SensorId` (existujú).
- Produces:
  ```csharp
  /// <param name="Gpus">Names of the graphics, the one whose temperature the strip shows first.</param>
  /// <param name="Sensors">The temperatures the strip sees now.</param>
  public sealed record PcFacts(string AppVersion, string Windows, MachineInfo Machine, string? Cpu, IReadOnlyList<string> Gpus,
      IReadOnlyList<SensorReading> Sensors, bool ServiceInstalled, bool ServicePublishes, ServiceState? State, string? PawnIoVersion);
  public static class PcReport
  {
      public static string Build(PcFacts facts); // riadky spojené "\r\n", invariantná kultúra
      public static string? ChipName(int id);
  }
  ```

Riadky v tomto poradí. Teplota je `– {t:F1} °C`, chýbajúca je `– no temperature, {dôvod}`. Pomlčka je `–` (U+2013).

```
CRG Monitor {AppVersion}
{Windows}, notebook|desktop              (časť ", …" chýba, keď IsNotebook je null)
Computer: {Maker} {Model}                (iba keď je aspoň jedno známe)
Board: {BoardMaker} {BoardModel}         (iba keď je aspoň jedno známe)
CPU: {Cpu ?? "unknown"} – …              (temp:cpu)
GPU: {Gpus[0]} – …                       (temp:gpu); ďalšie grafiky iba "GPU: {meno}"; bez grafiky "GPU: none found"
RAM: {súčet GB} GB {typ}, {n} modules – … (temp:ram; typ prvého modulu; bez modulov "RAM: unknown – …")
Disk: {model} – {t} °C                   (každý disk:*; žiadny: "Disk: no NVMe drive with a temperature")
Sensor chip: {meno} (0x{id:X4}), {k} sensors  |  Sensor chip: none found, {dôvod}
Service: running|stopped|not installed, PawnIO {verzia}|PawnIO not installed
```

Dôvody chýbajúcej hodnoty:
- **Služba publikuje stav:** použije sa text riadku zo `State.Text`, ktorý začína „CPU: “, „RAM: “ alebo „Board: “, bez tejto predpony.
- **Služba nepublikuje:** „the service is not running“ (nie pre GPU a disky, tie číta aplikácia).
- **Služba publikuje, ale `State` je null:** „the service is older and does not say why“.
- **Grafika bez teploty:** „Windows does not report it“.

`k` je počet `board:*` v `Sensors`. Pri viacerých čipoch je v riadku `Sensor chip` každý čip, oddelený „, “.

`ChipName` skúša v tomto poradí:
1. presne `0xD42A`: „Nuvoton NCT6796D-R“;
2. `id & 0xFFF0` v {0xC730 NCT6683, 0xD440 NCT6686, 0xD590 NCT6687};
3. `id & 0xFFF8` v {0xB470 NCT6775, 0xC330 NCT6776, 0xC560 NCT6779, 0xC800 NCT6791, 0xC910 NCT6792, 0xD120 NCT6793, 0xD350 NCT6795, 0xD420 NCT6796, 0xD428 NCT6798, 0xD450 NCT6797, 0xD800 NCT6799/NCT6701} s predponou „Nuvoton “;
4. `0x8600..0x87FF`: `$"ITE IT{id:X4}"`;
5. inak `null`, a riadok potom ukáže iba číslo.

- [ ] **Step 1: Napísať testy.**
  - `Everything_that_works_is_listed_with_its_temperature`: počítač autora (údaje z README, 2 moduly DDR5 po 32768 MB, čip 0xD441, 4 snímače dosky, disk „Samsung SSD 990 PRO 4TB“, PawnIO „2.0.1“, Windows „Windows 11 Pro 26H2 (26300.1000)“). `Assert.Equal` na celý očakávaný text, ktorý zodpovedá náčrtu v spec.
  - `Each_missing_value_says_why`:
    - vstup: `State.Text = "RAM: no sensor found.\nBoard: no sensors found."`, bez `temp:ram` a `board:*`, `ChipIds = []`;
    - očakávané riadky: `RAM: 32 GB DDR4, 2 modules – no temperature, no sensor found.` a `Sensor chip: none found, no sensors found.`
  - `Without_the_service_the_report_says_it_is_not_running`: `ServicePublishes = false`, `ServiceInstalled = true`. Očakávané: `CPU: … – no temperature, the service is not running` a riadok začínajúci `Service: stopped`. Pri `ServiceInstalled = false` riadok začína `Service: not installed`.
  - `An_older_service_does_not_say_why`: `ServicePublishes = true`, `State = null`, bez `temp:cpu`. Riadok CPU končí „the service is older and does not say why“.
  - `A_notebook_with_two_graphics_shows_the_temperature_at_the_measured_one`:
    - vstup: `Gpus = ["NVIDIA GeForce RTX 5070 Laptop GPU", "Intel(R) UHD Graphics"]`, `temp:gpu` 45, `IsNotebook = true`;
    - očakávané riadky: `GPU: NVIDIA GeForce RTX 5070 Laptop GPU – 45.0 °C` a `GPU: Intel(R) UHD Graphics`, a druhý riadok sa končí „, notebook“.
  - `Known_chips_have_a_name`: `ChipName(0xD441) == "Nuvoton NCT6686"`, `ChipName(0xD42A) == "Nuvoton NCT6796D-R"`, `ChipName(0xD428) == "Nuvoton NCT6798"`, `ChipName(0x8689) == "ITE IT8689"`, `ChipName(0x1234) is null`.
- [ ] **Step 2: Spustiť a vidieť zlyhanie.** `--filter PcReportTests`. Očakávané: nekompiluje sa.
- [ ] **Step 3: Implementovať `PcReport.Build` a `ChipName`.**
- [ ] **Step 4: Spustiť znova.** Očakávané: 6 prešlo.
- [ ] **Step 5: Commit** `Write a report about the computer for the README table`.

### Task 4: Zber údajov v aplikácii

**Files:**
- Create: `src/CrgMonitor/PcFactsReader.cs`
- Modify: `src/CrgMonitor/Native.cs` (`GetSystemFirmwareTable`)
- Modify: `src/CrgMonitor/GpuProbe.cs` (statické `Names()`)
- Test: `tests/CrgMonitor.Tests/PcFactsReaderTests.cs`

**Interfaces:**
- Consumes: `Smbios.Parse` (úloha 1), `ServiceInfo.Read` (úloha 2), `PcFacts` a `PcReport.Build` (úloha 3), `Update.CurrentVersionText`.
- Produces:
  ```csharp
  internal static class PcFactsReader { public static PcFacts Read(IReadOnlyList<SensorReading> sensors, string section = TemperatureFrame.SectionName); }
  // GpuProbe: names of real adapters, the one with the most dedicated memory first (the one the strip measures)
  public static string[] Names();
  ```

Zdroje. Každý je vo vlastnom `try`, a chyba nechá iba svoju časť prázdnu:

| Údaj | Odkiaľ |
|------|--------|
| Windows | `HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion`: `ProductName`, pri `CurrentBuild >= 22000` sa „Windows 10“ nahradí „Windows 11“. Potom `DisplayVersion` a `(CurrentBuild.UBR)`, napríklad `Windows 11 Pro 26H2 (26300.1000)`. |
| Stroj | `GetSystemFirmwareTable(0x52534D42, 0, …)`: najprv veľkosť, potom údaje do `Smbios.Parse`. Pri chybe `MachineInfo.Unknown`. |
| CPU | `HKLM\HARDWARE\DESCRIPTION\System\CentralProcessor\0`, `ProcessorNameString`, `Trim()` |
| Grafiky | `GpuProbe.Names()`: rovnaké vyraďovanie virtuálnych adaptérov ako `Discover`, meno je `AdapterString` (prvých 260 `char` z `QueryRegistryInfo`) |
| PawnIO | `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO`, `DisplayVersion`, 64-bitový pohľad |
| Služba nainštalovaná | existuje `HKLM\SYSTEM\CurrentControlSet\Services\CrgMonitorTemp` |
| Služba publikuje, stav | `ServiceInfo.Read(section)` |
| Teploty | parameter `sensors`, teda posledné meranie pásika |

- [ ] **Step 1: Napísať testy.**
  - `The_facts_of_this_computer_can_be_read_without_admin_rights`: `PcFactsReader.Read([], NewSection())` nič nehodí a vráti:
    - `Windows` začínajúci „Windows “,
    - neprázdne `AppVersion`,
    - `ServicePublishes == false` (neexistujúca sekcia).

    Beží lokálne aj na GitHube a iba číta.
  - `The_report_never_holds_the_name_of_the_computer_or_the_user`: `PcReport.Build(PcFactsReader.Read([], NewSection()))` neobsahuje `Environment.MachineName` ani `Environment.UserName` (porovnanie bez ohľadu na veľkosť písmen).
- [ ] **Step 2: Spustiť a vidieť zlyhanie.** `--filter PcFactsReaderTests`. Očakávané: nekompiluje sa.
- [ ] **Step 3: Implementovať** `Names()`, `GetSystemFirmwareTable` a `PcFactsReader.Read`.
- [ ] **Step 4: Spustiť znova.** Očakávané: 2 prešli.
- [ ] **Step 5: Commit** `Gather the facts about the computer without administrator rights`.

### Task 5: Okno so správou a schránka

**Files:**
- Create: `src/CrgMonitor/ReportDialog.cs`
- Modify: `src/CrgMonitor/Native.cs` (`OpenClipboard`, `EmptyClipboard`, `SetClipboardData`, `CloseClipboard`, `GlobalAlloc`, `GlobalLock`, `GlobalUnlock`, `GlobalFree`)

**Interfaces:**
- Produces:
  ```csharp
  internal static class ReportDialog
  {
      public const int CopyId = 3, CloseId = 2, TextId = 100;
      public static void Show(nint owner, MenuTexts texts, string report);
      /// False when the clipboard stays busy.
      internal static bool Copy(nint owner, string text);
  }
  ```

Okno je modálne ako `NameDialog`: `DialogBoxIndirectParamW` s DLGTEMPLATE v pamäti, písmo Segoe UI 9.
- Nadpis je `texts.PcDetails`, rozmer 260 × 170 DLU.
- Pole s textom `TextId`: `ES_MULTILINE (0x4) | ES_AUTOVSCROLL (0x40) | ES_READONLY (0x800) | WS_VSCROLL (0x200000) | WS_BORDER | WS_TABSTOP`. Text sa nastaví vo `WM_INITDIALOG`.
- Tlačidlá dolu vpravo:
  - `CopyId` s textom `texts.Copy`, predvolené,
  - `CloseId` s textom `texts.Close`. Má id `IDCANCEL`, takže ho zavrie aj Esc.

`Copy`:
- `OpenClipboard(owner)` skúsi najviac 5-krát, s pauzou 50 ms;
- potom `EmptyClipboard`, `GlobalAlloc(GMEM_MOVEABLE = 0x2)` s UTF-16 textom a nulou na konci a `SetClipboardData(CF_UNICODETEXT = 13)`;
- pri zlyhaní `SetClipboardData` zavolá `GlobalFree`, nakoniec vždy `CloseClipboard`.

Lokálne sa nič netestuje, lebo test by prepísal schránku používateľa. Overí ho test na obrazovke v úlohe 6.

- [ ] **Step 1: Implementovať `ReportDialog` a funkcie v `Native.cs`.**
- [ ] **Step 2: Build.** `dotnet build tests/CrgMonitor.Tests`. Očakávané: `Build succeeded`, bez varovaní o AOT.
- [ ] **Step 3: Commit** `Show the report in a window that can copy it`.

### Task 6: Riadok v menu a texty

**Files:**
- Modify: `src/CrgMonitor.Core/MenuCommand.cs` (`Report = 8`)
- Modify: `src/CrgMonitor.Core/MenuTexts.cs` (polia `PcDetails`, `Copy`, `Close` za `Support`, vo všetkých jazykoch)
- Modify: `src/CrgMonitor/StripMenu.cs` (riadok medzi oddeľovačom a riadkom s verziou)
- Modify: `src/CrgMonitor/StripWindow.cs` (`Execute`, prípad `MenuCommand.Report`)
- Test: `tests/CrgMonitor.Tests/StripMenuTests.cs`, `tests/CrgMonitor.Tests/OnScreenTests.cs`

**Interfaces:**
- Consumes: `ReportDialog` (úloha 5), `PcFactsReader.Read` (úloha 4), `PcReport.Build` (úloha 3).

Texty (`PcDetails`, `Copy`, `Close`):

| Jazyk | Texty |
|-------|-------|
| en | About this PC, Copy, Close |
| sk | Údaje o počítači, Kopírovať, Zavrieť |
| cs | Údaje o počítači, Kopírovat, Zavřít |
| pl | Informacje o komputerze, Kopiuj, Zamknij |
| hu | A számítógép adatai, Másolás, Bezárás |
| de | Infos zum PC, Kopieren, Schließen |
| uk | Відомості про комп’ютер, Копіювати, Закрити |
| es | Datos del equipo, Copiar, Cerrar |
| fr | Informations sur le PC, Copier, Fermer |
| it | Informazioni sul PC, Copia, Chiudi |
| pt | Dados do computador, Copiar, Fechar |
| ru | Сведения о компьютере, Копировать, Закрыть |
| zh | 电脑信息, 复制, 关闭 |
| ja | PC の情報, コピー, 閉じる |

`Execute` pre `MenuCommand.Report` urobí toto:
- nastaví `_asking = true`;
- zavolá `ReportDialog.Show(_controller, texts, PcReport.Build(PcFactsReader.Read(_snapshot.Sensors)))`;
- vo `finally` vráti `_asking = false`.

- [ ] **Step 1: Napísať testy.**
  - `StripMenuTests`: v doterajšom teste poradia posledných riadkov (riadok 154) očakávať `[CheckForUpdates, Report, Version, Update, Support, Exit]` cez `TakeLast(6)`.
  - `StripMenuTests.The_details_of_the_pc_are_offered_in_every_language`: pre každý `Language` má riadok `Report` text `MenuTexts.For(language).PcDetails` a je povolený.
  - `OnScreenTests.The_details_of_the_pc_can_be_copied` (`[ServerFact]`):
    1. otvoriť menu a zavolať `Choose(strip, fromBottom: 3)` (Exit, Support, Version, Report);
    2. počkať na viditeľné okno `#32770` vlákna pásika;
    3. poslať `PostMessageW(dialog, WM_COMMAND, ReportDialog.CopyId, 0)`;
    4. počkať, kým schránka (`OpenClipboard(0)`, `GetClipboardData(13)`) obsahuje text, ktorý začína „CRG Monitor “ a obsahuje „\r\nCPU: “;
    5. poslať `WM_COMMAND` s `ReportDialog.CloseId` a počkať, kým okno zmizne.
- [ ] **Step 2: Spustiť a vidieť zlyhanie.** `--filter StripMenuTests`. Očakávané: nekompiluje sa, chýba `MenuCommand.Report`. Testy na obrazovke sa lokálne preskočia.
- [ ] **Step 3: Implementovať** príkaz, texty, riadok v menu a `Execute`.
- [ ] **Step 4: Spustiť znova.** `dotnet test tests/CrgMonitor.Tests`. Očakávané: `Failed: 0`. Testy textov menu kontrolujú nové polia vo všetkých jazykoch.
- [ ] **Step 5: Commit** `Offer the details of the computer in the menu`.

### Task 7: Preč s `--once`

**Files:**
- Modify: `src/CrgMonitor.TempService/Program.cs` (preč `PrintOnce`, prepínač aj nepoužité `using`. Text v `RunService` bude „This is a Windows service.“)
- Modify: `README.md` (časť pod tabuľkou vyskúšaných počítačov)
- Modify: `installer/install-service.ps1` (preč blok „Reading the temperatures“, riadky 14 až 19)
- Modify: `installer/test-install.ps1` (preč riadok 18, oprava komentára na riadku 75)

Nový text v README namiesto vety s PowerShellom a bloku kódu:

> If you have such a computer, please [tell us](../../issues) how it went, also when everything works. Right-click the strip, choose **About this PC** and then **Copy**, and paste the text into the issue. It holds no names and no serial numbers.

- [ ] **Step 1: Urobiť zmeny.** Lokálny `docs/manual-tests.md` (necommitnutý) dostane test: riadok v menu, okno, Kopírovať, vloženie do Poznámkového bloku, žiadne meno ani sériové číslo.
- [ ] **Step 2: Overiť.** `git grep -n -- "--once"` v `src`, `installer` a `README.md` nič nenájde. `dotnet test tests/CrgMonitor.Tests` vráti `Failed: 0`. `ISCC /Q /O<scratchpad> installer\CrgMonitor.iss` skončí kódom 0.
- [ ] **Step 3: Commit** `Replace --once with the report in the menu`.

## Na záver

- `.\build.ps1` vypíše `Failed: 0` a `Successful compile`.
- Push vetvy `pc-report`, PR do `main`, počkať na zelené testy na oboch systémoch. Zlúčiť iba po áno v chate.
