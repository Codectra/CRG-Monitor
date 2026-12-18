# Štítky v README – návrh

Dátum: 18. 12. 2026
Stav: štýl A a návrh schválené v konverzácii.

## Zámer

README má na prvý pohľad ukázať, že projekt žije: či prechádzajú testy, koľko kódu pokrývajú, aká je najnovšia verzia, koľkokrát ju ľudia stiahli a neskôr aj koľko má hviezdičiek. Používateľovi sa páčili veľké štítky (štýl „for-the-badge“: vyššie, veľké písmená, hodnota tučne).

## Ciele

- Jeden rad veľkých štítkov: Tests, Coverage, Release, Downloads. Stars sa kreslí od začiatku, do README pribudne, až keď budú nejaké hviezdičky (rozhodne používateľ).
- Všetky štítky vyzerajú rovnako, preto kreslíme aj Tests (GitHub ten svoj ponúka len v malom štýle).
- Kliknutie: Tests a Coverage vedú na výsledky testov, Release na najnovšie vydanie, Downloads na zoznam vydaní, Stars na zoznam ľudí s hviezdičkou.

## Čo nechceme

- Žiadnu inú službu ako GitHub (shields.io a podobne), ani obrázky, ktoré by prehliadač čitateľa sťahoval z cudzieho servera. Projekt sľubuje, že nič neposiela, a používateľ nechce registrácie inde.
- Nafúknuté stiahnutia: každá nainštalovaná kópia si raz denne stiahne `update.txt`, preto sa ráta len `CrgMonitorSetup.exe`.

## Zvážené prístupy

1. **shields.io** – hotové a pekné, ale cudzia služba, súkromný repozitár nevidí a čitatelia by sťahovali obrázky z jej servera. Zamietnuté.
2. **Vlastné štítky vo vetve `badges`** – ako dnešný Coverage, len všetky. Zvolené.
3. **Štýl B (malé štítky ako dnes)** – používateľ zvolil A.

## Ako

- Skript `.github/badge.ps1` nakreslí jeden štítok ako SVG: šedý popis, farebná hodnota, výška 28 px, veľké písmená, hodnota tučne. Šírky písmen má v tabuľke, aby štítky vyzerali rovnako na Windows aj na Linuxe. Vie aj skrátiť počet (1234 → 1.2K).
- Vetva `badges` má vždy jeden commit so všetkými štítkami. Kto ju mení, prevezme z nej ostatné súbory, nahradí svoje a vetvu prepíše. Oba workflowy sú v jednej skupine súbežnosti, takže sa nepredbiehajú. Ak sa nič nezmenilo, nič sa nepushuje.
- `tests.yml`: po každom pushi do `main` nakreslí Tests (zelené PASSING alebo červené FAILING) a pri úspechu Coverage (zelená od 90 %, žltá od 75 %, inak červená).
- Nový `badges.yml`: Release, Downloads a Stars. Spustí sa pri vydaní, pri novej hviezdičke, raz denne, ručne a pri zmene samotného workflowu alebo skriptu v `main`. Bez vydania ukáže Release NONE a Downloads 0.
- Farby: Release tyrkysová značky (tmavší odtieň kvôli bielemu písmu), Downloads modrá, Stars oranžová.

## Necháva sa na staviteľa

Presné odsadenie, veľkosť písma a odtiene farieb podľa náhľadu, ktorý používateľ videl. Testy overia, že SVG je platné, text sa zmestí, čísla sa skracujú správne a že každý štítok v README nejaký workflow naozaj kreslí.

Poznámka: GitHub vypne plánované spúšťanie vo verejnom repozitári po 60 dňoch bez zmien. Downloads sa potom obnoví až pri ďalšom vydaní alebo hviezdičke.
