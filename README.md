<p align="center">
  <img src="design/icon/buurmansrgb-icon-256.png" alt="Het icoon van BuurmansRgb" width="128">
</p>

<h1 align="center">BuurmansRgb</h1>

<p align="center">
  Alle RGB in je pc vanuit één rustige app: fans, strips, moederbord, RAM, videokaart,
  toetsenbord, muis en headset.
</p>

![De pagina Apparaten: alle apparaten in huis met hun kleur en een schakelaar](docs/images/lampen.png)

## Wat het doet

- **Eén plek voor alles.** BuurmansRgb stuurt je hardware via [OpenRGB](https://openrgb.org),
  dus geen aparte app per merk.
- **Licht op de achtergrond.** Een kleine engine met een tray-icoon houdt de verlichting aan
  (zo'n 0,2–0,5 % van één CPU-kern, ~25 MB geheugen). De instellingen-app open je alleen als je iets wilt veranderen.
- **Eerst het effect, dan de kleur:** kies een effecttegel en meng daaronder wat bij dat effect
  hoort. Statisch, ademen, regenboog, golf, fonkelen, komeet, scanner,
  vuur (fonkelen, komeet, scanner en vuur in je eigen kleuren, bijv. blauw vuur), een eigen
  kleurenloop, of per LED een eigen kleur. Een vaste kleur op gekozen toetsen boven het effect kan
  ook, bijv. WASD rood over de regenboog. Helderheid en snelheid werken op elk effect.
- **Eigen effecten** van stappen: elke stap een kleur of een patroon over de LED's, met hoe lang
  hij blijft staan en overloopt naar de volgende.
- **Scènes** zoals "Gamen" of "Rustig wit" (vijf staan al klaar): met één klik, uit het
  tray-menu, op vaste tijden of zolang een spel draait, of van buitenaf met een Stream Deck of
  Home Assistant. Delen met anderen kan als bestand of als korte code om te plakken.
- **Slim met je pc:** pauzeert bij vergrendelen, slaapstand, scherm uit en schermbeveiliging en
  zet de kleuren na het ontwaken terug.
- **Eén melding tegelijk:** bovenaan staat hooguit één statusregel met wat je nu moet weten (de
  verbinding weg, een pauze, het voorbeeld dat stilstaat) en de knop die het oplost; de status
  van je apparaten staat in gewone taal, met "Herstarten" als de verbinding weg is.
- **WLED erbij:** een LED-strip met WLED zoek je op Apparaten op of voeg je toe met zijn adres; hij
  volgt de kleuren over het netwerk, net als de rest. Achter je monitor neemt hij met het effect
  Scherm de kleuren aan de rand van het beeld over.
- **Werkt zonder hardware:** zonder OpenRGB staan er dertien gesimuleerde apparaten klaar om mee te
  spelen.

| Kleur | Per apparaat | Scènes | Scherm |
| --- | --- | --- | --- |
| ![Kleur: bovenaan de effecttegels, eronder de kleur mengen](docs/images/kleur.png) | ![De apparaten op Kleur als kaarten die je openklapt, het toetsenbord open met de regenboog schuin over de toetsen en de letters erop](docs/images/voorbeeld.png) | ![Scènes](docs/images/scenes.png) | ![Scherm: een WLED volgt de rand van de gekozen monitor, met de LED's getekend rond het scherm](docs/images/scherm.png) |

## Installeren

1. Download `BuurmansRgb-setup.exe` bij de
   [nieuwste release](https://github.com/FiekBuurman/BuurmansRgb/releases/latest).
2. Sluit fabrikantsoftware af (iCUE, Armoury Crate, Mystic Light, ...) en draai de setup.

De installer zet BuurmansRgb, OpenRGB (als service) en de driver PawnIO in één keer neer, met
één UAC-vraag; een losse .NET is niet nodig. Zelf bouwen kan ook, zie
[docs/installatie.md](docs/installatie.md).

## Zelf bouwen

```bash
dotnet build BuurmansRgb.slnx -warnaserror
dotnet test --solution BuurmansRgb.slnx
dotnet run --project src/BuurmansRgb.Engine
```

De engine verschijnt als tray-icoon; dubbelklik erop voor de instellingen-app. Alle tests
draaien zonder hardware. Meer in [docs/ontwikkelaars.md](docs/ontwikkelaars.md).

## Status

Taak 0 t/m 9 uit het [bouwplan](docs/bouwplan.md) zijn gebouwd, plus een reeks uitbreidingen.
Alles is getest met gesimuleerde apparaten, de installer op een echte pc, en op 24-11-2026 de
echte apparaten thuis; per apparaattype staan nog een paar criteria open (o.a. de headset).

## Meer lezen

| Document | Waarover |
| --- | --- |
| [Handleiding](docs/handleiding.md) | Begint met [Snel aan de slag](docs/handleiding.md#snel-aan-de-slag); daarna de instellingen-app, het tray-icoon, pauzeren, de instellingenbestanden en per apparaattype |
| [Installatie](docs/installatie.md) | Installeren, bijwerken en verwijderen |
| [Voor ontwikkelaars](docs/ontwikkelaars.md) | Bouwen, testen, de installer, hoe de engine werkt en metingen |
| [Bouwplan](docs/bouwplan.md) | Architectuur, taken en de stand per taak |
| [Ideeën](docs/ideas.md) | Wat er nog kan komen |
| [Ontwerp](design/DESIGN.md) | Het ontwerp "Werkplaats bij nacht" |
