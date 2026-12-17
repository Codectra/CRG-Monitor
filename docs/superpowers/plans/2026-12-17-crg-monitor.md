# CRG Monitor Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Ľahký pásik na paneli úloh Windows 11 s vyťažením CPU, GPU, RAM a teplotami CPU a GPU.

**Architecture:** Natívna aplikácia bez admin práv kreslí pásik a meria všetko okrem teploty CPU. Teplotu CPU číta malá služba cez PawnIO a zapisuje ju do zdieľanej pamäte. Čistá logika je v knižnici Core, aby sa dala testovať bez okna a hardvéru.

**Tech Stack:** C#, .NET 11, Native AOT, Win32 (user32, gdi32), PawnIO 2.2, xUnit 2.9.3, Inno Setup 6

**Spec:** `docs/superpowers/specs/2026-12-17-crg-monitor-design.md`

## Global Constraints

- `net11.0-windows`, `PublishAot=true`, x64, `InvariantGlobalization=true`, `OptimizationPreference=Size`.
- Bez WinForms, WPF, LibreHardwareMonitorLib a WinRing0. Aplikácia a služba nemajú žiadne NuGet závislosti.
- Spolu do 20 MB RAM a do 5 MB na disku (bez PawnIO), záťaž CPU pod 0,1 %.
- Chýbajúca hodnota sa zobrazí ako `–`, nikdy nie stará hodnota.
- Texty v menu sú po slovensky.
- Priečinok nie je git repozitár, commity v pláne nie sú.

## Review Focus

1. Prebudenie z hibernácie: prvé meranie sa zahodí, nič nespadne, hodnoty sa vrátia do dvoch meraní (úlohy 1, 2, 4).
2. PawnIO alebo služba chýba či prestane zapisovať: do 5 sekúnd sa ukáže `–`, ostatné hodnoty idú ďalej (úloha 1).
3. Reštart Prieskumníka: pásik sa vytvorí znova (úloha 3).
4. Poškodený alebo ručne upravený súbor nastavení: použijú sa predvolené hodnoty (úloha 1).
5. Zmena mierky, rozlíšenia alebo šírky oblasti pri hodinách: pásik sa presunie a neprekryje šípku (úloha 3).

## Súbory

| Súbor | Zodpovednosť |
|---|---|
| `src/CrgMonitor.Core/AppSettings.cs` | nastavenia, čítanie a zápis textu |
| `src/CrgMonitor.Core/LoadMath.cs` | výpočet percent a výber grafiky |
| `src/CrgMonitor.Core/History.cs` | hodnoty pre graf |
| `src/CrgMonitor.Core/ValueText.cs` | formátovanie hodnôt |
| `src/CrgMonitor.Core/Temperatures.cs` | dekódovanie registrov a formát zdieľanej pamäte |
| `src/CrgMonitor.Core/RamSensors.cs` | hľadanie a čítanie snímačov DDR5 |
| `src/CrgMonitor.Core/BoardSensors.cs` | hľadanie čipu na doske a čítanie jeho snímačov |
| `src/CrgMonitor.Core/StripEntry.cs` | položka pásika a názvy snímačov |
| `src/CrgMonitor/DiskProbe.cs` | teploty diskov NVMe |
| `src/CrgMonitor/NameDialog.cs` | okienko na názov teploty |
| `src/CrgMonitor/MenuDrag.cs` | ťahanie položiek v otvorenom menu za bodky |
| `src/CrgMonitor/MenuMarks.cs` | obrázky bodiek a fajky pre menu |
| `src/CrgMonitor.Core/MenuMark.cs` | kreslenie bodiek a fajky |
| `src/CrgMonitor.Core/StripColors.cs` | sady farieb, hranice a farby teplôt |
| `src/CrgMonitor.Core/GraphRaster.cs` | kreslenie typov grafu |
| `src/CrgMonitor.Core/MenuTexts.cs` | texty menu vo všetkých jazykoch |
| `src/CrgMonitor.Core/StripLayout.cs` | rozloženie pásika |
| `src/CrgMonitor/Native.cs` | Win32 deklarácie |
| `src/CrgMonitor/Sampler.cs` | meranie na vlastnom vlákne |
| `src/CrgMonitor/GpuProbe.cs` | záťaž a teplota GPU |
| `src/CrgMonitor/StripRenderer.cs` | kreslenie |
| `src/CrgMonitor/StripWindow.cs` | okno, poloha, menu |
| `src/CrgMonitor/Program.cs` | štart, jedna inštancia, zápis chýb |
| `src/CrgMonitor.TempService/Program.cs` | služba Windows |
| `src/CrgMonitor.TempService/PawnIo.cs` | prístup k PawnIO |
| `tests/CrgMonitor.Tests/*` | testy knižnice Core |
| `installer/CrgMonitor.iss` | inštalátor |

---

### Task 1: Core

**Interfaces – Produces** (namespace `CrgMonitor.Core`):

```csharp
enum DisplayMode { Number, Graph, Both }
enum MetricKind { Cpu, Gpu, Ram }
record StripEntry(string Id, bool Visible, DisplayMode Mode, int Limit, int Color, string Name)
record struct SensorReading(string Id, double Celsius)
sealed class AppSettings {
  bool ShowTemperatures; int RefreshSeconds; bool FirstRunDone;
  IReadOnlyList<StripEntry> Entries; StripEntry? Find(string id); void Add(string sensor, string name); void Update(StripEntry e); void Remove(string id); void MoveTo(int from, int to);
  static AppSettings Parse(string text); string Serialize();
}
record struct CpuTimes(ulong Idle, ulong Kernel, ulong User);
static class LoadMath {
  static double? CpuPercent(CpuTimes prev, CpuTimes now);
  static double? NodePercent(long prev, long now, double elapsed100ns);
  static int PickGpu(ReadOnlySpan<double?> loads, int primary);
}
sealed class History(int capacity) { int Count; void Add(double? v); double? this[int i]; } // 0 = najstaršia
static class ValueText { static string Percent(double? v); static string Temperature(double? v); }
record struct Temperatures(double? Cpu, double? Ram, double?[]? Board = null, double?[]? Slots = null, byte[]? BoardSources = null);
static class SensorDecoder { static double? Ryzen(uint register); static double? Ddr5(ushort register); }
static class TemperatureFrame {
  const int Size = 112; const string SectionName = @"Global\CrgMonitorCpuTemp";
  static void Write(Span<byte> frame, Temperatures values, long tickMs);
  static Temperatures Read(ReadOnlySpan<byte> frame, long nowMs, int maxAgeMs = 5000);
}
class RamSensors(ReadRegister read) { double? Update(long nowMs); double? Read(byte address); void Reset(); IReadOnlyList<byte> Addresses; }
interface IBoardPorts { bool Lock(); void Unlock(); bool SelectSlot(int slot); bool AllowChipPorts(); byte? Read(ushort port); bool Write(ushort port, byte value); }
class BoardSensors(IBoardPorts ports) { const int Count = 11; double?[] Update(long nowMs); void Reset(); }
enum StripStyle { Line, Big, Overlay, Vertical, Columns }
enum Language { English, Slovak, Czech, Polish, Hungarian, German, Ukrainian, Spanish, French, Italian, Portuguese, Russian, Chinese, Japanese }
record MenuTexts(...) { static MenuTexts For(Language l); static string OwnName(Language l); string Name(StripStyle s); string Name(GraphStyle g); string Name(ColorTheme t); }
enum GraphStyle { AreaLine, Area, Line, Bars, Blocks }
enum ColorTheme { Aurora, Original, Neon, Sunset, Ice }
static class StripColors { static uint Accent(ColorTheme t, int index, bool light); static (int Warm, int Hot) Limits(MetricKind k); static uint Temperature((int Warm, int Hot) limits, double celsius, bool light); }
static class GraphRaster { static void Draw(GraphStyle s, History values, int width, int height, double scale, Span<byte> opacity); }
record struct TextBox(TextRole Role, int FontSize, int X, int Y, int Width, int Height, TextAlign Align, bool Vertical);
record struct GraphBox(GraphKind Kind, int X, int Y, int Width, int Height);
record StripItem(StripEntry Entry, string Label, int X, int Width, TextBox[] Texts, GraphBox? Graph);
record StripPlan(StripItem[] Items, int Width);
class StripLayout { static StripPlan Build(AppSettings s, bool ramTemperature, double scale, int height, int available, Func<string, int, int> measure); }
```

- [ ] **Step 1: Testy** s týmito tvrdeniami:
  - Nastavenia: `Parse("")` aj `Parse("\0garbage=\nrefresh=abc")` dá všetko zapnuté, `Both`, teploty áno, 1 s. `Parse(x.Serialize())` zachová každú hodnotu. `refresh=7` sa zmení na 1, povolené sú 1, 2, 5.
  - `CpuPercent`: idle 50, kernel 60, user 40 (kernel obsahuje idle) → 50 %. Nulový alebo záporný rozdiel → `null`.
  - `NodePercent(0, 5_000_000, 10_000_000)` → 50. Pokles hodnoty alebo nulový čas → `null`. Výsledok nikdy nie je nad 100.
  - `PickGpu` s primárnou 0: `[2, 5]` → 0, `[2, 50]` → 1, `[45, 50]` → 0, `[null, 30]` → 1, všetko `null` → 0.
  - `Percent(23.4)` → `23%`, `Percent(null)` → `–`, `Temperature(47.6)` → `48°`.
  - `DecodeRyzen`: teplota je `(reg >> 21) * 0.125`, mínus 49, ak je nastavený bit 19 alebo sú oba bity 16 a 17. Hodnota mimo 1 až 125 °C → `null`.
  - `ReadFrame` vráti zapísanú hodnotu, po 5001 ms `null`, pri prázdnej pamäti `null`, pri nepárnom poradovom čísle (prebiehajúci zápis) `null`.
  - `StripLayout`: v každom vzhľade, režime a mierke nič nepresahuje svoje miesto ani sa neprekrýva. RAM má teplotu, len ak sa našiel snímač. Ak sa vzhľad nezmestí, použije sa `Columns`.
- [ ] **Step 2:** `dotnet test tests/CrgMonitor.Tests` → zlyhá, typy neexistujú.
- [ ] **Step 3:** Implementovať. Rámec pamäte: `uint magic 0x54475243`, `uint seq`, `int temp×10` (`int.MinValue` = nedostupná), `int` rezerva, `long tick`.
- [ ] **Step 4:** `dotnet test tests/CrgMonitor.Tests` → všetko prejde.

### Task 2: Meranie

**Interfaces – Produces:**

```csharp
readonly record Snapshot(double? CpuLoad, double? CpuTemperature, double? GpuLoad, double? GpuTemperature, double? RamLoad, double? RamTemperature);
sealed class GpuProbe : IDisposable { void Reset(); (double? Load, double? Temp) Read(); }
sealed class Sampler : IDisposable { Sampler(Action<Snapshot> onSample); int IntervalMs { set; } void RequestReset(); }
```

- [ ] **Step 1:** Sampler beží na jednom vlákne na pozadí. Každý zdroj má vlastné ošetrenie chýb a pri chybe vráti `null`. `RequestReset` zahodí predošlé hodnoty a znova vyhľadá grafiky.
- [ ] **Step 2:** GpuProbe použije len adaptéry, ktorým sa dá prečítať názov, a primárny je ten s najväčšou vlastnou pamäťou. Adaptéry znova vyhľadá aj po chybe, najviac raz za 10 sekúnd.
- [ ] **Step 3:** Prepínač `--probe` vypíše päť meraní do konzoly. Porovnať s počítadlami Windows: CPU a GPU s odchýlkou do 5 bodov, RAM do 1 bodu.

### Task 3: Pásik

- [ ] **Step 1:** Okno `WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE`, vlastník je `Shell_TrayWnd`, pravý okraj na ľavom okraji `TrayNotifyWnd`. Poloha sa kontroluje každých 500 ms a okno sa hýbe, len ak sa zmenila.
- [ ] **Step 2:** Kreslenie cez GDI do 32-bitovej bitmapy a `UpdateLayeredWindow`. Pozadie má alfu 1, aby okno prijímalo kliknutia. Farby podľa `SystemUsesLightTheme`. Prekresľuje sa len pri novej hodnote alebo zmene.
- [ ] **Step 3:** Okno sa skryje, ak aplikácia v popredí pokrýva celý hlavný monitor a nie je to plocha.
- [ ] **Step 4:** Po správe `TaskbarCreated` alebo po zániku okna sa pásik vytvorí znova. Kým panel úloh neexistuje, skúša to každé 2 sekundy.
- [ ] **Step 5:** Overiť snímkou obrazovky: pásik je naľavo od šípky, čitateľný, nič neprekrýva.

### Task 4: Menu, nastavenia, samospustenie

- [ ] **Step 1:** Menu: CPU, GPU, RAM (každé má podmenu Zobraziť, Číslo, Graf, Číslo aj graf), Teploty, Obnovovanie (1 s, 2 s, 5 s), Spúšťať s Windows, Ukončiť.
- [ ] **Step 2:** Nastavenia v `%LOCALAPPDATA%\CrgMonitor\settings.ini`, zápis cez dočasný súbor a premenovanie. `CRG_DATA_DIR` priečinok prepíše, slúži na testovanie.
- [ ] **Step 3:** Samospustenie je hodnota `CrgMonitor` v `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`. Prvé spustenie s prepínačom `--installed` ju zapne.
- [ ] **Step 4:** Pri `WM_POWERBROADCAST` s `PBT_APMRESUMEAUTOMATIC` zavolať `RequestReset`. Overiť poslaním tejto správy a správy `TaskbarCreated` bežiacemu oknu: proces beží ďalej a hodnoty sa vrátia.
- [ ] **Step 5:** Neošetrená chyba sa zapíše do `error.log` v priečinku nastavení, najviac 64 kB.

### Task 5: Služba na teplotu CPU

- [ ] **Step 1:** Služba `CrgMonitorTemp` cez `StartServiceCtrlDispatcher`. `PawnIOLib.dll` sa načíta celou cestou z priečinka PawnIO v Program Files.
- [ ] **Step 2:** Načítať modul `AMDFamily17.bin`, zavolať `ioctl_read_smn` s adresou `0x00059800`. Čítanie chráni mutex `Global\Access_PCI`, lebo register číta aj FanControl.
- [ ] **Step 3:** Zdieľaná pamäť s právami `D:P(A;;GA;;;SY)(A;;GR;;;IU)`: systém zapisuje, prihlásený používateľ len číta.
- [ ] **Step 4:** Po chybe alebo prebudení zavrieť a znova otvoriť PawnIO, najviac raz za 5 sekúnd.
- [ ] **Step 5:** Prepínač `--once` vypíše jednu hodnotu a skončí. Spustiť ako admin, porovnať s FanControlom, odchýlka do 5 °C.

### Task 6: Inštalátor a meranie spotreby

- [x] **Step 1:** `installer/CrgMonitor.iss`: inštalácia do Program Files, vytvorenie služby s automatickým štartom a obnovou po páde, spustenie aplikácie ako pôvodný používateľ s `--installed language=<kód>`.
- [x] **Step 2:** Odinštalovanie zastaví a odstráni službu, aplikáciu, samospustenie aj súbory. PawnIO nechá.
- [ ] **Step 3:** Zmerať RAM, veľkosť a záťaž CPU oboch procesov počas 5 minút a porovnať s Global Constraints.
- [x] **Step 4:** Používateľ overí skutočnú inštaláciu (služba, admin výzva).
- [ ] **Step 5:** Používateľ overí reštart a hibernáciu.
- [ ] **Step 6:** Overiť inštaláciu PawnIO na počítači, kde nie je.
