# Údaje o počítači

## Prečo

Autor chce vedieť, na akých počítačoch bol CRG Monitor vyskúšaný a čo na nich funguje, aby to mohol zapísať do tabuľky v README. Program pošle kamarátovi, ten ho nainštaluje a pošle mu späť údaje o svojom počítači. Má to byť jednoduché: žiadny PowerShell, žiadne práva správcu, nič sa neodosiela samo.

Doteraz README žiadalo spustiť `CrgMonitorTemp.exe --once` v PowerShelli ako správca. To je pre bežného človeka zbytočne ťažké a výpis je technický.

## Ciele

- V menu pásika je riadok **Údaje o počítači**. Otvorí okno so správou a tlačidlami **Kopírovať** a **Zavrieť**.
- Správa obsahuje všetko, čo patrí do tabuľky v README: Windows, typ počítača, dosku, procesor, grafiku, pamäť, disky a čip na doske, pri každom teplotu alebo krátky dôvod, prečo chýba.
- Funguje bez práv správcu.
- `--once` zmizne zo služby, z README aj zo skriptov. Nahradí ho táto správa.

## Mimo rozsahu

- Žiadne odosielanie. Správa ide iba do schránky, nadpis „No telemetry“ ostáva pravdivý.
- Žiadny predvyplnený issue na GitHube.
- `--probe` v `CrgMonitor.exe` ostáva, ako je.

## Čo nesmie nastať

- V správe nikdy nie je názov počítača, meno používateľa, sériové čísla (dosky, pamätí, diskov), IP ani MAC adresa.
- Služba nezačne prijímať príkazy. Iba zverejní o kúsok viac, rovnako ako teraz, do pamäte, ktorú používatelia môžu len čítať.
- Nová aplikácia so starou službou a stará aplikácia s novou službou sa stále navzájom rozumejú. Teploty fungujú v oboch prípadoch, správa pri staršej službe iba povie, že služba stav nezverejňuje.

## Spôsoby, ktoré sme zvážili

1. **Aplikácia zistí väčšinu sama a služba zverejní stručný stav.** Vybraté. Bez práv správcu, kamarát iba klikne. Čip na doske a dôvody, prečo niečo nejde, pozná iba služba, preto ich pridá na koniec zdieľanej pamäte.
2. **Riadok v menu spustí `CrgMonitorTemp.exe --once` s výzvou na práva správcu.** Zamietnuté: výzva Windows pri každom použití a technický výpis.
3. **Iba to, čo vie aplikácia, bez zmeny služby.** Zamietnuté: chýbal by čip na doske, a práve tie README uvádza ako ešte nevyskúšané.

## Ako to bude vyzerať

```
┌ Údaje o počítači ───────────────────────────────────┐
│ CRG Monitor 1.0.0                                   │
│ Windows 11 Pro 26H2 (26300), desktop                │
│ Board: ASRock X870 Steel Legend WiFi                │
│ CPU: AMD Ryzen 7 9800X3D – 72.0 °C                  │
│ GPU: AMD Radeon RX 9070 XT – 34.0 °C                │
│ RAM: 64 GB DDR5, 2 modules – 40.8 °C                │
│ Disk: Samsung SSD 990 PRO 4TB – 40.0 °C             │
│ Sensor chip: Nuvoton NCT6686 (0xD440), 4 sensors    │
│ Service: running, PawnIO 2.0.1                      │
│                            [Kopírovať]  [Zavrieť]   │
└─────────────────────────────────────────────────────┘
```

- Riadok v menu je medzi oddeľovačom a riadkom s verziou, pri údajoch o programe.
- Názov okna, riadku v menu a tlačidiel je v jazyku programu, v 13 jazykoch. Text správy je po anglicky, aby išiel rovno do README alebo do issue. (Moje rozhodnutie.)
- Text sa dá v okne aj označiť a skopírovať myšou. **Kopírovať** ho vloží do schránky celý.
- Keď niečo chýba, riadok to povie slovami, napríklad `RAM: 32 GB DDR4, 2 modules – no temperature, the modules have no sensor` alebo `Sensor chip: none found, PawnIO is not installed`.

## Odkiaľ sa údaje vezmú

Moje rozhodnutia, staviteľ ich môže zmeniť, ak nájde lepší zdroj bez práv správcu:

- **Windows**: register `HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion` (vydanie, `DisplayVersion`, číslo zostavy). Od zostavy 22000 je to Windows 11, aj keď `ProductName` hovorí 10.
- **Typ počítača, výrobca a model, doska, pamäť**: tabuľka SMBIOS z `GetSystemFirmwareTable('RSMB')`. Typ skrinky (notebook alebo desktop), typ 1 a 2 pre výrobcu a model, typ 17 pre veľkosť a druh pamätí. Sériové čísla sa nečítajú vôbec.
- **Procesor**: názov z CPUID alebo z registra.
- **Grafika**: názvy adaptérov z `D3DKMT`, ktoré `GpuProbe` už pozná, teplota tak, ako ju ukazuje pásik.
- **Disky**: modely a teploty z `DiskProbe`.
- **Teploty**: rovnaké hodnoty, aké vidí pásik.
- **Čip na doske, problémy procesora, RAM a dosky**: zo služby, cez zdieľanú pamäť.
- **PawnIO**: verzia z jeho záznamu v zozname nainštalovaných programov.
- **Služba**: či zverejňuje, alebo či je zastavená či chýba.

## Zmena služby

Služba pridá na koniec `TemperatureFrame` čísla čipov na doske a krátky anglický text so stavom (to, čo teraz vypisuje `--once` ako problém). Nové hodnoty idú na koniec, ako už hovorí komentár rámca, takže staršia aplikácia ich ignoruje. Nová aplikácia musí vedieť prečítať aj kratší rámec staršej služby. Stav sa mení zriedka, služba ho môže zapisovať pri každom zápise, alebo iba keď sa zmení, to je na staviteľovi.

## Testy

- Zostavenie správy je čistá funkcia v `CrgMonitor.Core`, testovaná s vymyslenými údajmi: všetko funguje, nič nefunguje, starší rámec služby, notebook.
- Čítanie SMBIOS je testované na bajtoch. Test overí, že sériové čísla sa do správy nedostanú, ani keď v tabuľke sú.
- Rámec zdieľanej pamäte: zápis a čítanie stavu, starý kratší rámec, nový rámec čítaný starou dĺžkou.
- Texty v 13 jazykoch kontroluje existujúci test textov menu.
- Na GitHube test na obrazovke otvorí riadok v menu, overí, že sa okno ukáže a že **Kopírovať** vloží text do schránky.

## Čo ostáva na staviteľovi

- Presné poradie a znenie riadkov správy, pokiaľ obsahuje všetko vyššie.
- Ako presne vyzerá okno, pokiaľ je to bežné okno Windows ako okno s menom.
- Názvy čipov: vždy číslo, a meno tam, kde ho kód už pozná.
