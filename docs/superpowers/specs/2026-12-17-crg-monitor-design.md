# CRG Monitor – návrh

Dátum: 17. 12. 2026
Stav: návrh schválený v konverzácii, aplikácia a služba sú naprogramované, služba číta teplotu CPU, snímače dosky overené na skutočnom čipe (štyri teploty, sedem vstupov skrytých), inštalátor je hotový a skutočná inštalácia na počítači s PawnIO prešla. Neoverené ostáva: inštalácia PawnIO na počítači bez neho, reštart a hibernácia

## Zámer

Malá aplikácia pre Windows 11, ktorá stále ukazuje vyťaženie CPU, GPU a RAM a teploty CPU, GPU a RAM priamo na paneli úloh, naľavo od šípky pri hodinách. Hodnoty majú byť viditeľné bez rozklikávania.

Používateľ si v menu Vzhľad vyberie jedno z piatich rozložení. Predvolené je prvé.

| Vzhľad | Rozloženie |
|---|---|
| Text nad grafom | názov, zaťaženie a teplota v jednom riadku, pod nimi graf v rovnakej šírke |
| Veľké percentá | veľké zaťaženie, vedľa neho názov a teplota, pod tým tenký prúžok zaťaženia |
| Text na grafe | graf v pozadí, text na ňom |
| Názov zvislo | otočený názov, zaťaženie nad teplotou, vedľa nich graf v rovnakej výške |
| Iba čísla | názov, zaťaženie a teplota pod sebou, bez grafu |

K tomu sa v menu nezávisle volí typ grafu a sada farieb:

- **Typ grafu:** Plocha s čiarou (predvolený), Plocha, Čiara, Stĺpce, Kocky. Neplatí pre Veľké percentá a Iba čísla.
- **Šírka:** Úzka, Normálna (predvolená), Široká. Platí pre každý vzhľad. Pri Texte nad grafom určuje šírku text, preto sa v Úzkej teplota presunie z prvého riadka vedľa grafu a pásik sa zúži asi o štvrtinu.
- **Farby:** Polárna žiara (predvolená), Pôvodné, Neón, Západ slnka, Ľad. Každá sada má odtiene pre tmavý aj svetlý panel s kontrastom aspoň 4,5.
- **Farba teploty:** plynulo prechádza z modrej cez zelenú a žltú do červenej. Nenastavuje sa, možnosť s tromi stupňami používateľ zrušil.

| | Žltá od | Červená od | Podľa čoho |
|---|---|---|---|
| CPU | 80 °C | 90 °C | bežný limit procesorov Ryzen je 95 °C, niektoré ho majú nižší |
| GPU | 70 °C | 85 °C | odhad |
| RAM | 60 °C | 70 °C | odhad, limit čipov je 85 °C, zrýchlené pamäte môžu byť nestabilné skôr |
| pridaná teplota | o 10 °C menej než červená | voliteľná, 50 až 100 °C | podľa druhu snímača: CPU 90, GPU a SSD 80, ostatné 70 °C |

**Jazyk:** predvolená je vždy angličtina bez ohľadu na jazyk Windows. V menu sa dá zvoliť aj slovenčina, čeština, poľština, maďarčina, nemčina, ukrajinčina, španielčina, francúzština, taliančina, portugalčina (Brazília), ruština, čínština (zjednodušená) a japončina. Položka s jazykmi má v každom jazyku v názve aj slovo Language, aby sa dala nájsť.

Dve veci sú dôležitejšie než čokoľvek iné:

1. **Ľahkosť.** Cieľ je spolu do 20 MB RAM a do 5 MB na disku (bez PawnIO), záťaž CPU pod 0,1 %. Programy so službou majú 3,0 MB. Odinštalátor od Inno Setup pridáva 5,2 MB, takže po inštalácii je to spolu 8,2 MB a cieľ pre disk splnený nie je.
2. **Stabilita.** Aplikácia nesmie spadnúť, ani po hibernácii.

## Čo má robiť

- Po inštalácii sa spúšťa spolu s Windows. Dá sa to vypnúť v menu.
- Pravý klik na pásik otvorí menu:
  - zapnúť alebo vypnúť CPU, GPU, RAM a teploty,
  - pridať ľubovoľnú teplotu, pomenovať ju, premenovať, odstrániť a určiť, od koľkých stupňov je červená,
  - pre každú položku zvoliť číslo, graf alebo oboje a zmeniť jej miesto potiahnutím za bodky úplne vľavo v riadku menu (kurzor je tam ruka z Windows, vlastné kurzory používateľ nechcel, inde sa ťahať nedá) alebo príkazmi doľava a doprava,
  - vybrať vzhľad, typ grafu a farby,
  - vybrať jazyk menu,
  - rýchlosť obnovovania,
  - spúšťanie s Windows,
  - podporu projektu: riadok s logom Codectra hneď nad ukončením otvorí stránku na Ko-fi v prehliadači, aplikácia sama nič neposiela,
  - ukončenie.
- Pásik je na hlavnom monitore, prispôsobí sa svetlej aj tmavej téme a pri aplikácii na celú obrazovku sa skryje. Keď sa potom Windows vráti panel úloh navrch, aj cez pásik, pásik sa do pol sekundy postaví znova tesne pred neho.
- Nastavenia sa pamätajú pre každého používateľa Windows.

## Čo robiť nebude

- Ovládanie ventilátorov ani pretaktovanie.
- Históriu a logovanie hodnôt.
- Pásik na viacerých monitoroch naraz.

## Zvážené prístupy

| Prístup | Výhoda | Nevýhoda |
|---|---|---|
| Ikonky v tray | oficiálne podporované | vo Windows 11 predvolene skryté pod šípkou, asi 16×16 px |
| **Pásik na paneli úloh (vybraný)** | stále viditeľný, čitateľný, zmestia sa grafy aj teploty | Windows 11 ho oficiálne nepodporuje, aktualizácia ho môže rozbiť |

Používateľ vybral pásik, lebo ikonky pod šípkou nevidno bez rozkliknutia.

## Ako to bude postavené

Rozhodnutia používateľa: .NET 11, teplota CPU vrátane inštalátora, ktorý si raz vypýta admin práva.

Tri časti:

1. **Aplikácia s pásikom** – C#, .NET 11 skompilovaný do natívneho `.exe` (Native AOT), čisté Win32 bez WinForms. Nepotrebuje nainštalovaný .NET. Beží bez admin práv.
2. **Služba na teploty** – tiež natívny `.exe`. Číta iba teploty CPU, RAM a snímačov pripojených na dosku priamo cez PawnIO a zapisuje ich do zdieľanej pamäte, ktorú môže aplikácia len čítať. Neprijíma žiadne príkazy.
3. **Inštalátor** – Inno Setup. Nainštaluje aplikáciu a službu a zapne samospustenie. Predvolená je angličtina, vybrať sa dá 13 jazykov (ako v menu, len bez čínštiny, ktorú Inno Setup oficiálne nemá) a aplikácia zvolený jazyk pri prvom spustení prevezme. Pred kopírovaním zavrie bežiaci pásik aj z iného priečinka a zastaví službu. Pri inštalácii cez staršiu verziu ostanú nastavenia. Ak chýba PawnIO, ponúkne zaškrtnuté políčko, stiahne oficiálnu verziu 2.2.0 z GitHubu autora, overí kontrolný súčet a nainštaluje ju potichu. Pri chybe alebo bez internetu sa zvyšok nainštaluje aj tak a inštalátor odkáže na pawnio.eu. Existujúci PawnIO nechá tak. Novšia verzia PawnIO znamená zmeniť v `CrgMonitor.iss` verziu, adresu aj súčet.

Zmena oproti prvej verzii návrhu (17. 12. 2026, kvôli ľahkosti): WinForms nahradilo čisté Win32, LibreHardwareMonitorLib nahradil priamy prístup cez PawnIO a named pipe nahradila zdieľaná pamäť. Teplota CPU preto v prvej verzii fungovala len na procesoroch AMD Ryzen.

Doplnené neskôr toho istého dňa, podľa dokumentácie a bez vyskúšania na skutočnom počítači:

- Procesory Intel od 2. generácie Core: modul `IntelMSR`, registre `0x1B1` (koľko stupňov chýba do limitu) a `0x1A2` (limit).
- Procesory AMD pred Ryzenom (rodiny 15h a 16h): modul `AMDFamily10`, register `0xA4`, pri posledných APU rodiny 15h `0xD8200CA4`.
- Pamäte na doskách Intel: modul `SmbusI801`. Pamäte DDR4 a DDR3, ak o sebe hovoria, že majú snímač: ten je na adrese `0x18` až `0x1F` (norma JEDEC JC-42.4).
- Čipy dosiek Nuvoton NCT6775 až NCT6799 a ITE IT86xx a IT87xx. Ak má doska dva čipy ITE, čítajú sa oba.
- Službe ostáva zákaz zapisovať hodnoty. Zapisuje len to, čo vyberá, čo sa má čítať, a pri čipoch od NCT6791 ešte vypne nastavenie, ktorým čip svoje snímače skrýva. To isté robí Linux aj LibreHardwareMonitor.

Doplnené na žiadosť používateľa (17. 12. 2026): teplota RAM.

- Číta sa zo snímačov v moduloch DDR5 cez zbernicu SMBus na doskách AMD. Ukazuje sa najteplejší modul.
- Kde sa snímač nenájde, RAM je bez teploty a nič sa namiesto nej nezobrazuje.

Doplnené na žiadosť používateľa (17. 12. 2026): vlastné teploty. Pôvodne išlo len o teplotu vody, projekt sa však má zdieľať na GitHube, preto si každý vyberie a pomenuje, čo chce.

- V menu **Pridať teplotu** sú všetky snímače, ktoré sa práve dajú prečítať, s aktuálnou hodnotou: CPU, GPU, RAM (najteplejší modul aj jednotlivé moduly), 11 snímačov dosky a disky NVMe.
- Pri prvom meraní sa na pásik sám pridá disk NVMe s Windows ako SSD. Keď ho používateľ odstráni, už sa nevráti.
- Po výbere sa okienko spýta na názov, najviac 12 znakov. Teplota sa hneď ukáže na pásiku s číslom a grafom. Každý snímač tam môže byť raz, pridaných teplôt môže byť najviac 8.
- Pridaná teplota nemá vyťaženie, hlavným číslom je teplota. Graf ide od 20 °C po hranicu červenej. Farbu dostane zo sady farieb tak, aby sa čo najmenej opakovala.
- Snímače dosky sa čítajú z čipu Nuvoton NCT6683, NCT6686 alebo NCT6687 cez modul PawnIO `LpcIO`, raz za 2 sekundy, pod zámkom, ktorý používa aj FanControl. Čip povie len to, ako je snímač pripojený (napríklad Thermistor 16 alebo CPU (AMD TSI)), nie čo meria, preto si ho používateľ pomenuje sám. Vstupy, ktoré čip neoznačí ako teplotu, sa neponúkajú, môže v nich byť napätie. Ak čip neoznačí nič, ponúkne sa všetkých 11.
- Ten istý čip riadi ventilátory a pumpu. Služba preto zapisuje len do portov, ktorými sa vyberá, čo sa má čítať. Port, ktorým sa menia hodnoty, nikdy nepoužije, stráži to test.
- Disky číta aplikácia bez admin práv raz za 10 sekúnd. Iné disky než NVMe vynecháva, aby nezobúdzala uspaté pevné disky.
- Zatiaľ nepodporované: vodníky, ktoré posielajú teplotu cez USB, a dosky s iným čipom.
- Nastavenia majú jeden riadok `item=` na položku v poradí, v akom sú na pásiku.

Doplnené na žiadosť používateľa (17. 12. 2026): aktualizácie na jeden klik.

- **Čo používateľ uvidí:** keď vyjde nová verzia, na pásiku vpravo hore svieti malý bod a v menu je hrubým písmom **Aktualizovať na 1.1.0**. Po kliknutí sa nová verzia stiahne, Windows si vypýta práva správcu a pásik sa po inštalácii sám vráti. Nič nevyskakuje. Menu vždy ukazuje aj verziu, ktorá práve beží.
- **Vypínač:** voľba **Kontrolovať aktualizácie** v menu, predvolene zapnutá. Vypnutá znamená, že sa aplikácia na internet vôbec nepripojí.
- **Kedy sa kontroluje:** minútu po spustení a potom raz za 24 hodín, po neúspechu znova o hodinu. GitHubu sa nič o počítači neposiela.
- **Samostatný proces:** sieť nepoužíva pásik, ale ten istý program spustený s `--find-update` alebo `--update`, ktorý sa po práci skončí. Pásik preto nezaberie viac pamäte a chyba siete ho nezhodí. Výsledok je v súbore `update.txt` v priečinku s nastaveniami.
- **Podpis:** ku každému vydaniu patrí okrem inštalátora aj súbor `update.txt` s číslom verzie, súčtom SHA-256 inštalátora a podpisom ECDSA P-256. Verejný kľúč je v programe, súkromný má len autor na svojom počítači, chránený heslom. Ukradnutý účet na GitHube preto nestačí na podvrhnutie aktualizácie. Bez súkromného kľúča sa ďalšia aktualizácia vydať nedá, treba ho zálohovať.
- **Staršia verzia sa nikdy neponúkne.** Adresu inštalátora si program zloží z čísla verzie, zo súboru ju nečíta.
- **Inštalácia:** ten istý inštalátor, vidno z neho len ukazovateľ priebehu a chyby. Nastavenia, jazyk aj samospustenie ostanú. Ovládač PawnIO sa pri aktualizácii nikdy nedoinštaluje. Ak sa inštalácia zruší alebo zlyhá, znova sa spustí predchádzajúca verzia.
- **Čas v spánku sa počíta.** `Environment.TickCount64` ho v .NET 11 vynecháva, preto sa pri aktualizáciách používa `GetTickCount64` z Windows.

Zvážené prístupy: potichu cez službu (služba má najvyššie práva a na internet sa nepripája, tak to má ostať) a `winget upgrade` (nie je to automatické). Používateľ vybral jeden klik.

### Zdroje hodnôt

| Hodnota | Zdroj | Admin práva |
|---|---|---|
| CPU % | `GetSystemTimes` | nie |
| RAM % | `GlobalMemoryStatusEx` | nie |
| GPU % | `D3DKMTQueryStatistics`, najvyťaženejší uzol grafiky | nie |
| GPU °C | `D3DKMTQueryAdapterInfo`, údaje o výkone adaptéra | nie |
| CPU °C | PawnIO, modul AMDFamily17, register SMN `0x00059800` | áno, preto služba |
| snímače dosky | PawnIO, modul LpcIO, registre `0x100` až `0x115` čipu NCT668x, druh vstupu `0x1A0` až `0x1AA` | áno, preto služba |
| disky NVMe | `IOCTL_STORAGE_QUERY_PROPERTY`, teplota zariadenia | nie |

## Overené na skutočnom počítači (17. 12. 2026)

Jeden stolový počítač s procesorom AMD Ryzen, grafikou Radeon, pamäťami DDR5 a doskou s čipom NCT6686.

- Teplota grafiky sa dá prečítať bez admin práv.
- PawnIO 2.2.0 bez admin práv odmietne prístup (chyba 5), preto je potrebná služba.
- Aplikácia má 6,6 MB a služba 8,4 MB súkromnej pamäte, spolu zaťažia procesor na menej než 0,1 %.

## Rozhodnutia, ktoré som urobil sám

- Predvolene je zapnuté všetko, obnovovanie raz za sekundu, na výber 1, 2 a 5 sekúnd.
- Zobrazuje sa grafika s najväčšou vlastnou pamäťou. Na inú sa prepne, len ak je vyťažená aspoň o 10 percentuálnych bodov viac, aby hodnoty v pokoji nepreskakovali medzi grafikami.
- Ak teplota nie je dostupná, zobrazí sa `–`. Nikdy sa neukáže stará alebo vymyslená hodnota.
- Ak používateľ vypne všetko, ostane malý bod, cez ktorý sa dá otvoriť menu.
- Ak by pásik zabral viac ako 40 % panela, najprv sa sám zúži a až potom sa použije najužší vzhľad, Iba čísla.
- Po reštarte Prieskumníka sa pásik sám vráti.
- Po spánku a hibernácii sa zdroje hodnôt otvoria nanovo. Chyba jedného snímača nesmie zhodiť pásik.
- Ak služba na teploty spadne, Windows ju znova spustí a pásik medzitým beží ďalej.
- Odinštalovanie odstráni aplikáciu, službu aj samospustenie. PawnIO môžu používať aj iné programy, napríklad FanControl. Preto sa odinštalátor pýta na jeho odstránenie len vtedy, keď ho nainštaloval CRG Monitor (pamätá si to v `HKLM\Software\Codectra\CRG Monitor`), a predvolená odpoveď je Nie. Tak to chcel používateľ. Tiché odinštalovanie, napríklad cez winget, sa nepýta a PawnIO nechá. S `/REMOVEPAWNIO` ho odstráni bez otázky.
- WinRing0 sa nepoužije.

## Riziká

- **Pásik:** väčšia aktualizácia Windows môže zmeniť panel úloh. Kód pásika preto bude oddelený od merania.
- **PawnIO:** niektoré anti-cheaty ho môžu blokovať (hlásené pri FACEIT). Aplikácia musí fungovať aj bez neho, len bez teplôt CPU, RAM a snímačov dosky.
- **Podpis:** inštalátor nie je digitálne podpísaný, takže SmartScreen môže pred spustením varovať.
- **Licencie:** vlastný kód je pod MIT. Moduly PawnIO sú pod LGPL-2.1-or-later, text licencie je v `third_party/pawnio` a inštalátor ho kopíruje k programu. Inštalátor PawnIO nemá uvedenú licenciu, ktorá by dovoľovala pribalenie, preto sa len sťahuje od autora.

## Kedy je hotovo

- Po inštalácii a reštarte sa pásik sám objaví vedľa šípky.
- Hodnoty zodpovedajú Správcovi úloh a teplota CPU zodpovedá FanControlu, s malou odchýlkou danou časom merania.
- Každá voľba v menu funguje a prežije reštart.
- Pásik funguje aj po opakovanom uspaní a hibernácii.
- Po odinštalovaní neostane služba, samospustenie ani súbory aplikácie.
