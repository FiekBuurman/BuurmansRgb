# BuurmansRgb – Bouwplan voor RGB-aansturing in C#

## Naam en concept

De app heet **BuurmansRgb**: een lichtgewicht Windows-app in C# die alle RGB in je pc vanuit één plek aanstuurt. Een knipoog naar de klussende buurmannen, want ook hier geldt: eerst simpel, dan stukje bij beetje uitbreiden.

BuurmansRgb draait als klein achtergrondproces met een tray-icoon. De instellingen-UI open je alleen als je iets wilt wijzigen; sluit je hem, dan verdwijnt hij volledig uit het geheugen.

## Stand

Taak 0 t/m 9 zijn gebouwd en in `main` gemerged, en daarna een reeks uitbreidingen en refactors
(zie "Uitbreidingen na taak 9" onderaan, tot en met #173). Taak 3 is op 24-11-2026 thuis met
echte apparaten getest en gehaald. Wat nog open staat, zijn de criteria van taak 5 t/m 8 die
niet voor elk type en elk apparaat helemaal gehaald zijn (zie daar). Die test de gebruiker zelf;
de stappen staan in `ontwikkelaars.md` onder "Zelf testen op echte hardware". De installer
(taak 9) is getest op de eigen pc van de gebruiker.

Van het plan "WLED en schermsync" is deel 1 (de WLED-koppeling) gebouwd op de branch
`wled-koppeling` en getest met de nep-WLED; de test met de echte WLED's en de handtest helderheid
staan nog open. Van deel 2 (de meting) is het proefprogramma klaar; de meting op de pc met de twee
monitoren doet de gebruiker nog. Deel 3 (het effect Scherm) is gebouwd op de branch `schermsync`
en getest op de ontwikkel-pc met twee nep-WLED's; de test met de echte WLED's staat nog open. Deel
4 (de indeling in de app) is gebouwd op de branch `schermsync-indeling` en deel 5 (WLED's zoeken) op
`wled-zoeken`, allebei getest zonder echte WLED's; de handtest daarvan staat nog open.

## Uitgangspunten en eisen

De kern is: hardware aansturen via OpenRGB, zelf alleen de engine, effecten en UI bouwen. Zo hoef je niet per merk een protocol te reverse-engineeren en draait BuurmansRgb zonder adminrechten.

| Eis | Uitwerking |
| --- | --- |
| Simpel starten | Eerst een gesimuleerd apparaat, daarna echte hardware via OpenRGB |
| Per onderdeel uitbreiden | Elk apparaattype (moederbord, GPU, fans, toetsenbord, muis, headset) is een eigen fase |
| Kleur en helderheid | Per apparaat, per zone en globaal instelbaar |
| Per LED een kleur | Effecten krijgen een lijst LED's en vullen die in een loop, bijvoorbeeld een regenboog over index |
| Licht op de achtergrond | Engine zonder UI-framework; UI is een apart proces dat stopt bij sluiten |
| Inspiratie | OpenRGB voor de device-laag, SignalRGB voor effecten en de LED-preview |

## Architectuur

BuurmansRgb bestaat uit twee processen: een kleine engine die altijd draait en de hardware aanstuurt, en een UI die je alleen opent om iets te wijzigen.

```text
┌───────────────────────────────┐
│  BuurmansRgb.UI (WPF)         │  start op verzoek, stopt bij sluiten
└───────────────┬───────────────┘
                │ named pipe · StreamJsonRpc
┌───────────────▼─────────────────────────────────────────────────────┐
│  BuurmansRgb.Engine · draait altijd, zonder UI-framework            │
│  ┌────────────┐ ┌────────────┐ ┌──────────────────┐ ┌─────────────┐ │
│  │ Tray-icoon │ │ IPC-server │ │ Render-loop      │ │ Instellingen│ │
│  │ openen,    │ │ named pipe │ │ effecten per LED │ │ JSON in     │ │
│  │ pauze,stop │ │            │ │ alleen bij anim. │ │ %AppData%   │ │
│  └────────────┘ └────────────┘ └────────┬─────────┘ └─────────────┘ │
│                         ┌───────────────┴──────────────┐            │
│  ┌──────────────────────▼──────┐  ┌────────────────────▼──────────┐ │
│  │ Providers.Simulated         │  │ Providers.OpenRgb             │ │
│  │ nep-apparaten (dev/test)    │  │ via NuGet OpenRGB.NET         │ │
│  └─────────────────────────────┘  └────────────────┬──────────────┘ │
└────────────────────────────────────────────────────┼────────────────┘
                                                     │ TCP 127.0.0.1:6742
                                   ┌─────────────────▼──────────────┐
                                   │ OpenRGB SDK-server             │
                                   │ eenmalig met adminrechten      │
                                   └─────────────────┬──────────────┘
                                                     │ USB, HID, SMBus
   moederbord · RAM · GPU · fans · strips · toetsenbord · muis · headset
```

De engine kent hardware alleen via `IDeviceProvider`, dus een nieuwe bron (bijvoorbeeld later een eigen HID-driver) is een extra provider zonder wijzigingen elders. Helderheid past de engine toe ná het effect, door elke kleur te schalen; zo werkt de helderheidsschuif op elk effect.

Naast wat in de tekening staat, heeft de engine inmiddels ook: scènes (`Profiles`: opslaan in
`profiles.json`, aanzetten op tijd of bij een programma), automatisch pauzeren bij vergrendelen,
slaapstand, scherm uit en schermbeveiliging en herstellen na het ontwaken (`Power`), sneltoetsen
voor alles aan en uit (`Hotkeys`), `settings.json` live oppikken (`SettingsFileWatcher`), het
bewaren en terugzetten van zonelengtes (`ZoneLengthKeeper`) en het wisselen tussen gesimuleerde
en echte apparaten (`SimulatedDevicesSwitch`). Ook bewaart hij de eigen kleuren onder
Kleuren voor de instellingen-app (`CustomColorList`), die zelf niets bewaart, en de eigen
effecten van stappen in `effects.json` (`CustomEffectLibrary`). Verder herstart hij zichzelf en
de services OpenRGB en PawnIO (`Restart`), deelt hij scènes en eigen effecten als bestand of code
(`Sharing`), meldt hij andere RGB-software (`OtherRgbSoftwareList`), bewaart en zet hij de
instellingen terug als zip (`SettingsTransfer`) en voert hij opdrachten van een tweede start uit,
zoals `--scene` (`EngineCommand`, via `CommandMailbox` in `Platform`).

Kern-interfaces in `Core`. Zo zijn ze nu; taak 0 begon met een kleinere versie (`RgbZone` met
alleen `Resizable`, minder apparaattypes):

```csharp
public readonly record struct RgbColor(byte R, byte G, byte B);

public enum DeviceType
{
    Motherboard, Ram, Gpu, Fan, LedStrip, Case, Keyboard, Mouse, Headset, Other,
    Mousemat, HeadsetStand, Speaker, Gamepad, Microphone, Keypad,
}

// Resizable als MinLedCount < MaxLedCount; Matrix en LedNames komen van OpenRGB,
// Id (los van de naam) hebben alleen de gesimuleerde zones.
public sealed record RgbZone(string Name, int LedCount, int MinLedCount, int MaxLedCount);

// Met daarnaast Source (OpenRGB of gesimuleerd), Location en HasDirectMode.
public sealed record RgbDevice(string Id, string Name, DeviceType Type,
    IReadOnlyList<RgbZone> Zones, int LedCount);

public interface IDeviceProvider
{
    string Name { get; }
    Task<IReadOnlyList<RgbDevice>> DiscoverAsync(CancellationToken ct);
    void SetLeds(string deviceId, ReadOnlySpan<RgbColor> colors);
}

public interface IEffect
{
    bool IsAnimated { get; }
    void Render(Span<RgbColor> leds, TimeSpan time);
}
```

Een provider kan meer: `IDynamicDeviceProvider` (meldt een nieuwe apparatenlijst),
`IResizableDeviceProvider` (zonelengte instellen), `IRestorableDeviceProvider` (apparaten
opnieuw klaarzetten na slaapstand), `IRescannableDeviceProvider` (opnieuw zoeken, Verversen) en
`IServerStatusSource` (de OpenRGB-status). Een effect dat een richting kan hebben, is een
`IDirectedEffect`.

De loop per LED ziet er zo uit, hier als regenboog die over de strip schuift:

```csharp
public sealed class RainbowEffect : IEffect
{
    public const double RoundsPerSecond = 0.2;

    public bool IsAnimated => true;

    public void Render(Span<RgbColor> leds, TimeSpan time)
    {
        var shift = time.TotalSeconds * RoundsPerSecond;
        for (var i = 0; i < leds.Length; i++)
        {
            leds[i] = RgbColor.FromHsv(i / (double)leds.Length + shift, 1.0, 1.0);
        }
    }
}
```

## Tech stack en projectstructuur

Gebruik .NET 10 (de huidige LTS-versie) met WPF voor de UI en een UI-loos engine-proces. Controleer bij de start of er inmiddels een nieuwere LTS is.

| Onderdeel | Keuze | Waarom |
| --- | --- | --- |
| Runtime | .NET 10, `net10.0-windows` | LTS, snel, goede tooling |
| UI | WPF + CommunityToolkit.Mvvm | Volwassen, simpel MVVM, kleurenkiezers beschikbaar |
| Tray-icoon (engine) | WinForms `NotifyIcon` | Klein, geen WPF nodig in de engine |
| Hardware | OpenRGB SDK-server + NuGet `OpenRGB.NET` | Ondersteunt honderden apparaten via één TCP-protocol (poort 6742) |
| UI ↔ engine | Named pipe + StreamJsonRpc | Lokaal, snel, geen netwerkpoort open |
| Opslag | JSON in `%AppData%\BuurmansRgb\` | Leesbaar, makkelijk te debuggen |
| Logging | `Trace` naar een bestand (`FileLog`) in `%AppData%\BuurmansRgb\logs` | Geen extra pakketten of geheugen in de engine; elke bestaande `Trace`-melding komt erin |
| Tests | xUnit v3 op Microsoft.Testing.Platform | Effecten en mapping testen zonder hardware |
| Installer | Inno Setup 7.1 | Eén setup met OpenRGB en PawnIO, zie `docs/openrgb-meeleveren.md` |

Solution-indeling:

```text
BuurmansRgb.slnx
├─ src/
│  ├─ BuurmansRgb.Core                // modellen, interfaces, kleur-wiskunde
│  ├─ BuurmansRgb.Effects             // Static, Breathing, Rainbow, Wave, ColorLoop, Twinkle, Comet, Scanner, Fire, PerLed, ScreenSync, Step
│  ├─ BuurmansRgb.Contracts           // IPC-interface, DTO's en de pipe- en RPC-opzet
│  ├─ BuurmansRgb.Platform            // wat engine en app als Windows-proces delen: één instantie, opdrachten van een tweede start, log, datamap
│  ├─ BuurmansRgb.Screen              // wat engine en opnameproces delen: monitoren herkennen, de berichten, het jobobject
│  ├─ BuurmansRgb.Capture             // eigen proces met de schermopname, start alleen zolang Scherm aan staat
│  ├─ BuurmansRgb.Providers.Simulated // nep-apparaten voor ontwikkeling
│  ├─ BuurmansRgb.Providers.OpenRgb   // koppeling met OpenRGB SDK-server
│  ├─ BuurmansRgb.Providers.Wled      // koppeling met WLED's over het netwerk
│  ├─ BuurmansRgb.Engine              // tray, render-loop, IPC-server, opslag, scènes, pauze
│  └─ BuurmansRgb.UI                  // WPF, start op verzoek, stopt bij sluiten
├─ tests/
│  ├─ BuurmansRgb.<project>.Tests     // een testproject per project hierboven; Screen.Tests test ook Capture
│  ├─ BuurmansRgb.Providers.OpenRgb.Testing // nep-OpenRGB-server, zonder eigen tests
│  ├─ BuurmansRgb.Providers.Wled.Testing // nep-WLED, zonder eigen tests
│  ├─ BuurmansRgb.Contracts.Testing // nep-engine (FakeEngineApi), zonder eigen tests
│  └─ Shared                          // helpers die elk testproject meebouwt
├─ installer/                         // build.ps1, BuurmansRgb.iss, Sandbox-test
└─ design/                            // ontwerppakket van de instellingen-app
```

## Prestatiebudget voor achtergrondgebruik

Doel: met gesloten UI en een statische kleur gebruikt de engine vrijwel 0% CPU, omdat er dan niets te verversen valt. Onderstaande waarden zijn streefwaarden; meet ze in elke fase met Taakbeheer of `dotnet-counters`.

| Situatie | CPU | Geheugen (working set) |
| --- | --- | --- |
| Engine, statische kleur, UI dicht | ~0% (geen timer actief) | < 50 MB |
| Engine, statische kleur met WLED's, UI dicht | < 0,2% van één kern (keepalive elke seconde, een vraag per WLED elke 2 min) | < 50 MB |
| Engine, animatie op 30 fps, UI dicht | < 1% | < 60 MB |
| Engine met het effect Scherm, UI dicht | geen eigen eis (gemeten: 0,6–1,0% van één kern op 30 fps) | < 60 MB |
| Opnameproces, twee monitoren op 30 fps | < 3% van één kern | < 80 MB |
| UI open met live preview | geen harde eis | < 150 MB |

Gemeten (Release, gesimuleerde apparaten, zonder OpenRGB; de details staan in `ontwikkelaars.md`
onder "Metingen"): statisch ~0,07 % van één kern en ~21–24 MB working set, regenboog op 30 fps
~0,35 % van één kern en ~22–27 MB, de instellingen-app (Release, venster zichtbaar, regenboog)
166–191 MB, dus boven het budget (zie `docs/ideas.md`). Sinds de app zonder tiered compilation
draait (#100) is dat 8–17 MB minder: over Extern bureaublad, waar WPF zonder videokaart tekent,
122–133 MB tegen 130–149 MB; met de videokaart is het niet opnieuw gemeten. Dat kost
~0,4–1,1 procentpunt van één kern meer CPU, waarvoor de app geen harde eis heeft.

Maatregelen die dit mogelijk maken:

- **Render-loop alleen bij animatie.** Een statisch effect wordt één keer verstuurd; daarna stopt de `PeriodicTimer`.
- **Geen allocaties in de loop.** LED-buffers worden hergebruikt (`Span<RgbColor>`, vooraf gealloceerde arrays).
- **Alleen wijzigingen versturen.** Vergelijk met het vorige frame en stuur per apparaat alleen als er iets veranderde.
- **Instelbare framerate.** Standaard 30 fps, maximaal 60; animaties zijn tijdgebaseerd, niet frame-gebaseerd.
- **Lichte GC-instellingen in de engine:** `ServerGarbageCollection=false`, `ConcurrentGarbageCollection=false`, `InvariantGlobalization=true`.
- **Pauzeren bij vergrendelen of slaapstand** via `SystemEvents.SessionSwitch` en `PowerModeChanged`, en bij scherm uit (`GUID_SESSION_DISPLAY_STATUS`, het scherm van de eigen sessie) of schermbeveiliging (een `.scr` vooraan, bevestigd met `SPI_GETSCREENSAVERRUNNING`); na hervatten alles opnieuw toepassen, want veel apparaten resetten na slaap.
- **UI is een apart proces.** Sluiten = proces stopt = geheugen vrij.

## Fasering

Bouw in tien fasen; na fase 3 heb je al een werkende app met één echte kleur op echte hardware. Elke fase eindigt met iets dat je kunt starten en zien.

0. **Fundament.** Solution, `Core`-modellen, gesimuleerd apparaat, eerste tests.
1. **Engine + tray.** Achtergrondproces met tray-menu (UI openen, effecten pauzeren, afsluiten), opslag in JSON, optioneel autostart.
2. **UI + IPC.** WPF-venster met apparatenlijst, kleurkiezer, helderheidsschuif en een LED-preview; praat via de named pipe met de engine.
3. **OpenRGB-koppeling.** Verbinden met de SDK-server, apparaten ophalen, kleuren versturen, automatisch opnieuw verbinden.
4. **Effect-engine.** Static, Breathing, Rainbow, Wave en een per-LED-editor (de "loop" over LED's).
5. **Moederbord en RAM.** Eerste echte apparaattype; zones en headers tonen.
6. **GPU.** Apparaattype GPU, zelfde flow.
7. **Fans, case-LED en ARGB-strips.** Zones instelbaar in lengte (aantal LED's per strip), ventilatoren per ring.
8. **Toetsenbord, muis en headset.** Toetsenbord met matrixweergave per toets, muis met zones, headset waar OpenRGB het ondersteunt.
9. **Installer.** Eén setup die BuurmansRgb, OpenRGB als service en PawnIO neerzet.

Na fase 9 als losse uitbreidingen; wat er al is, staat in "Uitbreidingen na taak 9" onderaan
(o.a. profielen, die in de app scènes heten). Nog open zijn onder meer alle apparaten synchroon
laten lopen, kleur en helderheid per zone (de eis hierboven; nu per apparaat en globaal, per zone
alleen via Per LED) en eigen HID-providers voor apparaten die OpenRGB niet kent; zie
`docs/ideas.md`.

## Agent-taken

Geef agents één taak tegelijk, in volgorde. Een taak is pas klaar als alle acceptatiecriteria kloppen. Kant-en-klare prompts staan in `docs/prompts.md`.

### Taak 0 – Fundament

**Opdracht:** Maak de solution volgens de projectstructuur. Implementeer in `Core` de modellen `RgbColor`, `RgbDevice`, `RgbZone`, `DeviceType` en de interfaces `IDeviceProvider` en `IEffect` uit de architectuur. Bouw `Providers.Simulated` met drie nep-apparaten: een strip van 30 LED's, een fan van 12 LED's en een toetsenbord van 104 LED's.

**Acceptatie:**

- [x] `dotnet build` en `dotnet test` slagen zonder waarschuwingen
- [x] Tests voor `RgbColor`: helderheid schalen, HSV naar RGB, interpolatie
- [x] De gesimuleerde provider levert de drie apparaten met juiste LED-aantallen

### Taak 1 – Engine en tray

**Opdracht:** Bouw `BuurmansRgb.Engine` als WinExe zonder venster, met een `NotifyIcon` en menu: "Instellingen openen", "Effecten pauzeren", "Afsluiten". Laad en bewaar instellingen in `%AppData%\BuurmansRgb\settings.json`. Voeg een optie toe voor autostart via `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`. Sta slechts één instantie toe (named mutex).

**Acceptatie:**

- [x] Engine start, toont tray-icoon, past een opgeslagen statische kleur toe op de gesimuleerde apparaten
- [x] Met statische kleur: geen actieve timers, ~0% CPU en < 50 MB in Taakbeheer
- [x] Tweede start opent geen tweede engine maar vraagt de bestaande om de UI te openen

### Taak 2 – UI en IPC

**Opdracht:** Definieer in `Contracts` de interface `IEngineApi` (apparaten opvragen, kleur/helderheid zetten, effect kiezen, frames voor preview ontvangen). Host die in de engine via StreamJsonRpc op named pipe `BuurmansRgb.Engine`. Bouw de WPF-UI met MVVM: apparatenlijst links, rechts een kleurkiezer, helderheidsschuif (0–100%) en een preview die elke LED als bolletje tekent. De tray start de UI-exe; de UI stopt volledig bij sluiten.

**Acceptatie:**

- [x] Kleur wijzigen in de UI is binnen 100 ms zichtbaar in de preview
- [x] UI sluiten laat de engine draaien; het UI-proces staat niet meer in Taakbeheer
- [x] UI geeft een nette melding als de engine niet draait

Later veranderd: de pipe heet `BuurmansRgb.Engine.<sessie-id>`, zodat elke ingelogde gebruiker
zijn eigen engine heeft, en sinds het nieuwe ontwerp (#26) heeft de UI geen apparatenlijst
links meer maar de pagina's Apparaten (eerst Lampen), Kleur, Scènes en Instellingen (zie `handleiding.md`; de lege
pagina Buren van het ontwerp is er later weer uit gehaald).

### Taak 3 – OpenRGB-koppeling

**Opdracht:** Bouw `Providers.OpenRgb` met NuGet `OpenRGB.NET`. Verbind met `127.0.0.1:6742`, vertaal OpenRGB-apparaten, zones en LED's naar de `Core`-modellen en stuur kleuren met de update-LED-aanroepen. Zet bij verbinden elk apparaat in de modus "Direct" of "Custom". Probeer bij verlies elke 5 seconden opnieuw te verbinden.

**Acceptatie:**

- [x] Met OpenRGB-server actief verschijnen echte apparaten in de UI; met "Gesimuleerd: Altijd" naast de gesimuleerde (standaard, "Automatisch", verdwijnen de gesimuleerde zodra er echte zijn) (thuistest 24-11-2026, 1.5.90: moederbord, G502, G213 en G733; Altijd, Nooit en Automatisch gezien)
- [x] Statische kleur komt aan op minstens één echt apparaat (thuistest: moederbord met koeler, fans en strip, G213, G502 en G733)
- [x] OpenRGB stoppen en weer starten: BuurmansRgb herstelt zonder herstart (thuistest: service gestopt en na 10 s gestart, zelfde engine, alle apparaten terug met hun eigen kleur)
- [x] Gesimuleerde apparaten zijn uit te zetten in de instellingen (in de instellingen-app bij Instellingen: "Gesimuleerde apparaten tonen" op "Automatisch", "Altijd" of "Nooit", zonder herstart en bewaard als `simulatedDevices` in `settings.json`; "Automatisch" is de standaard en verbergt ze zodra OpenRGB echte apparaten levert)

Stand taak 3: gebouwd en getest met nepdata en een kleine SDK-server, en op 24-11-2026 thuis met
OpenRGB 1.1.0 en echte apparaten getest door de gebruiker (zie "Zelf testen op echte hardware" in
`ontwikkelaars.md` en `hardware.md`).

### Taak 4 – Effect-engine

**Opdracht:** Implementeer in `Effects`: `StaticEffect`, `BreathingEffect`, `RainbowEffect` (kleur per LED-index), `WaveEffect` en `PerLedEffect` (een opgeslagen kleur per LED). Effecten zijn tijdgebaseerd en schrijven in een aangeleverde buffer. De engine draait een `PeriodicTimer` op de ingestelde fps, alleen als minstens één actief effect animeert. Voeg in de UI een per-LED-editor toe: klik een LED in de preview en geef hem een kleur, of selecteer een reeks en vul die met een verloop.

**Acceptatie:**

- [x] Unit-tests per effect op vaste tijdstippen
- [x] 0 allocaties per frame in de render-loop (controleren met `dotnet-counters`) (een test
  meet 0 bytes per frame met `GC.GetAllocatedBytesForCurrentThread`. Met `dotnet-counters` op
  de draaiende engine in Release, de instellingen-app dicht en 5 minuten per stand: regenboog
  op 30 fps ~101 KB per minuut, statisch zonder render-timer ~89 KB per minuut (73–114 KB per
  minuut). Dat verschil valt binnen de spreiding van de statische meting, ook al zijn het 1.800
  frames per minuut, dus geen meetbare allocatie per frame. De rest komt van het verbinden met
  OpenRGB en van de meting zelf. Met de app open maakt de engine per frame een kopie voor het
  voorbeeld)
- [x] Animatie op 30 fps met UI dicht: < 1% CPU (Release, regenboog op de gesimuleerde
  apparaten: ~0,02% van de pc, < 0,5% van één kern)
- [x] Per-LED-kleuren blijven bewaard na herstart

### Taak 5 t/m 8 – Per apparaattype

Gebruik deze opdracht vier keer, telkens met één type: **5** moederbord en RAM, **6** GPU, **7** fans, case-LED en ARGB-strips, **8** toetsenbord, muis en headset.

**Opdracht:** Maak de ondersteuning voor `<type>` af. Toon het juiste icoon en de zones in de UI. Test met de echte hardware van de gebruiker en noteer wat werkt in `docs/hardware.md`. Specifiek per type:

- **Fans en strips:** zonegrootte instelbaar als OpenRGB dat toestaat (resizable zones), fan-ringen apart te kiezen
- **Toetsenbord:** preview als matrix met de echte toetsposities uit OpenRGB's matrix-map
- **Headset:** als OpenRGB het model niet ondersteunt, alleen netjes vermelden, geen eigen driver bouwen

**Acceptatie:**

- [ ] Alle apparaten van dit type van de gebruiker verschijnen met juiste LED-aantallen
- [ ] Statische kleur, helderheid en minstens Rainbow werken erop
- [ ] Na slaapstand en hervatten staan de kleuren weer goed
- [x] `docs/hardware.md` bijgewerkt (thuistest 24-11-2026)

De eerste drie criteria vragen echte hardware. Na de thuistest van 24-11-2026 (1.5.90, gezien
door de gebruiker) staan ze open omdat ze niet voor elk type en elk apparaat helemaal gehaald
zijn:

- **Taak 5, moederbord en RAM:** moederbord gehaald voor alle drie (53 → 68 LED's in 5 zones,
  gelijk aan OpenRGB; statisch, helderheid, Regenboog en de andere effecten; kleuren terug na de
  slaapstand). Geen RGB-RAM.
- **Taak 6, GPU:** n.v.t., de videokaart heeft geen RGB en staat niet in OpenRGB.
- **Taak 7, fans, case-LED en ARGB-strips:** via de ARGB-headers van het moederbord gehaald voor
  alle drie; LED-aantallen gemeten (strip 26, 10 per fan, koelerfans 3 × 10 in serie).
- **Taak 8, toetsenbord, muis en headset:** G213 (5 gebieden) en G502 gehaald voor alle drie.
  G733: LED-aantal klopt en een statische kleur komt aan, maar OpenRGB ziet hem niet altijd;
  helderheid, Regenboog en de slaapstand zijn op de headset niet bevestigd.

Wat per
type gebouwd en zonder hardware getest is (met nepdata van OpenRGB, een kleine SDK-server en
een nepklok):

- **Taak 5, moederbord en RAM:** icoon, type en zones in de instellingen-app, een gesimuleerd
  moederbord en twee RAM-sticks, en herstellen na het ontwaken.
- **Taak 6, GPU:** icoon en typenaam "Videokaart", een gesimuleerde videokaart met twee zones,
  kaarten zonder "Direct"-modus, twee dezelfde kaarten en herstellen na het ontwaken.
- **Taak 7, fans, case-LED en ARGB-strips:** iconen en typenamen ("Ventilator", "LED-strip",
  "Behuizing"), het case-type van nieuwere OpenRGB-versies, de lengte van resizable zones
  instellen (met per-LED-kleuren die meeschuiven), een ring of andere zone kiezen door op de
  naam te klikken, en gesimuleerde apparaten (fan met twee ringen, ARGB-controller,
  behuizing). Later uitgebreid met fans als ring (#23) en zonelengtes bewaren (#24).
- **Taak 8, toetsenbord, muis en headset:** iconen en typenamen ("Toetsenbord", "Muis",
  "Headset"), de matrix-map van OpenRGB als `LedMatrix` bij de zone, een voorbeeld dat elke
  toets op zijn plek tekent en meekrimpt in een smal venster, en gesimuleerde apparaten
  (toetsenbord van 104 toetsen, muis met vier zones, headset met twee zones). Een headset die
  OpenRGB niet kent, staat netjes vermeld in `handleiding.md`; er komt geen eigen driver. Later
  uitgebreid met toetsnamen en brede toetsen (#23).

### Taak 9 – Installer

**Opdracht:** Maak één `BuurmansRgb-setup.exe` (Inno Setup) volgens `docs/openrgb-meeleveren.md`. De installer zet BuurmansRgb self-contained in `Program Files`, installeert stil PawnIO (`-install -silent`) en OpenRGB als service (de MSI met `ADDLOCAL=OpenRGBApplication,OpenRGBRegisterService`, overgeslagen als de service `OpenRGB` al bestaat), en start daarna de engine als de gewone gebruiker met `--first-run`, die "Starten met Windows" aanzet. Een build-script publiceert de apps, haalt de MSI en PawnIO op met een SHA-256-controle, en bouwt de installer. Verwijderen haalt BuurmansRgb en de autostart weg, en vraagt of OpenRGB en PawnIO ook weg moeten als de installer die zelf heeft geïnstalleerd.

**Acceptatie:**

- [x] Eén `BuurmansRgb-setup.exe`, met één UAC-vraag en zonder losse .NET-runtime
- [x] Na installeren draait de service `OpenRGB` en luistert er iets op `127.0.0.1:6742`
- [x] De engine draait als de gewone gebruiker, staat in "Starten met Windows" en verbindt met OpenRGB
- [x] Verwijderen haalt BuurmansRgb, de autostart en (op verzoek) OpenRGB en PawnIO weg
- [x] Getest in Windows Sandbox, niet op de pc van de gebruiker (in plaats daarvan, op keuze van
  de gebruiker, getest op de eigen pc thuis)

Stand taak 9: de installer (Inno Setup 7.1, self-contained, ongeveer 77 MB), het build-script
met SHA-256-controle, `--first-run` in de engine (met tests) en een Windows Sandbox-test die
installeert, controleert en weer verwijdert zijn gebouwd. Windows Sandbox stond niet aan op de
ontwikkel-pc. Op 20-10-2026 heeft de gebruiker de installer op de eigen pc thuis gedraaid:
installeren, de service `OpenRGB`, de engine met autostart en verwijderen werken. De
Sandbox-test blijft beschikbaar om een nieuwe installer te testen zonder iets op je eigen pc
te installeren, zie "Installer bouwen en testen" in `ontwikkelaars.md`.

## Uitbreidingen na taak 9

Na het bouwplan kwamen er losse uitbreidingen bij, elk in een eigen PR. Ze zijn gebouwd en
getest zonder hardware; wat op echte hardware getest moet worden, staat in `ontwikkelaars.md` onder
"Zelf testen op echte hardware".

| PR | Uitbreiding |
| --- | --- |
| #17 | Snelheid van bewegende effecten (10–300 %) en "Opgeslagen ✓" in de app |
| #18 | Effect Kleurenloop: eigen 2–8 kleuren die in elkaar overlopen |
| #19 | Profielen (nu scènes) opslaan, laden en verwijderen in `profiles.json` |
| #20 | Apparaten herkennen: knipperen, echt en gesimuleerd apart, uitleg bij een lege zone, locatie (adres of bus) bij dezelfde apparaten |
| #21 | OpenRGB-status in de app en de tooltip, gesimuleerde apparaten "Automatisch", "Altijd" of "Nooit" |
| #22 | Scènes aanzetten vanuit het tray-menu, elke dag op een tijd en zolang een programma draait |
| #23 | Voorbeeld: fans als ring, toetsnamen, brede toetsen en meer apparaattypes |
| #24 | Zonelengtes met − en + en een schuif, bewaren in `settings.json` en terugzetten |
| #25 | Pauzeren bij vergrendelen en slaapstand, met een melding en "Hervatten" in de app |
| #26 | Nieuw ontwerp "Werkplaats bij nacht" (`design/DESIGN.md`): navigatie Lampen, Kleur, Scènes, Buren en Instellingen, aan en uit per lamp, scènes als kaarten |
| #28 | Korte README met schermafbeeldingen; de uitleg naar `docs/handleiding.md` en `docs/ontwikkelaars.md` |
| #29 | Een kleur in de instellingenbestanden die niet te lezen is, alleen die overslaan |
| #30 | Logbestanden in `%AppData%\BuurmansRgb\logs` |
| #31 | De instellingen-app maar één keer open: een tweede start haalt het venster naar voren |
| #32 | De pagina Kleur loopt mee met een scène uit het tray-menu |
| #33 | Bijhouden welke scène aan staat: witte rand op de kaart en een vinkje in het tray-menu |
| #34 | Hooguit 20 beelden per seconde naar het voorbeeld, en geen als de app ze niet toont |
| #35 | De installer als download via GitHub Releases (`.github/workflows/release.yml`) |
| #39 | Ook een waarde van het verkeerde soort in de instellingenbestanden alleen overslaan (`LenientJson`) |
| #40 | De scène die aan staat onthouden na een herstart (`activeScene` in `settings.json`) |
| #41 | "Alles aan", "Alles uit" en "Logbestand openen" in het tray-menu |
| #42 | Vloeiendheid (`framesPerSecond`) en pauzeren bij vergrendelen in de instellingen-app, zonder herstart |
| #43 | Op Kleur alleen de beelden van de gekozen lamp, en uitgezocht waar het geheugen van de app zit |
| #44 | Kleine verbeteringen: Nederlandse namen voor de gesimuleerde lampen, knipperen grijs tijdens een pauze, meldingen, − en + herhalen, knipperen pas als de keuze rust, spoor van een schakelaar, "Alles selecteren", namen voor schermlezers, `--exit`, autostart na verplaatsen, niet pollen tijdens vergrendelen, geheugen na het tray-menu |
| #45 | De gloed van de lampjes hergebruiken: 25 % minder allocaties op Lampen |
| #46 | Tijden van scènes alleen op gekozen dagen (`loadOn`), met dag-knoppen bij "Vanzelf aanzetten" |
| #47 | Een programma voor een scène kiezen uit wat nu een venster heeft, of via "Bladeren…" |
| #48 | Bij "Automatisch" de gesimuleerde lampen pas tonen na de eerste verbindpoging met OpenRGB |
| #49 | Events `ProfilesChanged` en `OptionsChanged`: de app volgt scènes en opties die elders veranderen |
| #50 | De lege pagina Buren weg: samen met de buren kleuren is geen doel van de app |
| #51 | Gemiste tijden van scènes inhalen na het ontwaken en bij het starten (`catchUpSceneTimes`), te kiezen bij Instellingen |
| #52 | Sneltoetsen Ctrl+Alt+Shift+A en Ctrl+Alt+Shift+U voor "Alles aan" en "Alles uit" (`hotkeys`), uit te zetten bij Instellingen |
| #53 | Een kleur op een lamp die uit staat (ook per LED of in de kleurenloop) zet hem aan, meteen in de nieuwe kleur |
| #54 | Niet in de proceslijst kijken zolang Windows vergrendeld is of slaapt, ook als `pauseOnLockAndSleep` uit staat |
| #55 | Ook pauzeren als alleen het scherm uitgaat, zonder vergrendelen (`GUID_CONSOLE_DISPLAY_STATE`), onder `pauseOnLockAndSleep` en met een eigen melding in de app |
| #56 | Bij vergrendelen, slaapstand en scherm uit de lampen het laatste beeld laten houden, dimmen (20 %) of uitzetten (`pausedLights`), te kiezen bij Instellingen; de pauze uit het tray-menu blijft zoals hij was |
| #57 | Meer tijden per scène, elk met eigen dagen (bijv. 07:00 op werkdagen en 09:00 in het weekend), toe te voegen en weg te halen bij "Vanzelf aanzetten"; in `profiles.json` als `loadTimes`, één tijd blijft `loadAt` en `loadOn`; "Gemiste tijden inhalen" kijkt naar alle tijden |
| #58 | Een programma van een scène alleen laten tellen zolang het op de voorgrond staat (`foregroundOnly`, met een vinkje bij "Vanzelf aanzetten"), via `SetWinEventHook(EVENT_SYSTEM_FOREGROUND)`, zonder pollen zolang het niet vooraan staat; wisselen met Alt+Tab gaat rechtstreeks van de ene scène naar de andere |
| #59 | Eén zone laten knipperen met "Knipperen" naast de zonenaam in het voorbeeld (`FlashZoneAsync`), zodat je bij een moederbord met meer ARGB-headers ziet welke header welke fan of strip is; de rest van het apparaat houdt zijn kleuren |
| #60 | De per-LED-editor met het toetsenbord: Tab naar de actieve LED (met een focusring en zijn naam voor een schermlezer), pijltjes, Home en End om te bewegen, Spatie of Enter om te kiezen, Shift voor een reeks, Ctrl+A voor alles en Escape om de selectie op te heffen |
| #61 | `settings.json` met de hand aanpassen terwijl de engine draait: binnen een seconde gelden de opties, de verlichting en de zonelengtes, en de app loopt mee (`FileSystemWatcher`, zonder pollen); de eigen opslag en een kapot of half geschreven bestand veranderen niets, het bestand blijft zoals je het schreef en een opslag van de engine schrijft niet over een nieuwere wijziging heen |
| #62 | Een kleur van de kleurenloop en gekozen LED's veranderen meteen mee met de schuiven, de hex-code en de vaste kleuren (zonder knop; bij slepen wint de laatste kleur in de wachtrij, een lamp die uit staat gaat één keer aan); "Op de strip zetten" alleen nog voor de kleur van de hele lamp, en het gekozen vakje krijgt weer zijn dikke rand |
| #63 | Refactor na de review van #51–#62, zonder dat er voor de gebruiker iets verandert: de wisselvallige test van het twee keer verlengen van een LED-reeks staat vast, de opties van de engine worden op één plek gelezen en getoond, de schakelaars van Instellingen delen één viewmodel, de keuzelijsten één `EnumOption<TEnum>` en `settings.json` één soepele lezing van zulke keuzes, en de verborgen berichtvensters van de engine hebben één basisklasse |
| #64 | Ook pauzeren als de schermbeveiliging loopt, zonder vergrendelen: een `.scr`-venster vooraan (via de gedeelde `SetWinEventHook(EVENT_SYSTEM_FOREGROUND)`), bevestigd met `SPI_GETSCREENSAVERRUNNING`, zonder pollen; onder `pauseOnLockAndSleep` en `pausedLights`, met een eigen melding in de app; de schermbeveiliging telt niet als wegwisselen bij een scène op de voorgrond |
| #65 | "Zones gelijk" per lamp: het effect rendert één keer over de langste zone en elke zone krijgt hetzelfde beeld, een kortere uitgerekt (bijv. de twee zones van één LED van een muis in een regenboog één kleur); een schakelaar in het voorbeeld bij een lamp met twee of meer zones met LED's, bewaard als `zonesAlike` in `settings.json`, niet bij Per LED en geen deel van een scène |
| #66 | Vier nieuwe effecten: Fonkelen (`twinkle`, willekeurige LED's die oplichten en langzaam uitdoven), Komeet (`comet`, een punt met een staart dat rond het apparaat loopt), Scanner (`scanner`, een punt dat heen en weer gaat, zoals bij Knight Rider) en Vuur (`fire`, warm geel, oranje en rood dat onrustig flakkert); met de snelheidsschuif, de kleur van de lamp (Vuur heeft vaste warme kleuren), op één LED nog levendig en zonder allocaties per frame: het toeval komt uit een vaste hash van LED, tijd en apparaat, dus hetzelfde beeld op dezelfde tijd en toch elke lamp zijn eigen fonkeling en vuur |
| #67 | Opruimen na de review van #64–#66, zonder dat er voor de gebruiker iets verandert: de commentaren bij de pauze noemen ook de schermbeveiliging, de ideeën voor effecten per zone zijn één punt en de engine-tests maken een `AutoPause` met fakes op één plek (`AutoPauses.WithFakes`) |
| #69 | Eigen kleuren voor Fonkelen, Komeet, Scanner en Vuur (1–8, net als de kleurenloop): Komeet elke ronde de volgende kleur, Scanner elke keer heen of terug, Fonkelen elke fonkeling een willekeurige kleur uit de lijst en Vuur van de eerste kleur (de gloed) naar de laatste (de felste vlam), bijv. blauw vuur of groen "gif". Per lamp per effect een eigen lijst (`effectColors` in `settings.json` en `profiles.json`, `SetEffectColorsAsync` en `ClearEffectColorsAsync`), dus wisselen tussen effecten houdt elk zijn kleuren en een scène neemt ze mee; zonder lijst de kleur van de lamp, of bij Vuur donkerrood, rood, oranje en geel, zodat bestaande instellingen en scènes er hetzelfde uitzien. Op Kleur dezelfde vakjes met + en − als bij de kleurenloop (een gedeelde editor), de kleurkiezer verft het gekozen vakje meteen; gekozen LED's gaan voor; "Standaardkleuren" haalt de eigen lijst weer weg. De scènekaart toont de kleuren. Zonder allocaties per frame |
| #74 | Meer kleuren: de kleurenloop heeft 2–12 kleuren (was 2–8), en Fonkelen, Komeet, Scanner en Vuur 1–12 (was 1–8). De vakjes van een lijst staan in rijen van hooguit zes, met + en − rechts naast de eerste rij. Een oudere versie leest een lijst van 9–12 kleuren als de standaard |
| #75 | "Lampen" heet nu "Apparaten" in alle teksten die je leest: de pagina Apparaten, "Apparaten in huis", "Welk apparaat?" bij Kleur, de OpenRGB-status ("verbonden, 5 apparaten") in de app en het tray-icoon, de gesimuleerde apparaten bij Instellingen en de handleiding. Er staat ook een toetsenbord, muis of headset tussen. De namen in de code (`LampsPage`, `LampItem`) blijven |
| #76 | De gereedschapskist op Kleur: kleinere vakjes (32 px in plaats van 44), Echt rood, Echt groen en Echt blauw naast de zes kleuren van het ontwerp, en "Eigen kleuren": + zet de huidige kleur erbij (hooguit 12, elke kleur één keer), weghalen met rechts klikken of Delete. De engine bewaart ze als `customColors` in `settings.json` |
| #77 | "Verversen" bij Apparaten laat OpenRGB opnieuw naar apparaten zoeken, voor een apparaat dat niet vanzelf terugkomt (bijv. een koptelefoon die uit en weer aan ging): de watcher stuurt `REQUEST_RESCAN_DEVICES` (pakket 140) en de engine wacht op de nieuwe lijst; geen antwoord binnen 5 s of geen verbinding, dan verbindt hij opnieuw en haalt hij de lijst opnieuw op. De gesimuleerde apparaten zoeken ook opnieuw (`IRescannableDeviceProvider`, `RescanDevicesAsync`). De knop zegt "Zoeken…" tot de engine antwoordt (hooguit 15 s) en meldt als OpenRGB niet bereikbaar is |
| #78 | "Tellen" bij een zone waarvan je de lengte instelt (een ARGB-header) telt de LED's: de engine zet de zone even op zijn grootste lengte en laat één LED meer per tik branden (1, 2 of 5 per seconde), de nieuwste groen en de eerdere wit, op de render-loop en zonder allocaties per frame (`ZoneCount`, `ZoneCounter`). Het voorbeeld toont een grote teller met Pauze/Doorgaan, − en +, het tempo, "Dit is de laatste" (zet de lengte via `ResizeZoneAsync`) en "Stoppen" (de oude lengte terug). Het tellen stopt, met de oude lengte terug, bij een andere zone, bij een ander apparaat of buiten Kleur (een telling die deze app startte), als de app sluit of wegvalt, bij Verversen, bij elke pauze en als de engine stopt; een apparatenlijst zonder de zone of met een lengte van elders stopt het zonder lengte (`StartZoneCountAsync`, `SetZoneCountAsync`, `StopZoneCountAsync`, `ZoneCountChanged`) |
| #79 | "Richting" (0–359°) per apparaat en bij "Hele huis" voor Regenboog, Golf en een verspreide Kleurenloop: elke LED heeft een plek (`LedPlaces` in Core: de matrix-map met brede toetsen, een fan-ring als cirkel, verder een rij), en die effecten rekenen met `x·cos θ + y·sin θ` in plaats van de index (`IDirectedEffect`), per apparaat vooraf uitgerekend en zonder allocaties per frame. Zonder richting is het beeld bit voor bit zoals ervoor; een strip kan alleen vooruit of achteruit. Bewaard als `direction` in `settings.json` en in scènes (`SetDirectionAsync`, `LightingChanged`); een schuif naast de snelheid op Kleur met "Volgorde van de LED's" om hem uit te zetten, en het voorbeeld tekent de ringen en toetsen op dezelfde plekken |
| #80 | Eigen effecten van stappen: een naam en 1–32 stappen, elk één kleur of een patroon per LED (overgenomen uit de per-LED-editor, uitgerekt over een apparaat met meer of minder LED's), met een tijd om te blijven staan en een tijd om over te lopen naar de volgende (0–60 s); na de laatste weer de eerste. De engine speelt ze als `StepEffect` (tijdgebaseerd, met de snelheid, zonder allocaties per frame) en bewaart ze in `effects.json` (`CustomEffectLibrary`, gelezen bij het starten); ze staan onder hun naam in de effectkeuze, met een `id` als `custom:1a2b3c4d` in de verlichting en in scènes. Een verwijderd effect wordt Statisch, ook in een scène, en een oudere versie leest het als een onbekend effect. Op Kleur maakt "+ Eigen effect maken" er een, en het paneel "Eigen effect" hernoemt en verwijdert het en voegt stappen toe, haalt ze weg en ordent ze, met een live voorbeeld (`IEngineApi`: `GetCustomEffectsAsync`, `SaveCustomEffectAsync`, `DeleteCustomEffectAsync`, `CustomEffectsChanged`) |
| #81 | "Herstarten" in het tray-menu herstart buurmansRgb en de services OpenRGB en PawnIO, als een apparaat of de verbinding hapert: met één UAC-vraag start de engine zichzelf nog een keer met adminrechten (`--restart-services`), die OpenRGB stopt, PawnIO stopt, PawnIO start en OpenRGB start (PawnIO best effort: niet gevonden of niet te stoppen wordt overgeslagen) en wat hij deed als exitcode teruggeeft. Daarna sluit de engine een open instellingen-app en start een nieuwe engine (`--restarted`), die wacht tot de oude weg is, meldt wat er herstart is en de instellingen-app weer opent. Geen toestemming: alleen buurmansRgb herstart. Zonder OpenRGB en PawnIO komt er geen UAC-vraag (`EngineRestarter`, `ServiceRestarter` achter `IServiceManager`, met advapi32 in plaats van een NuGet-pakket) |
| #88 | Uitleg bij de gesimuleerde apparaten: zolang er bij "Automatisch" alleen gesimuleerde apparaten zijn, zegt een regel onder "Apparaten in huis" dat het nep-apparaten zijn om de app te proberen en dat de echte vanzelf komen zodra OpenRGB ze ziet, met "Naar Instellingen"; weg met een echt apparaat en bij "Altijd" of "Nooit". De tooltip van "+ Erbij knutselen" zegt dat OpenRGB de apparaten toevoegt en Verversen opnieuw zoekt |
| #89 | Uitleg bij het effect: onder de effectkeuze op Kleur zegt één korte zin wat het gekozen effect doet, voor elk ingebouwd effect (bijv. "Een lichtpunt gaat heen en weer, zoals bij Knight Rider." bij Scanner), en bij een eigen effect hoeveel stappen het heeft ("Jouw effect: 3 stappen."). Een schermlezer leest de zin als de hulptekst van de keuze; hij loopt mee als een scène of het tray-menu het effect wijzigt, en de ruimte van de langste zin blijft vrij, zodat er niets verspringt |
| #90 | Eerst vragen bij het verwijderen: een scène of een eigen effect verwijderen vraagt het in een dialoog in de stijl van de app (donker, met de eigen titelbalk), met "Annuleren" en "Verwijderen" uit `Strings.resx` in plaats van een `MessageBox` met de knoppen in de taal van Windows ("Yes" en "No"); bij een eigen effect, dat eerst zonder vragen verdween, zegt de vraag dat apparaten en scènes met dit effect Statisch worden. Modaal op het hoofdvenster, de focus begint op Annuleren, Escape is Annuleren, en een schermlezer leest de vraag als de naam van het venster |
| #91 | Herkenbare programma's bij "Kies uit wat nu draait": elk programma met de naam uit zijn exe-bestand (`FileDescription`) en de exe-naam erachter, bijv. "Microsoft Outlook (olk.exe)", anders de venstertitel en anders de exe-naam, op alfabet van die naam; in het veld komt nog steeds alleen de exe-naam. Onderdelen van Windows zonder eigen app (`ApplicationFrameHost.exe`, `TextInputHost.exe`, het startmenu, zoeken, meldingen en snelle instellingen en het vergrendelscherm) staan er niet meer bij. De lijst wordt op de achtergrond gelezen, al zodra een scène opengaat, zodat hij zonder haperen en de eerste keer niet leeg openklapt, en een programma dat niet te lezen is (andere gebruiker, beveiligd) staat er met zijn venstertitel of exe-naam |
| #92 | Instellingen aangevuld met wat eerst alleen in het tray-menu stond: de schakelaar "Starten met Windows" (via de engine, die hem met het tray-item deelt in `AutoStartSwitch`: wijzig je hem in het menu, dan volgt de app via `OptionsChanged`, en het menu toont wat de app zette; lukt het niet, dan springt hij terug met dezelfde melding als het tray-icoon), de knop "Logbestand openen" (de app opent `engine.log` zelf, zodat het ook werkt als de engine niet draait), en onderaan het versienummer van buurmansRgb (de link "Handleiding" blijft verborgen tot de handleiding een plek heeft die iedereen kan openen: de repo op GitHub is privé). `IEngineApi` kreeg `GetAutoStartAsync` en `SetAutoStartAsync` |
| #95 | De contrastthema's van Windows: staat er een aan, dan krijgen tekst, vlakken, randen, knoppen, links, focus, hover en selectie in de instellingen-app de kleuren van dat thema (`SystemColors`), live via `SystemParameters.StaticPropertyChanged` en terug naar het donkere ontwerp als het thema uitgaat (`ContrastTheme`, getest met een nep-`IHighContrast`). De LED's, hun gloed en de kleuren die je instelt blijven; de engine verandert niet |
| #97 | De tekstgrootte van Windows (Toegankelijkheid → Tekstgrootte, 100–225 %): de lettermaten van de instellingen-app groeien mee, live zodra je hem verandert (`TextSizes`, uit `TextScaleFactor` onder `HKCU\Software\Microsoft\Accessibility`, getest met een nep-`ITextScale`). De navigatiebalk wordt breder, kolommen op Kleur gaan onder elkaar, velden en keuzelijsten worden breder (het veld van de hex-code past een hele code tot 225 %) en tekst loopt om in plaats van afgekapt te worden; iconen, LED's, klikmaten en het woordmerk blijven even groot. De engine verandert niet |
| #98 | Grotere klikdoelen in het voorbeeld (WCAG 2.5.8, 24 × 24 px): een klik tot 12 px van het midden van een LED kiest die LED, ook naast het bolletje van 14 px, net boven of naast het voorbeeld en bij een verkleind toetsenbord met toetsen van 7 px; tussen twee LED's de dichtstbijzijnde, op een LED altijd die, een brede toets zoals de spatiebalk over zijn hele breedte, en verder van elke LED niets (`LedLayout.NearestLed`, voor de strip, de ring en het toetsenbord). De tooltip noemt de LED die een klik daar kiest; Shift+klik, de naam van een zone en Knipperen erboven, het toetsenbord en UI Automation werken als eerst. De engine verandert niet |
| #99 | Minder beweging (WCAG 2.3.3): staat "Animatie-effecten" van Windows uit (`SystemParameters.ClientAreaAnimation`), dan staat het voorbeeld op Apparaten en Kleur stil, met de regel "Voorbeeld staat stil omdat animaties in Windows uit staan." en "Laten lopen" (daarna "Stilzetten") voor de rest van de sessie; live als de instelling verandert. Stil stuurt de engine geen beelden (het bestaande `SetFramesWantedAsync`) en haalt de app één beeld op na elke wijziging, pauze, stap van Tellen of andere pagina; Knipperen wordt een markering op de kaart ("Knippert nu op het apparaat") in plaats van wit aan en uit. De engine en de apparaten veranderen niet |
| #104 | De pauze "scherm uit" volgt het scherm van de eigen sessie (`GUID_SESSION_DISPLAY_STATUS`) in plaats van dat van de console (`GUID_CONSOLE_DISPLAY_STATE`): via Extern bureaublad is de monitor aan de pc uit terwijl je naar je sessie kijkt, en dan pauzeerde de engine meteen bij het starten, stonden Knipperen en Tellen grijs en meldde de app "Effecten gepauzeerd zolang het scherm uit is". Gedimd (2) telt nog steeds als aan. Komt de sessie op een ander scherm (`ConsoleConnect` of `RemoteConnect`), dan beëindigt `AutoPause` zoals eerst een pauze van het vorige scherm, en registreert `SystemDisplayEvents` opnieuw, waarna Windows de toestand van het nieuwe scherm nog een keer stuurt: staat dat uit, dan pauzeert de engine opnieuw (geen polling of timer). Elke pauze en elke hervatting staat met de reden in `engine.log` ("Effects paused (screen off).", "Pause ended (locked); effects run again.", met de redenen die nog gelden erbij; `PauseLog` in `LightingController.SetPaused`, dus ook de pauze uit het tray-menu). De melding in de app en het IPC-contract veranderen niet |
| #105 | OpenRGB weg na echte apparaten (`openrgb-weg`): "Automatisch" toont de gesimuleerde apparaten alleen zolang er op deze pc nog nooit een echt apparaat was. Zodra er een apparaat van OpenRGB in de lijst staat, legt `SimulatedDevicesSwitch` dat vast en bewaart de engine het als `hadRealDevices: true` in `settings.json` (alleen geschreven als het `true` is; met de hand op `false` of weg geldt tot er weer een echt apparaat is), zodat het ook geldt na een herstart terwijl OpenRGB nog niet draait. "Altijd" en "Nooit" blijven zoals ze waren. Valt OpenRGB weg, dan staat op Apparaten zonder apparaten de kaart "De verbinding met je apparaten is weg." met "Opnieuw verbinden" (`RescanDevicesAsync`, zegt net als Verversen "Zoeken…") en een verwijzing naar "Herstarten" in het tray-menu, voorgelezen als hij verschijnt; de app leest het feit met `GetHadRealDevicesAsync` naast de andere opties (`OptionsChanged`). Een pc zonder ooit echte apparaten ziet ze zoals eerst |
| #106 | De reden bij grijze knoppen (`knop-reden`): zolang de effecten gepauzeerd zijn, staat boven de kaarten van het voorbeeld op Kleur één regel "Knipperen en Tellen kunnen niet zolang de effecten gepauzeerd zijn." (`PreviewActionsHint`, `PreviewViewModel.ActionsHint`), ook bij "Hele huis", met de echte reden erachter (vergrendeld, slaapstand, schermbeveiliging, scherm uit) en bij de pauze uit het tray-menu de knop "Hervatten" (via `ResumeRequested`, zoals de pauzemelding); een schermlezer leest de regel als hij komt. De tooltips op de knoppen blijven. Een knop die niets doet is niet meer de hele knop op 40 % (3,4:1): de tekst in `DisabledTextColor` (`#93918C`, 4,5:1 of meer op `bg`, `surface`, `surface-raised` en `preview-bg`) op een vlak dat de kaart laat zien, met de rand van een kaart; in een contrastthema `GrayText`. Het spoor van een schakelaar die uit staat is `SwitchOffTrackColor` (`#74727A`, minstens 3:1 op die vier vlakken; was `led-off`, 1,4:1) met een lichtere `knob-off` (`#DAD7D1`, 3,3:1 op het spoor). `TokenContrastTests` bewaakt die paren; de afwijking van het ontwerp staat in de handleiding |
| #107 | Eén statusregel (`een-melding`, panelvoorstel B): bovenaan Apparaten en Kleur staat hooguit één melding in één kaart (`StatusLine`, `StatusLineViewModel`, in `design/DESIGN.md` § 4 als Statusregel), de belangrijkste eerst: de verbinding met je apparaten weg (alleen op een pc die echte apparaten had, met "Opnieuw verbinden") > effecten gepauzeerd (met "Hervatten" bij de pauze uit het tray-menu; "Effecten lopen weer." blijft 5 s) > voorbeeld staat stil (met "Laten lopen"/"Stilzetten"). Gelden er meer, dan klapt "Details" (een toggle, "Details: nog 1 melding" voor een schermlezer) de andere uit onder de regel, elk met zijn eigen knop, zonder animatie, zodat een verdrongen melding nooit stil verdwijnt. De `PauseBar` en `PreviewMotionBar` zijn weg; de kaart bij de lijst op Apparaten (#105) is alleen nog de lege staat ("Hier komen je apparaten zodra de verbinding terug is", met de verwijzing naar Herstarten), zonder eigen "Opnieuw verbinden" en zonder voorlezen, zodat er per pagina één melding is; de regel boven het voorbeeld blijft. De status rechtsboven op Apparaten staat in gewone taal ("5 apparaten verbonden", "Geen verbinding met je apparaten"; op een pc die nog nooit een echt apparaat had "Nog geen echte apparaten gevonden"), met de technische zin (OpenRGB, SDK-server op 127.0.0.1:6742) en de tip in de tooltip en uitgeschreven bij Instellingen, en zonder verbinding (op een pc die echte apparaten had, of bij "geen goed antwoord") de knop "Herstarten", die via `IEngineApi.RestartAsync` doet wat het tray-item doet (`TrayApplicationContext.RequestRestart`). "Wijzigingen worden automatisch opgeslagen" blijft onderaan als subtekst |
| #111 | Autostart na een update (`update-autostart`, panelvoorstel H): de installer start de engine na elke installatie, ook een update, met `--first-run`, en dat zette "Starten met Windows" weer aan, ook als je het had uitgezet. Nu onthoudt de engine dat je zelf koos: het tray-item en de schakelaar bij Instellingen gaan allebei via `AutoStartSwitch.SetEnabled`, dat `Chosen` meldt, en `EngineHost` bewaart dat als `autoStartChosen: true` in `settings.json` (een nieuw bestand zegt `false`). `--first-run` zet het alleen aan zolang die keuze er niet is (`EngineHost.StartAutoStart`), dus de installer hoeft niet te weten of het een update is. Een `settings.json` zonder het veld (1.5.0 of eerder) krijgt het bij elk starten uit de Run-sleutel: uit telt als je keuze, want die installer zette het aan; aan telt niet. Dat gaat mee met de eerstvolgende opslag, niet apart, zodat een bestand dat bij het starten niet te lezen was (vergrendeld, geen toegang) nooit door de standaardinstellingen wordt overschreven. Een Run-sleutel die niet te lezen is, geeft geen keuze. Een bestand dat niet leest, geeft geen keuze en wordt net zo behandeld. Met de hand gewijzigd houdt de engine wat het bestand zegt |
| #112 | Netjes verwijderen (`verwijderen-netjes`, panelvoorstel H): de uninstaller stopte de engine met `taskkill /F /IM`, dus hard en bij alle gebruikers, en ruimde de `HKCU` en `{userappdata}` op van wie de UAC-vraag beantwoordde. Nu leest `InitializeUninstall` via WMI de eigenaar van de eerste, niet-verhoogde kopie van de uninstaller (`ExecAsOriginalUser` werkt niet in Uninstall): de gebruiker die het verwijderen startte. Is dat dezelfde als de verhoogde, dan krijgt de engine eerst `--exit` (bewaart de laatste wijziging) en tot 10 s de tijd; daarna `taskkill /F /FI "USERNAME eq …"` als vangnet, ook voor de instellingen-app, nooit voor andere gebruikers. Bij een andere beheerder bereikt `--exit` de engine niet en volgt meteen `taskkill` met de filter; de autostart gaat dan uit `HKU\<SID>` en de instellingen uit de `AppData` van die gebruiker. Lukt het niet om de gebruiker vast te stellen, dan krijgt de engine van wie de uninstaller draait toch `--exit` en 3 s, en blijven autostart en instellingen van iedereen staan. De vraag over de instellingen komt alleen als de map er is; `UninstallLogging=yes` en regels in het log over wat er gebeurde. `InstallerScriptTests` controleert de tekst van het script, de Sandbox-test het log; beperkingen en hoe andere gebruikers hun instellingen weghalen in `installatie.md` |
| #113 | Installatie-uitleg (`installatie-uitleg`, panelvoorstel H), alleen documentatie: `installatie.md` beschrijft wat er altijd draait (de service `OpenRGB` automatisch onder LocalSystem zonder argumenten, dus het adres `127.0.0.1:6742` als standaard van OpenRGB 1.1 en niet vast in de installer; de SDK-server zonder wachtwoord en de lekken van augustus 2026; de driver PawnIO, waarom in plaats van WinRing0 en dat het starttype onbekend is), wat er over anti-cheat bekend is (FACEIT, Vanguard, Easy Anti-Cheat, BattlEye; onbekend staat er als onbekend), stil installeren en verwijderen met de parameters van Inno Setup en wat ze bij deze installer doen, en welke RGB-software je afsluit (met proces- en servicenamen, ook een tweede OpenRGB op 6742), met de bronnen als links. De handleiding legt hetzelfde in gewone taal uit onder "OpenRGB en hardware" |
| #114 | Conflict-melding (`conflict-melding`, panelvoorstel H): de engine kijkt of andere RGB-software draait die dezelfde LED's aanstuurt, met één lijst van exe-namen (`OtherRgbSoftwareList`: SignalRGB, Corsair iCUE, Razer Synapse/Chroma, ASUS Armoury Crate/LightingService, MSI Mystic Light, Gigabyte RGB Fusion, met per programma hoe zeker de namen zijn; die van RGB Fusion is een gok), en een tweede OpenRGB: een `OpenRGB.exe` in een gebruikerssessie terwijl die van de service in sessie 0 draait. Alleen bij het starten, na het ontwaken (`ResumeRestorer.Restored`) en bij "Verversen"/"Opnieuw verbinden", met één `Process.GetProcesses()`: geen timer of polling. Niet met de `ProcessList` van de scènes, want die opent elk proces en ziet de services in sessie 0 dan niet; `GetProcesses` geeft naam en sessie zonder te openen. De statusregel zegt per programma "SignalRGB draait ook en kan je kleuren overschrijven.", na de verbinding weg en vóór de pauze (`design/DESIGN.md` § 4), met "Uitleg", dat onder de melding in de app uitklapt hoe je het programma afsluit, zijn autostart uitzet en een service op Handmatig zet (met een tweede klik dicht, een wisselknop zoals Details; een link naar "Andere RGB-software" in de handleiding pas met een `GuideAddress`; niet "Details", want zo heet het uitklappen al) en "Niet meer melden", voorgoed per programma als `dismissedOtherRgbSoftware` in `settings.json` (met de hand weghalen toont hem weer). Nieuw in het IPC-contract: `OtherRgbSoftwareChanged`, `GetOtherRgbSoftwareAsync` en `DismissOtherRgbSoftwareAsync`. Het tray-icoon zegt er niets over |
| #115 | Instellingen beheren (`instellingen-beheer`, testpanel 1-11-2026, Kees en Jayden): bij Instellingen "Map met instellingen en logs openen" (`%AppData%\BuurmansRgb` in Verkenner, het pad uit `DataFolder` dat engine en app delen), en "Instellingen bewaren…" en "Instellingen terugzetten…": een zip van `settings.json`, `profiles.json` en `effects.json` die de engine maakt en terugneemt (`ExportSettingsAsync`, `RestoreSettingsAsync`), zodat de zip de laatste wijziging heeft en geen saver over een teruggezette zip heen schrijft. Terugzetten vraagt het eerst in een `ConfirmDialog` met "Terugzetten"; de engine controleert de zip helemaal (alleen die drie namen bovenaan, geen map of pad, hooguit 4 MB gepakt en 16 MB per bestand uitgepakt, elk bestand te lezen door de stores), zet de bestanden van nu in `backups` (de laatste vijf) en vervangt ze dan als een wijziging met de hand, zonder herstart; bij een fout verandert er niets (de bestanden, de verlichting en de scène die aan stond gaan terug). "Starten met Windows", `autoStartChosen` en `hadRealDevices` blijven van deze pc. Bovenaan "Licht op de achtergrond": het geheugen (working set) en de CPU (deel van de hele pc) van de engine, die de app zelf elke 2 s meet met het proces-id van de engine (`GetProcessIdAsync`), alleen zolang Instellingen open is en het venster niet geminimaliseerd; geen live region. De engine heeft geen timer of polling erbij |
| #116 | Refactor na de review van #111–#115, zonder dat er voor de gebruiker iets verandert: de stores halen hun pad uit `SettingsFiles` en de bestandsnamen van `SettingsBackup`, het lezen van de bestanden en de kopieën in `backups` staan in `SettingsFiles` in plaats van `EngineHost`, tests houden `AppName` en `FirstRunArgument` van de installer gelijk aan die van de engine (`DataFolder.Name`, `RegistryAutoStart.ValueName`, `EngineOptions.FirstRunArgument`), en `installatie.md` en de handleiding zeggen dat "Ja" bij verwijderen ook `logs` en `backups` weghaalt |
| #117 | Gewone taal (`gewone-taal`, panelvoorstel I): een knop of link zegt in gewone woorden wat hij doet; alleen een kop houdt zijn knipoog. "Uit de gereedschapskist" op Kleur heet "Kleuren", Echt rood, groen en blauw heten Fel rood, Fel groen en Fel blauw (ook in de kleurnamen voor de schermlezer: "fel blauw, #0000FF"), "+ Nieuwe scène in elkaar zetten" werd "+ Nieuwe scène" (met "Scène 'Gamen' opgeslagen." en in het tray-menu "Nog geen scènes – maak ze in de instellingen"). "+ Erbij knutselen" en "Naar Instellingen" op Apparaten gingen naar dezelfde plek: nu is er één link, "Hoe komt een apparaat erbij?" naast de kop, naar Instellingen, waar bovenaan bij OpenRGB de uitleg staat dat OpenRGB de apparaten toevoegt en Verversen opnieuw zoekt. De zones van de gesimuleerde apparaten heten Nederlands ("Binnenring", "ARGB-aansluiting", "Kanaal 2"); `RgbZone` kreeg een `Id` los van de naam, met bij de gesimuleerde zones hun vroegere Engelse naam, en `ZoneLengthKeeper` kent een zone aan die id (`Key`), zodat `zoneLengths` in een bestaande `settings.json` blijft passen. Zones van echte apparaten hebben geen id en heten zoals OpenRGB ze noemt. `PlainWordsTests` houdt de oude woorden uit de `Strings.resx` van de instellingen-app, de engine en `Providers.Simulated` |
| #118 | Slaapstand vooraan (`slaapstand-vooraan`, testpanel 1-11-2026, Henk): bovenaan Instellingen een eigen blok "Als de pc slaapt of vergrendeld is" (een kop voor de schermlezer, die ook de naam van de keuze is) met `pausedLights` in gewone taal, "Uitzetten", "Dimmen" en "Laten branden" (eerst "Uit", "Dimmen (20 %)" en "Laatste beeld laten staan"), en de schakelaar "Pauzeren bij vergrendelen, slaapstand en scherm uit" boven de keuze, weg uit "Effecten"; zolang die uit staat is de keuze grijs met een regel waarom. Een nieuwe installatie begint met "Uitzetten" (keuze van de gebruiker). Omdat de engine `pausedLights` altijd wegschrijft, is een `settings.json` zonder het veld van vóór #56 en houdt die "Laten branden", wat die pc deed; alleen `LoadOrCreate` zonder bestand gebruikt `EngineSettings.CreateNew()` met `Off`. Ook een bestand dat niet leest en een teruggezette zip zonder het veld houden "Laten branden". De engine stuurt niets anders dan eerst |
| #119 | Wat blijft bewaard (`wat-blijft-bewaard`, testpanel 1-11-2026, Henk): bij Instellingen, onder "Als de pc slaapt of vergrendeld is", het blok "Na een herstart" (een kop voor de schermlezer) met wat de engine bij het starten uit `settings.json` terugzet: de kleur en het effect van elk apparaat en of het aan of uit staat, of de scène die aan staat (`activeScene`), de helderheid, en de keuze bij slaapstand (`pausedLights`, of dat het pauzeren uit staat). Staat "Gemiste tijden inhalen" aan en heeft een scène een tijd, dan zegt het blok dat bij het starten de scène aankomt waarvan de tijd het laatst voorbij is, ook na een kleur of scène met de hand. Het blok loopt mee met een scène die aan- of uitgaat, de keuze bij slaapstand en "Starten met Windows" (`AfterRestartViewModel`). Staat "Starten met Windows" uit, dan zegt het dat de verlichting na een herstart niet vanzelf terugkomt, met de knop "Starten met Windows aanzetten", die dezelfde weg gaat als de schakelaar en dus `autoStartChosen` zet; daarna gaat de focus naar die schakelaar. Op Kleur gaat de kleur van een apparaat, en bij "Hele huis" van alle apparaten, meteen mee met de schuiven, de hex-code, de vaste en de eigen kleuren, zoals sinds #62 de kleurenloop en gekozen LED's (keuze van de gebruiker): bij slepen wint de laatste kleur in de wachtrij, een apparaat dat uit staat gaat één keer aan, "Opgeslagen ✓" volgt een seconde na de laatste kleur, en een scène die aan staat, staat daarna niet meer aan. De knop "Op het apparaat zetten"/"Op alle apparaten zetten" en "Nog niet op het apparaat" zijn weg, met hun teksten; alleen bij Regenboog gaat een gemengde kleur nergens heen, met de regel die dat zegt. De engine veranderde niet; slepen kost hem 3,8–5,7 % van één kern, niet meer dan LED's slepen |
| #120 | Kleurnamen (`kleur-namen`, panelvoorstel F): `ColorNames` noemt nu ook waar het telt. Bij "Huidige kleur" op Kleur staat de naam voor de hex-code ("Warm wit · #FFF4E5"), met een hoofdletter (`ColorNames.StandaloneNameOf`); hij loopt mee met slepen, is geen live region, en de code gaat eronder bij een smal venster of grote tekst. Een apparaatkaart zegt "LED-strip · Warm wit · 100%": de kleur uit de verlichting van de engine, niet uit de frames, dus hij verandert met de kleur en niet met elk frame; bij een effect zonder één kleur (Regenboog, Kleurenloop, Vuur, Per LED, een eigen effect onder zijn naam, of Komeet, Scanner en Fonkelen met meer eigen kleuren) staat de naam van het effect. Elke LED van het voorbeeld heet voor een schermlezer "LED 5, rood" (`LedAutomationPeer`: de naam wordt vastgelegd als de LED de focus krijgt of de schermlezer er voor het eerst om vraagt, en opnieuw als de focus in het voorbeeld komt of het aantal LED's verandert; daartussen blijft hij staan bij nieuwe frames, zodat WPF geen naamwijziging per LED per frame meldt), en de bolletjes van een scènekaart "Aan: oranje, fel blauw", elke naam één keer. Onder "Kleuren" kwamen Roze, Lichtroze, Lila, Mint en Babyblauw na de negen die er waren (keuze van de gebruiker, niet in het ontwerp), en Klus-wit heet Warm wit (`PlainWordsTests` houdt "Klus-wit" eruit). De engine veranderde niet |
| #121 | Structuur voor de schermlezer (`schermlezer-structuur`, testpanel 1-11-2026, Fatima en Truus): koppen met `AutomationProperties.HeadingLevel`, zodat je in Verteller met H van kop naar kop gaat: de titel van elke pagina is niveau 1 (op Apparaten het woordmerk, dat daarvoor een eigen `PageWordmark` kreeg, want een tekst in een control template ziet UI Automation alleen in zijn ruwe weergave; dat van de titelbalk is geen kop), elk blok niveau 2 (op Instellingen alle elf, op Kleur "Kleuren", "Eigen kleuren", "Licht en beweging", "Voorbeeld" en het blok van de kleurenloop, de kleuren van een effect of een eigen effect, op Apparaten "Hele huis" en "Apparaten in huis", op Scènes elke scènekaart en de instellingen van de gekozen scène), en een apparaatkaart (Apparaten en het voorbeeld op Kleur) niveau 3, net als "Vanzelf aanzetten" bij een scène. De status van OpenRGB, in dezelfde stijl als een kop, is er geen. De kopjes "Echte apparaten (OpenRGB)" en "Gesimuleerde apparaten" zijn geen kop: UI Automation toont ze niet als tekst, wel als de naam van hun groep. De lijsten van de vaste kleuren, de eigen kleuren, het voorbeeld, de apparaten op Apparaten, de kleurenloop, de kleuren van een effect en de stappen van een eigen effect hebben een naam (`ColorListEditor.ListName`). Een schakelaar is een `ToggleSwitch`: voor UI Automation een knop met het Toggle-patroon zoals eerst, maar met de klassenaam van de schakelaar van WinUI en "schakelaar" als soort, zodat Verteller "aan" of "uit" zegt in plaats van "ingedrukt"; naast het spoor staat "Aan" of "Uit" in de tekstkleur en de grootte van gewone tekst (`DecorativeText`, dus niet dubbel voorgelezen), met de ruimte van het langste woord zodat de schakelaar niet verspringt, en de focusring om beide. Een kaart op Apparaten houdt rechts ruimte voor de schakelaar met het woord (`RightPaddingConverter`). "Alles selecteren" heet voor een schermlezer "Alles selecteren, alle LED's van …" (WCAG 2.5.3). Tests op de UIA-boom: `HeadingStructureViewTests`, `ToggleSwitchTests` en de lijstnamen in `AccessibleNamesViewTests`. De engine veranderde niet |
| #122 | Snel aan de slag (`snel-aan-de-slag`, panelvoorstel I, testpanel 1-11-2026, Truus en Henk): bovenaan `docs/handleiding.md` één A4 (zo'n 500 woorden) in gewone woorden, met de knoppen en koppen zoals ze in de app heten: de app openen, alles aan en uit ("Hele huis", de schakelaars met "Aan"/"Uit", "Alles aan"/"Alles uit" in het tray-menu), een kleur kiezen bij "Kleuren" (die meteen meegaat), "Helderheid" bij "Licht en beweging", "Opgeslagen ✓", "Als de pc slaapt of vergrendeld is", "Na een herstart" met "Starten met Windows", en waar je hulp vindt ("Hoe komt een apparaat erbij?", "Opnieuw verbinden"/"Herstarten", "Logbestand openen" voor wie je helpt; geen GitHub-issues, want de repo is privé). Zonder hex-codes, bestandspaden of registersleutels. Wat bovenaan de instellingen-app over toetsenbord, schermlezer, koppen, schakelaars, kleurnamen, contrastthema, tekstgrootte en minder beweging stond, staat nu ongewijzigd onder een eigen kop "Toegankelijkheid" verderop, met de verwijzingen ernaar bijgewerkt. Alleen documentatie |
| #123 | Refactor na de review van #117–#122, zonder dat er voor de gebruiker iets verandert: de commentaren bij "Hoe komt een apparaat erbij?" zeggen dat de link naar het blok van OpenRGB op Instellingen leidt (niet meer bovenaan), een test bewaakt dat de zinnen die de naam van een andere schakelaar of kop op Instellingen citeren ("Pauzeren bij vergrendelen, slaapstand en scherm uit", "Gemiste tijden inhalen", "Starten met Windows", "Als de pc slaapt of vergrendeld is") die naam letterlijk houden, en `ontwikkelaars.md` noemt `DecorativeText` als de ene manier om decoratieve tekst te tonen; een gedeeld template voor de schakelaarrijen, de ondertitel van een scènekaart en direct naar het blok van OpenRGB scrollen staan in `docs/ideas.md` |
| #124 | Scènes van buitenaf (`scene-commandline`, panelvoorstel G, testpanel 1-11-2026, Noor): `BuurmansRgb.Engine.exe --scene "<naam>"`, `--all-on` en `--all-off` voor een Stream Deck, Home Assistant of een script. Een tweede start geeft de opdracht via hetzelfde mechanisme als `--exit` aan de draaiende engine (`SingleInstance.SendCommand`: een named event en een klein named shared memory-blok van de sessie, om de beurt, met een willekeurig id; geen poort of pipe) en wacht hooguit 10 s op het antwoord, dat zijn exitcode wordt: 0 gelukt, 1 mislukt, 2 onbekende scène, 3 engine nog niet gestart, 4 geen antwoord (bijv. een oudere engine). De engine doet wat "Scène aanzetten", "Alles aan" en "Alles uit" in het tray-menu doen, een scène hoofdletterongevoelig, met een regel in `engine.log`; een onbekende scène verandert niets. Draait er geen engine, dan wordt deze start de engine en voert hij de opdracht uit zodra de opgeslagen verlichting staat; een onbekende scène stopt hem vóór het starten (exitcode 2, regel in het log). De engine luistert met een geregistreerde wait, zonder thread, timer of polling. Handleiding: "Van buitenaf bedienen" met de exitcodes, een Stream Deck-knop en Home Assistant via `shell_command`, `ssh` en een geplande taak in de sessie van de gebruiker. Getest met `SingleInstanceTests`, `EngineCommandTests` en `TrayPresenterTests` onder een eigen naam; een echte tweede engine niet, want de signalen hangen aan de Windows-sessie en zouden de engine van de gebruiker bereiken |
| #125 | Startscènes (`startscenes`, panelvoorstel D, testpanel 1-11-2026): een nieuwe installatie begint met vijf scènes uit de `Strings.resx` van de engine (keuze van de gebruiker: alle vijf), gemaakt van wat er al is (`StartScenes`): "Alles uit" (Rustig wit, maar uit, zodat "Alles aan" daarna rustig licht geeft), "Rustig wit" (Warm wit, statisch, 40 %), "Regenboog", "Pastel" (de Kleurenloop met Lichtroze, Lila, Mint en Babyblauw) en "Gamen" (Komeet met Fel rood en Fel blauw als kleuren van het effect). Elke scène is één verlichting voor alle apparaten, zonder eigen apparaat, dus ook voor een apparaat dat later komt. De kleuren van "Kleuren" staan daarvoor in `Contracts` (`ToolboxColors`), zodat de engine dezelfde gebruikt. De engine schrijft ze bij het starten alleen als er geen `profiles.json` is (`ProfileLibrary.AddStartScenes`), en ook geen `profiles.json.broken` (een onleesbaar bestand dat het tray-menu al opzij zette); een bestand met een lege lijst is van iemand die al zijn scènes verwijderde, en een bestaande installatie met een `profiles.json` is geen nieuwe. Daarna staat `startScenesCreated` in `settings.json` (zoals `hadRealDevices` alleen als het `true` is; na het schrijven van de scènes meteen opgeslagen via de gewone opslag, die een met de hand gewijzigd bestand respecteert; op een bestaande installatie mee met de volgende opslag, zoals `autoStartChosen`), zodat ze ook na het verwijderen van alle scènes of van `profiles.json` niet terugkomen; bij terugzetten (#115) blijft de waarde van deze pc (`SettingsArchive.WithThisPc`), zodat een zip van vóór de startscènes ze niet dubbel oplevert. Een `profiles.json` die niet te schrijven is, beslist niets: de volgende start probeert het opnieuw. Net zo een `settings.json` die er wel is maar bij het starten niet te lezen (vergrendeld door een virusscanner of OneDrive, of geen JSON): dan is `startScenesCreated` onbekend, dus schrijft de engine geen scènes en slaat hij daarvoor niets op, zodat de standaardwaarden niet over het bestand van de gebruiker komen (`ISettingsStore.LoadDidNotRead`). De lege staat van Scènes zegt nu wat een scène is en noemt "Nieuwe scène" eronder; "Bewaar als scène" op Kleur bestaat nog niet, dus die noemt hij nog niet. Handleiding: "Scènes uitproberen" in Snel aan de slag, de startscènes bij Scènes, `startScenesCreated` bij `settings.json` en `profiles.json`. Eenmalig bij het starten 1,3–1,8 ms en 7 KB, los gemeten; een eigen engine niet, want de mutex en de events hangen aan de Windows-sessie |
| #126 | Uit om en Aan om (`uit-om`, testpanel 1-11-2026, Truus en Henk): "elke avond om … uit" zonder eerst een scène te bouwen. In de kaart Hele huis op Apparaten staat het blok "Uit en aan op tijd" met twee regels, "Uit om" en "Aan om", elk met een schakelaar, een tijd en de dagen (dezelfde dagknoppen als bij "Vanzelf aanzetten"); een wijziging geldt meteen (de schakelaar en een dag direct, de tijd zodra het veld de focus verliest of met Enter). Aangezet staat er 23:00 en 07:00 op elke dag. Achter de schermen zijn het gewone scènetijden (`loadTimes`) op dezelfde timer, zonder eigen timer of polling: "Uit om" zijn de tijden van de startscène "Alles uit", die de engine herkent aan `"role": "allOff"` in `profiles.json` (niet aan de naam, die met de hand te wijzigen is; een oudere `profiles.json` heeft geen rol en werkt zoals altijd). Zo staat dezelfde tijd ook bij Scènes, en een wijziging daar staat meteen bij Apparaten (één bron). Zonder die scène (verwijderd, of een installatie van vóór de startscènes) gaan de tijden naar een verborgen interne scène in een eigen lijst `"internal"` van `profiles.json`, die niet bij Scènes, in het tray-menu of bij `--scene` staat (een oudere engine leest die lijst niet); die zet alle apparaten uit met hun eigen kleur, zoals "Alles uit" in het tray-menu. Verwijder je "Alles uit" met een tijd, dan verhuizen de tijden daarheen. "Aan om" is altijd intern en doet alleen iets als alles uit staat: na "Alles uit" komen de kleuren van ervóór terug (de engine bewaart ze als "Alles uit" aangaat), na een andere manier van uitzetten gaat alles aan zoals "Alles aan"; brandt er al iets, dan blijft dat. Met "Gemiste tijden inhalen" haalt de engine ook Uit om en Aan om in, bij het starten en na het ontwaken; tijdens een spel met een eigen scène wacht Uit om tot het spel stopt, zoals een scènetijd. Het blok "Na een herstart" noemt de tijden ("uit om 23:00 (elke dag) en aan om 07:00 (werkdagen)") en zegt dat ze ingehaald worden. Nieuwe IPC: `GetWholeHouseTimesAsync` en `SetWholeHouseTimesAsync` (`WholeHouseTimes`). `docs/images/lampen.png` is vernieuwd, gerenderd met de nep-engine van de UI-tests (negen apparaten in plaats van twaalf). Getest met een nepklok (`WholeHouseTimesTests`, ook inhalen bij het starten en na slaapstand), `JsonProfileStoreTests`, view-tests voor namen, schakelaars, Tab en Enter; los gemeten in Release: `TryGetTimed` 1,7 µs en 1,1 KB per planning (zonder tijden 1,5 µs), een Uit om met Aan om 1,2 ms en 10 KB (met één keer `profiles.json` schrijven), `profiles.json` 230 B groter; een eigen engine niet, want de mutex en de events hangen aan de Windows-sessie |
| #127 | Bewaar als scène (`bewaar-als-scene`, panelvoorstel D, testpanel 1-11-2026, Lotte en Noor): op Kleur, rechts onder de eigen kleuren op de plek van "Op de strip zetten" uit het ontwerp, een gewone knop "Bewaar als scène" (de tekst koos de gebruiker) die de verlichting van alle apparaten als scène bewaart zonder naar Scènes te gaan. Hij opent dezelfde naamkaart als "+ Nieuwe scène", nu één control (`SceneNameCard`) op beide pagina's met dezelfde `ProfilesViewModel`-flow (`StartNew`, `Save`, `CancelNew`), dus ook "Overschrijven" bij een naam die al bestaat (zonder extra vraag, zoals op Scènes) en de melding "Scène '…' opgeslagen.". De engine maakt een bewaarde scène al de actieve (`ProfileLibrary.Save`), dus na het bewaren heeft zijn kaart op Scènes de witte rand (`ProfilesViewModel.ActiveName`) en is hij gekozen. De focus gaat na Enter, Escape, Opslaan of Annuleren terug naar de knop die de kaart opende (op Scènes nu ook naar "+ Nieuwe scène"; daarvoor was hij weg), en "Opslaan" en "Annuleren" staan onder het naamveld, zodat het in de smalle kolom van Kleur breed genoeg blijft. Zonder verbinding is de hele pagina grijs met de reden erover, zoals elke knop. De lege staat van Scènes noemt nu ook "Bewaar als scène" op Kleur. Handleiding: "Een kleur bewaren als scène" in Snel aan de slag, bij Kleur en Scènes en bij de afwijkingen van het ontwerp. De engine verandert niet, dus geen meting |
| #128 | Scène bewerken (`scene-bewerken`, panelvoorstel D, testpanel 1-11-2026, Noor en Sanne): bij een scène kies je op Scènes, in het blok "… aanpassen", bij de kop "Apparaten die meedoen" welke apparaten meedoen: "Alle apparaten" (standaard, ook een apparaat dat later komt) of zonder dat vinkje een vinkje per apparaat met zijn naam. Apparaten die niet meedoen, houden bij het aanzetten hun eigen verlichting, ook met het tray-menu, `--scene`, op tijd en bij een programma (`Profile.LightingOver` in `ProfileLibrary.Load`, gelezen en gezet onder de lock van `LightingController.Replace`, zodat een wijziging van een ander apparaat vlak ervoor blijft, en, als een spel de tijd vasthoudt, over wat na het spel terugkomt). In `profiles.json` heet het `onlyDevices`, een lijst van apparaat-ids (`RgbDevice.Id`, dezelfde sleutels als de verlichting per apparaat): `devices` was daar al de verlichting per apparaat. Zonder `onlyDevices` (elke oudere scène, de startscènes) doen alle apparaten mee; een oudere engine leest het bestand gewoon, zet zo'n scène op alle apparaten aan en laat `onlyDevices` bij de volgende wijziging weg. Een apparaat dat er nu niet is, blijft in de scène; een nieuw apparaat doet bij een scène met `onlyDevices` niet mee. Zonder één aangevinkt apparaat geeft de app een melding en bewaart niets; de engine weigert een lege lijst. "Alles uit" (`role: allOff`) doet altijd met alle apparaten mee, zodat Uit om en Aan om blijven werken; daar staat waarom in plaats van de vinkjes. "Overschrijven met wat nu brandt" heet nu "Bijwerken met wat nu brandt" en vraagt eerst "Scène '…' bijwerken met wat nu brandt?" in hetzelfde venster als Verwijderen (focus op Annuleren, knop "Bijwerken"); de scène houdt zijn apparaten, tijden en programma. De kaart toont bij een scène van een paar apparaten de verlichting van het eerste. Handleiding: Snel aan de slag, Scènes, de afwijkingen van het ontwerp en `profiles.json`. Gemeten: `Load` van een scène van vier apparaten 7,6–10,8 µs tegen 5,6–7,8 µs voor alle, geen timer en niets per frame; na de review (onder één lock) warm 1,9–2,8 µs en ~2,6 KB per `Load` tegen 1,8–2,2 µs en ~2,0 KB ervoor, voor alle apparaten gelijk |
| #129 | Meer programma's bij één scène (`scene-programmas`, panelvoorstel G, testpanel 1-11-2026, Jayden): bij "Vanzelf aanzetten" neemt het veld "Aanzetten als een van deze programma's start" meer exe-namen met een komma ertussen (`valorant.exe, cs2.exe, r5apex.exe`), zodat één scène Valorant, CS2 en Apex dekt. "Kies uit wat nu draait" en "Bladeren…" zetten de naam achter de namen die er al staan (niet twee keer). Elke naam gaat zoals een programma nu al ging (`ProgramNames.Normalize`: `.exe` erbij, van een pad alleen de bestandsnaam, geen snelkoppeling of script); lege plekken en dezelfde naam nog eens (ook in andere letters of zonder `.exe`) tellen niet; hooguit 20 per scène (`ProfileAutomation.MaxPrograms`); de melding (live region) noemt bij meer namen de foute ("'game?.exe' is geen naam van een programma."). "Alleen als het op de voorgrond staat" is één vinkje voor alle namen van de scène. In de engine maakt `ProgramWatcher` per naam een regel, dus elke naam telt als een programma op zich: twee programma's van één scène stapelen zoals twee van verschillende scènes (de verlichting van daarvoor komt terug als het laatste stopt), Uit om en een tijd wachten tot het laatste stopt (`HoldUntilProgramsStop`), en een scène van een paar apparaten (`onlyDevices`) gaat zo aan als altijd. Noemen twee scènes dezelfde naam, dan wint de eerste op alfabet, zoals eerst. In `profiles.json` blijft één naam `program`, zodat een oudere engine hem leest; meer staan als lijst in `programs`, zonder `program`; een bestand met allebei telt allebei. De kaart zegt "Bij valorant.exe en nog 2" (op de voorgrond: "… en nog 2, op de voorgrond"). Het tray-menu toont geen programma's en bleef gelijk. Handleiding: Scènes (Vanzelf aanzetten, Meer programma's bij één scène, Alleen op de voorgrond), de afwijkingen van het ontwerp en `profiles.json`; Snel aan de slag niet (voor beginners hoort daar geen programma bij). Gemeten: één ronde van `ProgramWatcher` met de echte proceslijst 42–66 µs met 1, 3 of 20 namen tegen 43–87 µs op de basis, 88 bytes (264 met een programma dat draait) per ronde, gelijk aan de basis; geen timer, polling of luisteraar erbij. Schermafbeeldingen niet vernieuwd: de Windows-sessie was losgekoppeld |
| #130 | Scènes delen (`scene-delen`, panelvoorstel D, testpanel 1-11-2026, Sanne en Jayden): een scène of eigen effect exporteren en importeren als bestand (`<naam>.brgb.json`) en als korte code om te plakken (`brgb1:` en de JSON, met Brotli ingepakt als base64url; een scène met een eigen effect en per-LED-kleuren is een paar honderd tekens). Bij een gekozen scène op Scènes "Exporteren…" en "Code kopiëren", onder "+ Nieuwe scène" "Importeren…" en "Code plakken" met een regel uitleg; op Kleur hetzelfde in het paneel Eigen effect en als link onder "+ Eigen effect maken". Gewone werkwoorden, namen voor de schermlezer ("Scène exporteren…"), de uitkomst in de statusregel (live region), contrastthema en tekstgrootte zoals de rest; de dialogen van Windows zonder vaste map. Wat meegaat: de naam (`/`, `\` en `:` worden `-`), de verlichting per apparaat met per-LED-kleuren, `onlyDevices` en de eigen effecten die de scène toont; niet de tijden, programma's, "Alleen op de voorgrond" en de rol (een geïmporteerde scène wordt nooit "Uit om"). De engine maakt en leest de JSON (`SharedFileReader`, `SharedFileWriter`, `SceneSharing` in `Engine/Sharing`; `IEngineApi.ExportSceneAsync`, `ExportCustomEffectAsync`, `ImportSharedAsync`), de app doet alleen het bestand en het klembord (`IClipboard`); de grenzen en de code staan in Contracts (`SharedFiles`, `ShareCode`). Even streng als terugzetten (#115): hooguit 2 MB, een code hooguit 1 MB tekens vóór het uitpakken en uitgepakt in stukken tot 2 MB (zip bomb), geldige JSON met `version` 1 en `kind` (een nieuwere versie zegt dat apart), geen onbekend veld of dubbele naam, geen naam als een pad, namen, kleuren en getallen zoals de app ze maakt, hooguit 64 apparaten en 32 eigen effecten; iets fout voegt niets toe. Apparaten: eerst dezelfde id, dan hetzelfde type en dezelfde naam, twee gelijke op volgorde; wat er niet is, valt weg en staat in de melding ("Wat niet paste: …", en apparaten zonder naam worden geteld: "… en 1 apparaat zonder naam"); een scène van een paar apparaten waarvan er hier geen is, komt er niet bij. Niets wordt overschreven: een naam die er al is krijgt " (2)"; een eigen effect met dezelfde naam en stappen wordt hergebruikt, een ander krijgt ook een nummer, en zijn er te veel eigen effecten dan komt er niets bij. De geïmporteerde scène is daarna gekozen, maar staat niet aan. Handleiding: Snel aan de slag (één zin), Scènes ("Scènes en eigen effecten delen"), Kleur (Eigen effecten) en de afwijkingen van het ontwerp. Gemeten (los, alleen bij een klik, geen timer of polling): exporteren 29–117 µs, lezen 37–182 µs, importeren ~2,4 ms. Schermafbeeldingen niet vernieuwd: de Windows-sessie was losgekoppeld |
| #131 | Refactor na de review van #124–#130, zonder dat er voor de gebruiker iets verandert: de regels van het deelformaat (versie, soorten, apparaattypes en de controle van een apparaatnaam) staan in `SharedFormat`, dat `SharedFileWriter` en `SharedFileReader` allebei gebruiken; `ProfileLibrary` sorteert de scènes, controleert een scènenaam en maakt het interne "Alles uit" elk op één plek; `ProfileLibrary.GetLighting`, die alleen tests nog aanriepen, is weg en de tests van de programma's houden een scène vast met een gedeelde helper; `LoadTime.WriteAt` schrijft een tijd als "HH:mm" voor de app en `profiles.json`, en `DayOption` vinkt de dagen aan en leest ze uit voor beide tijdrijen; `UiText.ForCount` kiest de tekst voor één of meer bij het aantal LED's, de apparaten die er niet zijn, de apparaten zonder naam en de extra tijden van Hele huis; de handleiding en de rij van #129 zeggen "programma's" waar een scène er meer kan hebben. De engine-stappen veranderen het gedrag tijdens het draaien niet, dus een meting was niet nodig; zes oudere plekken die ook `UiText.ForCount` kunnen gebruiken, de "en nog"-teksten gelijktrekken en de regel voor `onlyDevices` als één invariant staan in `docs/ideas.md` |
| #132 | Eén linkstijl (`linkstijl`, open punt 3 van het testpanel 1-11-2026, voorstel van Fatima, 9 tegen 1): elke link is een `LinkButton` (een `Button` die voor UI Automation een `Hyperlink` is met het Invoke-patroon, zodat Verteller "link" zegt) met zijn stijl uit `Themes/Controls.xaml`, op alle pagina's altijd onderstreept (een `TextDecoration` zonder eigen pen, dus in de kleur van de tekst: in een contrastthema `HotTrack` en onder de muis `Highlight`), met de focusring van de app; een link die niets doet is grijs zonder streep, een lange link loopt om. De naam van een zone en "Alles selecteren" in het voorbeeld waren een `Hyperlink` met de streep van WPF en zijn nu ook zo'n link; de eigen stijl voor `Hyperlink` en de rand die alleen in een contrastthema onder de muis een streep gaf, zijn weg. Er was geen actie die pas onder de muis verscheen; `LinkStyleTests` bewaakt dat zo'n trigger niet terugkomt. Knipperen en Tellen staan in de kop van een zone op een vaste plek (een `Grid` met Tellen en dan Knipperen rechts, onder Knipperen van het apparaat); een zone met Tellen maar zonder Knipperen houdt diens plek vrij (`ZonePreviewViewModel.KeepsFlashPlace`). `design/DESIGN.md` § 4 legt de link, de gewone knop, de stepper, de kop van een zone en "altijd zichtbaar" vast, en verwijst bij de Statusregel naar knop en link. Tests: `LinkStyleTests`, `LedPreviewPanelViewTests`, `LampsPageViewTests`, `StatusLineViewTests`, `DevicePreviewViewModelTests`, `ContrastThemeStyleTests`. De engine veranderde niet |
| #133 | Kleur in lagen, ontwerp (`kleur-lagen-schets`, testpanel 1-11-2026, voorstel E, 10 van de 10): **alleen ontwerp, geen code**; het bouwen volgt in nacht 6 na goedkeuring. `design/DESIGN.md` § 9 beschrijft de pagina Kleur in lagen (`kleur-lagen`): bovenaan alleen welk apparaat, het effect, wat bij het effect hoort, helderheid en snelheid en "Bewaar als scène"; eronder "Per apparaat" met een chiprij om naar één apparaat te springen en de apparaatkaarten, dicht tot je ze openklapt voor zones, LED's, lengtes, Knipperen en Tellen (een `Expander` met het patroon ExpandCollapse, zodat Verteller "uitgevouwen" en "samengevouwen" zegt); bij één gekozen apparaat staat zijn kaart open. De pagina staat in de volgorde van het effect (`kleur-volgorde`): eerst het effect (tegels), dan de kleur, een lijst met kleuren of bij Regenboog niets. Het hoofdstuk noemt per onderdeel het component uit § 4 of wat nieuw is (effecttegel, apparaat-chip, apparaatkaart), de Tab-volgorde en toetsen, wat een schermlezer hoort, het contrastthema, de tekstgrootte 200 %, minder beweging, de lege staat, wat de pagina onthoudt bij een andere pagina en de koppeling met scènes, met tien ontwerpvragen, die de gebruiker op 19-11-2026 besliste volgens de aanbevelingen (§ 9.9 "Besluiten voor nacht 6"). De mock `design/screens/KleurLagen.dc.html` toont "Hele huis" met alle kaarten dicht, één apparaat open en de tekst op 200 %, met de onderstreepte link van #132. `docs/ideas.md` verwijst bij de ideeën naar § 9 (ze blijven staan tot ze gebouwd zijn); de handleiding noemt het ontwerp bij de afwijkingen. De app en de engine veranderden niet |
| #134 | Refactor na de review van #132–#133, zonder dat er voor de gebruiker iets verandert: `docs/ontwikkelaars.md` zegt niet meer dat een link pas onder de muis een streep krijgt (sinds #132 altijd onderstreept in de kleur van de tekst) en noemt de volledige naam van "Alles selecteren"; in de mock van Kleur in lagen is de zonelink één tekst "Kanaal 1 · 60 LED's" zoals in de app, en heet het effectblok kaart 4. Alleen documentatie, dus geen meting |
| #135 | Kleur in lagen, de lagen (`kleur-lagen`, testpanel 1-11-2026, voorstel E, de besluiten van 19-11 in § 9.9 van `design/DESIGN.md`): de pagina heet "Kleur" (besluit 8). Onder "Licht en beweging" staat "Per apparaat" (kop niveau 2) met "Alles openklappen" en "Alles dichtklappen" (links, naar "Alle apparaten openklappen/dichtklappen" voor een schermlezer) en een chiprij "Naar een apparaat" (`DeviceChipRow`: een werkbalk met één Tab-stop, ← en → rond, Home en End; een chip klapt de kaart open, zet hem bovenaan in beeld en de focus op zijn kop, besluit 4 en 9). Bij "Hele huis" met twee of meer apparaten is elk apparaat een `DeviceCard : Expander` (template in `Themes/Controls.xaml`, part `HeaderSite`): dicht pijltje, icoon, naam, het aantal LED's (`DeviceItem.LedLineOf`), een kleine strip in de echte kleuren (`SmallLedStrip`) en Knipperen (besluit 5); open de uitleg hoe je LED's kiest en de inhoud van het voorbeeld van nu. Enter, Spatie, → en ← klappen, Verteller hoort "uitgevouwen"/"samengevouwen" (`ExpanderAutomationPeer`), zonder animatie. "Hele huis" begint dicht (besluit 7); open of dicht onthoudt `PreviewViewModel` per apparaat-id tot de app sluit (besluit 3). Dichtklappen stopt de eigen telling, laat de gekozen LED's van die kaart los en stuurt een lengte die nog wacht (besluit 6). Eén gekozen apparaat of een huis met één apparaat houdt de kaart van nu, altijd open (`DeviceCardTemplateSelector`). Verdwijnt een apparaat met de focus in zijn kaart, dan gaat de focus naar de volgende kop. `HeaderPanel.StackedAsideAlignment` zet bij 200 % de strip en Knipperen rechts onder de naam. De volgorde van het effect (§ 9.2, de effecttegels) volgt in `kleur-volgorde`. Gemeten (Release, nep-engine, negen apparaten, regenboog): dicht 1,9–2,2 % van één kern tegen 5,8–7,0 % op main, alles open 7,1–7,9 %; geheugen dicht gelijk, open ~5 MB private meer. Tests: `PreviewViewModelCardsTests`, `DeviceCardsViewTests`, `HeaderPanelTests`. De engine en de IPC veranderden niet |
| #136 | Kleur in de volgorde van het effect (`kleur-volgorde`, testpanel 1-11-2026, voorstel E, gebruikerstest 28-10 B7, de besluiten van 19-11 in § 9.9 van `design/DESIGN.md`): Kleur gaat van boven naar beneden zoals je het licht instelt (§ 9.1 en 9.2). Eerst de kaart **Effect** met een tegel per effect (besluit 1): `EffectTile : RadioButton` met een eigen automation peer, in een `EffectTileGroup` (groep "Effect", één Tab-stop op de gekozen tegel, ←→↑↓ kiezen meteen en gaan rond, Home en End; Verteller "Regenboog, keuzerondje, geselecteerd, 3 van 11" met de zin van het effect als hulptekst), gekozen met een rand van 3 px en een ✓, in een contrastthema de markeerkleur, bij 200 % breder en over meer rijen. De tegel **Eigen effect** kiest het laatst gebruikte eigen effect; zonder eigen effecten kiest hij niets, ook niet met Spatie of `Select()`, en toont kaart 4 alleen "+ Eigen effect maken" (besluit 10). **Importeren…** en **Code plakken** staan altijd onder de tegels. Daaronder kaart 4 met wat bij het effect hoort (`MainViewModel.ColorCard`): Kleur, Kleuren van de loop, Kleuren van het effect, Jouw effect (keuzelijst "Welk eigen effect?" en de editor), Kleur voor de LED's (met gekozen LED's bij elk effect; bij Per LED zonder LED's "Naar de apparaten"), of bij Regenboog alleen "Geen kleur nodig" met één zin; het mengpaneel staat er altijd waar iets te mengen is (besluit 2). Dan **Helderheid en snelheid** (was "Licht en beweging", zonder het effect), **Bewaar als scène** en "Per apparaat". Selectie opheffen en een eigen effect verwijderen geven de focus aan de gekozen tegel. De hints van de kleurenloop en de kleuren van een effect zeggen nu "meng hieronder" (§ 9.8); de zin onder de hex-code bij Regenboog is weg. De Tab-test van § 9.8 (Tab vanaf Bewaar als scène naar Knipperen van de ene kaart) is terug. Gemeten (Release, negen apparaten, de nep-engine meldt Statisch, het voorbeeld loopt in regenboogbeelden): alle kaarten dicht 2,2–2,6 % van één kern tegen 2,3–2,6 % vóór, alles open 7,4–7,7 % tegen 7,1–9,4 %, allocaties gelijk; geheugen dicht gelijk, open ~5 MB private minder. Tests: `EffectTilesViewModelTests`, `MainViewModelColorCardTests`, `EffectTilesViewTests`, en bijgewerkt `EffectDescriptionViewTests`, `CustomEffectViewTests`, `HeadingStructureViewTests`, `DeviceCardsViewTests`. De engine en de IPC veranderden niet |
| #137 | Refactor na de review van #135–#136, zonder dat er voor de gebruiker iets verandert: `RovingFocus.TargetOf` neemt het gedeelde begin van de pijltjesafhandeling van `DeviceChipRow` en `EffectTileGroup` over; de focussleutels van kaart en chip staan als `CardFocusKey`/`ChipFocusKey` in `DevicePreviewViewModel`; `TestEffects` heeft de effecten van de engine en Disco voor de tests; `LightingColumnWidth` heet `ValueColumnWidth`; de comments over de verdwenen regel onder de gemengde kleur zijn bijgewerkt. Twee ideeën staan in `docs/ideas.md` (één enum voor wat de kleurkiezer kleurt, en of `ColorPicker.IsUnused` weg kan). Het gedrag en het tekenen veranderden niet, dus geen meting |
| #138 | Overgang naar een scène (`scene-overgang`, testpanel, Noor): een zachte overgang (crossfade) van de kleuren van dat moment naar een scène, en bij "Alles aan" en "Alles uit" (tray-menu, sneltoetsen, **Hele huis**, `--all-on`/`--all-off`, "Uit om" en "Aan om"), 0–2 s, standaard 0,5 s; tijdgebaseerd in de engine, 0 bytes per frame, bij een statisch effect alleen een render-loop zolang de overgang loopt. Een wissel tijdens een overgang begint bij de kleuren van dat moment; slaapstand, vergrendelen, scherm uit, pauzeren, afsluiten en OpenRGB dat wegvalt wachten er niet op. Te kiezen bij Instellingen onder Effecten ("Overgang naar een scène": Direct, Kort, Normaal, Rustig, Langzaam), bewaard als `sceneFade` in `settings.json` (optioneel, begrensd); de zip van "Instellingen bewaren…" neemt het mee, een gedeelde scène niet. "Minder beweging" van Windows laat de overgang zoals gekozen (licht in de kamer, geen beweging op het scherm) |
| #139 | Laag boven het effect (`toetsenbord-laag`, testpanel, Jayden): een vaste kleur op gekozen toetsen of LED's boven op het effect, bijv. WASD rood over Regenboog, bij elk apparaattype. In de Per-LED-editor op Kleur onder "Waar komt de kleur?" twee ronde keuzeknoppen, **Per LED** (zoals eerst) en **Als laag boven het effect**, en de knop **Laag weghalen** (voor de gekozen LED's; met Ctrl+A de hele laag), grijs met tooltip zolang er niets weg te halen is; een LED met een laagkleur opent op de laag, Verloop vullen werkt ook in de laag. In de engine een masker per apparaat in `DeviceOutput` (`ShowOverlay`, alleen opnieuw gemaakt bij een andere laag; `LedOverlayStore`) na het effect en vóór de helderheid en de overgang, onder Tellen en Knipperen; uit is uit, ook de laag; LED's voorbij het eind van een kortere zone slaat hij over. Een apparaat waarvan alleen de laag verandert, gaat mee in de overgang naar een scène (`ChangedLocked`). Bewaard als `overlay` in `settings.json` en `profiles.json` (optioneel: een ouder bestand laadt zonder laag, een oudere engine slaat het over; een kleur die niet te lezen is toont het effect, na 4096 LED's valt de rest weg), dus ook bij Bewaar als scène, Bijwerken met wat nu brandt, een scène van een paar apparaten en in de zip van Instellingen bewaren…; per apparaat in een gedeelde scène, alleen met een laag, zodat een scène zonder laag hetzelfde bestand blijft. De lezer van gedeelde scènes slaat nu een onbekend veld over (van een nieuwere versie) in plaats van het bestand te weigeren. Een gedeelde scène mét laag is `version` 2 (`SharedFormat.MinVersion` 1 tot `Version` 2), zodat een versie van vóór deze PR "nieuwere versie" zegt in plaats van "klopt niet"; zonder laag en een eigen effect blijven `version` 1, als bestand en als code. IPC: `GetOverlayAsync` en `SetOverlayAsync`. `design/DESIGN.md` § 9.10. Gemeten (Release, testproces, 104 LED's, Regenboog): vóór 1,23–1,48 µs per frame, na zonder laag 1,25–1,66 µs, met een laag op 4 LED's 1,25–1,38 µs en op 104 LED's 1,49–1,92 µs, 0 bytes per frame |
| #140 | Losse LED's kiezen en letters op de toetsen (`ctrl-klik-selectie`, testpanel, Jayden): in de Per-LED-editor zet **Ctrl+klik** een losse LED bij de gekozen LED's of haalt hem eruit (Ctrl+Shift+klik een reeks erbij), met het toetsenbord **Ctrl+Spatie**; Ctrl+pijltjes, Ctrl+Home en Ctrl+End gaan alleen met de focus. De keuze is een verzameling losse LED's (`LedSet`); de laatste eruit is Selectie opheffen. Een kleur, Verloop vullen (in gelijke stappen over de gekozen LED's) en de laag gaan alleen naar de gekozen LED's: naar de engine gaat per aaneengesloten stuk gekozen LED's een eigen `SetLedColorsAsync` of `SetOverlayAsync` (samen één plek in de wachtrij van de app, zodat slepen in het mengpaneel alleen de laatste kleur stuurt), dus de LED's ertussen gaan niet mee en houden wat een scène ze intussen gaf. Met gaten zegt de regel boven het mengpaneel "4 LED's van …". Een schermlezer hoort of een LED geselecteerd is (`SelectionItemPattern`, met `AddToSelection` en `RemoveFromSelection`; de zone is een lijst met `SelectionPattern` die meer LED's tegelijk kan kiezen). Op een toetsenbord met toetsnamen staat op elke toets een korte tekst (`KeyCapText`: "W", "F5", "7", en uit `Strings.resx` "Esc", "Shift", "↑"; de spatiebalk niets), zwart of wit naar de kleur van de toets in dat beeld (minstens 4,5:1), in een contrastthema `WindowText` met een rand in `Window` (tokens `KeyCapBrush`, `KeyCapHaloBrush` en `KeyCapSize`, die meegroeit met de tekstgrootte); een tekst die niet op zijn toets past valt weg. Per toets één bevroren tekening (`KeyCapDrawings`), geen tekst opmaken per beeld. Een toetsenbord met letters is tot 1,5 keer zo groot (toetsen van 21 px, 642 px breed: past in het kleinste venster ook bij 225 %), groeit met grotere tekst mee zover de pagina ruimte heeft en is nooit breder dan zonder letters. `design/DESIGN.md` § 9.11. De engine verandert niet. Gemeten (Release, testproces, `OnRender` van 104 toetsen): vóór 13,4–32,6 µs en 18.352 B per beeld, na 22,2–33,1 µs en 31.864 B (de extra bytes zijn de opnames van WPF zelf; de view maakt per beeld niets aan) |
| #141 | Refactor na de review van #138–#140, zonder dat er voor de gebruiker iets verandert: `LedColorLists.Same` doet de vergelijking van per-LED-kleuren en laag (met dezelfde grenzen als eerst); `LedRangeLocked` controleert het bereik van `SetLedColors` en `SetOverlay` op één plek, en `SetLedColors` weigert een lijst `null` met een `ArgumentNullException`, zoals `SetOverlay`; de tests delen hun hulpen (`Overlays`, `ChangeDevicesAsync`, `Wcag.ContrastRatio`, `ClickLed`) en een test bewaakt dat `KeyCapDesignSize` gelijk blijft aan het token; de docs en comments kloppen weer na de drie taken. Drie ideeën staan in `docs/ideas.md` (de sprong naar "Als laag boven het effect" bij een volgende LED, de grenzen van de twee `SameAs` gelijktrekken, en één helper voor de 0-bytes-per-frame-tests). Het gedrag en het tekenen veranderden niet, dus geen meting |
| #143 | G HUB en Gigabyte Control Center herkennen (`rgb-software-herkennen`, thuistest 24-11-2026, F1): `OtherRgbSoftwareList` kent Logitech G HUB (id `ghub`, `lghub_agent.exe` en `lghub_system_tray.exe`; niet de updater of `logi_lamparray_service`, die ook draaien als G HUB dicht is) en `GCC.exe` bij "Gigabyte Control Center / RGB Fusion" (de oude id `rgbfusion` blijft, zodat "Niet meer melden" blijft werken; `RGBFusion.exe` blijft een gok). Een programma dat als administrator draait, vindt de check ook: hij leest alleen naam en sessie uit `Process.GetProcesses()` en opent geen proces (`SystemProcessSnapshotTests` met `csrss`). Uitleg over afsluiten en autostart in `installatie.md` |
| #144 | Verversen terwijl OpenRGB lang zoekt (`verversen-time-out`, thuistest 24-11-2026, F2): een herlaadactie na een gewijzigde lijst wachtte 5 s en verbrak dan de verbinding ("Lost the connection", opnieuw na 5 s), ook als OpenRGB die nog openhield en alleen langer zocht (met G HUB en Gigabyte Control Center open). Nu houdt `OpenRgbDeviceProvider` de time-outs zelf bij op zijn `TimeProvider`: laden bij verbinden 5 s (`LoadTimeout`), herladen tot 30 s (`ReloadTimeout`) zolang de verbinding openstaat; een verbinding die sluit (de watcher) stopt het wachten meteen en geeft wel "Lost the connection". Komt er in 30 s geen lijst, dan meteen een nieuwe verbinding. `OpenRgbNetConnection` laat een leesactie waar niemand op wacht doorlopen en zet de volgende erachter, zodat de antwoorden van OpenRGB.NET (per commando op volgorde) bij hun vraag blijven. Verversen geeft nu een `RescanOutcome` (Rescanned, Unreachable, ListNotLoaded); IPC: `RescanDevicesWithOutcomeAsync`, `RescanDevicesAsync` blijft voor een oudere app (ListNotLoaded telt als bereikt) en een nieuwere app valt bij een oudere engine terug op die oude (`EngineRpc.IsUnknownToEngine`). De app zegt "OpenRGB heeft gezocht, maar gaf zijn apparaten niet op tijd door." en noemt de andere RGB-software die draait. Dat de G733 wegviel terwijl G HUB draaide, ligt bij OpenRGB en G HUB (`installatie.md`, `hardware.md`). Gemeten (Release, provider tegen de nep-OpenRGB-server, 104 LED's): per frame 17,8–18,4 µs tegen 17,9–18,3 µs, 0 bytes; herladen 0,445–0,485 ms tegen 0,444–0,456 ms en ~0,5 KB meer |
| #145 | Zonenamen met `_` voor de schermlezer (`zone-namen-schermlezer`, thuistest 24-11-2026, F3): Verteller zei bij een moederbord met de zones `ARGB_V2_1` en `LED_C` "ARGBV2_1" en "LEDC", omdat de peer van een WPF-knop met een tekst als inhoud de eerste `_` als toegangstoets uit zijn naam haalt, ook uit een eigen `AutomationProperties.Name`. Knipperen, Tellen, − en + en Toepassen van een zone en Knipperen van een apparaat zijn nu een `LiteralNameButton` of `LiteralNameRepeatButton` (zelfde stijlen, de peer geeft de eigen naam zoals hij is), en "Uitleg" en "Niet meer melden" van de statusregel, met de naam van andere RGB-software, een `LiteralNameToggleButton` en `LiteralNameButton`; `LinkButton` ("Alles selecteren") en `EffectTile` (een eigen effect) doen hetzelfde. Geen template van het thema herkent nog toegangstoetsen (`RecognizesAccessKey`; de app heeft er geen), zodat een tekst met `_` op een knop of vinkje ook zichtbaar zijn `_` houdt. `UnderscoreNamesViewTests` bewaakt de pagina's met namen met `_` (apparaat, zone, LED, scène, eigen effect, programma). Alleen de app verandert, de engine niet: geen meting |
| #146 | Refactor na de review van #143–#145, zonder dat er voor de gebruiker iets verandert: de tests van de provider delen `ServerStatusRecorder`; de tweede time-out van `OpenRgbNetConnector` heet `handshakeTimeout` (alleen het wachten op de protocolversie; de lijst valt onder `LoadTimeout`/`ReloadTimeout`); `ReloadDevicesAsync` maakt "OpenRGB closed the connection" op één plek. Het idee voor de XAML-controle in `docs/ideas.md` noemt nu ook de knoppen van de statusregel. Het gedrag en de render-loop veranderden niet, dus geen meting |
| #147 | Zone herkennen op `Key` (`zone-herkennen-op-key`, refactorplan 26-11-2026, taak 1), zonder dat er voor de gebruiker iets verandert: een telling van de LED's van een zone (`ZoneCount`) herkent de zone na een nieuwe apparatenlijst op `RgbZone.Key` (`Id` of `Name`), zoals `ZoneCounter` en `ZoneLengthKeeper` al deden; `ZoneName` blijft alleen de getoonde naam en herkent de zone niet meer. Op de simulator, waar `Id` en `Name` verschillen, bleef de telling eerst bij een andere naam weg en bleef ze bij een gelijke naam met een ander id. Nieuw: `LightingController.FindDevice(id)` (zonder de lijst van `Devices` te bouwen), `RgbDevice.TryGetZone`, `RgbZone.RangeOf` (zonder array voor alle zones) en `DeviceErrors.NotResizable`. Het render-pad veranderde niet (alleen start, flits en een nieuwe lijst), dus geen meting |
| #148 | Alles aan of uit op één plek (`alles-aan-uit-een-plek`, refactorplan 26-11-2026, taak 2), zonder dat er voor de gebruiker iets verandert: `LightingController.SetAllOn(on)` zet alle apparaten met een fade aan of uit, en `EngineApi` (zonder `deviceId`), `TrayPresenter` en `ProfileLibrary` (Uit om) roepen die aan; `With { On =` staat nog alleen in `SetAllOn`, `LightingState`, `StartScenes` en het pad per apparaat van `EngineApi.SetOnAsync` (zonder fade). Per apparaat blijft `SetOnAsync` zonder fade. In `TrayPresenter` vangen `TryLoadScene` en `TryReadScenes` de fouten van het laden en lezen van scènes op één plek af (menu, command-line). Het render-pad veranderde niet (alleen een aanroep bij een klik of tijdschema), dus geen meting |
| #149 | Testen zonder wachttijd (`testen-zonder-wachttijd`, refactorplan 26-11-2026, taak 3), alleen tests: `Eventually.StableAsync` (wacht tot een teller stilvalt) vervangt de vaste 300 ms in `SettingsFileWatcherTests`; `ZoneLengthKeeperTests` wacht tot de thread van de resize op de lock staat in plaats van 200 ms; zes pauzes met `Assert.False(task.IsCompleted)` hebben een commentaar dat ze alleen ten onrechte groen kunnen blijven; `UseCulture` (regio) en `UseUICulture` (taal) in `tests/Shared` vervangen vier try/finally-blokken en `StartScenesTests` zet de static `Strings.Culture` niet meer. Productiecode ongewijzigd, dus geen meting |
| #150 | Eén manier om JSON-bestanden te lezen (`json-bestanden-delen`, refactorplan 26-11-2026, taak 4), zonder dat er voor de gebruiker iets verandert en zonder verandering in het JSON-formaat: `FileErrors.IsAccessError` vervangt `JsonFile.IsAccessError` (ook in `LightingSettingsSaver`; `AutoStartSwitch` houdt de eigen variant voor het register); `JsonFile.ReadOrMoveAside<T>` leest voor `JsonProfileStore` en `JsonCustomEffectStore`, en `JsonFile.MoveAside` zet voor alle drie de stores (ook `JsonSettingsStore`, dat zelf leest) een kapot bestand opzij naar `.broken`; `DeviceMapJsonConverter<T>` is de basis van `ZoneLengthsJsonConverter` en `LedColorZoneLengthsJsonConverter` (één log-prefix, "Settings file:"); `Program.cs` maakt de profile-store één keer aan. Nieuwe tests: de drie bestanden komen byte voor byte gelijk terug, en `JsonProfileStore.Exists` telt `.broken` mee. Het render-pad veranderde niet (alleen laden en opslaan van bestanden), dus geen meting |
| #151 | Effecten opschonen (`effecten-opschonen`, refactorplan 26-11-2026, taak 5), zonder dat er voor de gebruiker iets verandert: de snelheid van Regenboog, Golf, Kleurenloop, Komeet, Scanner, Fonkelen en Vuur is een `const` (`RoundsPerSecond`, `WavesPerSecond`, `LoopsPerSecond`, `ScansPerSecond`, `TwinklesPerSecond`, `FlickersPerSecond`) in plaats van een parameter die alleen de tests meegaven; de takken voor een negatieve snelheid, `EffectMath.FiniteSpeed` en hun tests zijn weg. De constructors met één kleur van Komeet, Scanner, Fonkelen en `BreathingEffect(color, period)` zijn weg (de tests geven `[color]` mee). `EffectMath.CopyColors` kopieert de lijst van een effect; Regenboog en Golf kregen één private `ColorAt` voor de twee bijna gelijke `Render`-lussen; die van Kleurenloop is ongewijzigd; `EffectStep` en `ServerState` staan in een eigen bestand; `DisplayNames.Normalize(name, maxLength)` vervangt `ProfileNames.Normalize` en `CustomEffects.NormalizeName`; `CustomColors.MaxColors` is `ColorLoop.MaxColors` en `CustomEffects.MaxIdSuffixLength` heet nu de 32 van `IsCustom`. Frametijd en 0 bytes per frame gemeten (zie "Metingen" in `docs/ontwikkelaars.md`): de frametijd is gelijk of lager, Kleurenloop zonder plekken meet 2,38 → 2,47 µs (de code is gelijk aan vóór de taak, dus dat verschil is ruis; zes rondes om en om) |
| #152 | Effecteigenschappen op één plek (`effect-eigenschappen`, refactorplan 26-11-2026, taak 6), zonder dat er voor de gebruiker iets verandert: de tabel `EffectTraits` in `Contracts` zegt per effect-id of het beweegt (`IsAnimated`), de kleur van het apparaat toont (`UsesDeviceColor`), een eigen kleurenlijst neemt (`TakesColorList`), welke kleuren het zonder lijst heeft (`DefaultColors`, `null` is de kleur van het apparaat) en of het een richting kan hebben (`Direction`: `Never`, `Always` of `WhenSpread`), met een rij `Custom` voor een eigen effect en `Unknown` voor een id die de app niet kent. `EffectIds.IsAnimated`, `EffectIds.UsesDeviceColor`, `EffectColors.Takes`, `EffectColors.Default` en `EffectDirection.Applies` houden naam en signatuur (een oudere app blijft met een nieuwere engine werken en andersom) en zoeken hun antwoord op in de tabel; de foutmelding van `LightingTable` over eigen kleuren en `SceneLook` gebruiken de tabel ook. Nieuwe tests leggen per oude methode de uitkomst voor elk effect, een eigen effect en onbekende id's vast (`EffectLookupsTests`, `SceneLookTests`), en `EffectCatalogTests` eist dat elk effect van de catalogus een rij heeft. Raakt de render-loop niet (de opzoekingen gebeuren bij het kiezen en controleren van een effect, niet per frame), dus geen meting |
| #153 | Testhulpen delen (`testhulpen-delen`, refactorplan 26-11-2026, taak 7), alleen tests: `TempDirectory` en `RepoFiles` staan in `tests/Shared` en worden overal gebruikt (vijf plekken met een eigen tijdelijke map en `InstallerScriptTests`), `LightingSettingsSaverTests` en `CoalescingCallQueueTests` wachten met `Eventually.TrueAsync`; `TestDevices` (UI.Tests) en `TestBoards` (Engine.Tests) vervangen de losse apparaatbouwers; `FakeHighContrast`, `FakeAnimationEffects`, `FakeTextScale` en de fakes van `EngineRestarterTests` staan in een eigen bestand, `CountingMeter` en `TriggerAtStart` zijn `FakeProcessMeter` en `RecordingTrigger` geworden; `PreviewViewModelCardsTests`, `OpenRgbDeviceProvider*Tests`, `DevicePreviewViewModelKeyboardTests` en `LedEditorViewModelLayerTests` heten naar de klasse die ze testen en drie testmethoden hebben een underscorenaam. Het aantal tests bleef 5459 (+ 1 overgeslagen). Raakt de render-loop niet: alleen testcode |
| #154 | Nep-engine delen (`nep-engine-delen`, refactorplan 26-11-2026, taak 8), alleen tests: er is nog één `FakeEngineApi`, in het nieuwe hulpproject `tests/BuurmansRgb.Contracts.Testing` en verdeeld in partials per deel van `IEngineApi`; de RPC-tests (`EngineRpcTests`) gebruiken hem ook, met hun vaste antwoorden als properties (`RescanOutcome`, `ExportedShare`, `NewCustomEffectId`, …) en hun controles via `Calls`. `FakeEngineConnector` en `FakeEngineConnection` staan in eigen bestanden; `PageViews.ConnectAsync` en de verbindcode van 25 `MainViewModel*Tests`-klassen zijn `ConnectedViewModel.CreateAsync(arrange, …)` geworden, en vier lijsten effecten die vaak terugkomen staan in `TestEffects`. Het aantal tests bleef 5459 (+ 1 overgeslagen). Raakt de render-loop niet: alleen testcode |
| #155 | Contracts zonder infrastructuur (`contracts-zonder-infrastructuur`, refactorplan 26-11-2026, taak 9), zonder dat er voor de gebruiker iets verandert: `SingleInstance`, `FileLog`, `ProcessImageName`, `ShellLauncher` en `DataFolder` staan in het nieuwe project `BuurmansRgb.Platform` (namespace `BuurmansRgb.Platform`, met eigen tests in `BuurmansRgb.Platform.Tests`), dat engine en app allebei gebruiken; `Contracts` is alleen nog het contract tussen die twee en heeft geen `AllowUnsafeBlocks` meer. `SingleInstance` houdt de mutex en de signalen `Activate` en `Exit`; het gedeelde geheugen en het signaal voor opdrachten van een tweede start staan in `CommandMailbox` (`CommandMailbox.Send` in plaats van `SingleInstance.SendCommand`), en `SignalListener` heeft een eigen bestand. De namen van mutex, events en gedeeld geheugen (`Local\BuurmansRgb.Engine*`) en de indeling van de mailbox zijn letterlijk gelijk gebleven en staan nu vast in tests; de installer neemt `BuurmansRgb.Platform.dll` vanzelf mee (alles uit de publish-map). Het aantal tests ging van 5459 naar 5464 (+ 1 overgeslagen): vijf tests die de namen en de indeling vastleggen. Raakt de render-loop niet: alleen de procesinfrastructuur verhuist |
| #156 | Lichtcontroller opsplitsen (`lichtcontroller-opsplitsen`, refactorplan 26-11-2026, taak 10), zonder dat er voor de gebruiker iets verandert: `LightingController` staat in partial-bestanden (`.Devices`, `.Pause`, `.Options`, `.Flash`, `.Count`, `.Fade` en de kern) met één lock; de eigen effecten en hun `StepEffect` staan in `CustomEffectPlayers` (zonder eigen lock). Wijzigingen van de verlichting lopen via `Mutate`, de opties via `SetOption`; een `SetOverlay` die niets verandert, rendert niet meer, geeft geen `LightingChanged` en laat een lopende overgang doorlopen. `LedOverlayStore.None` en `Empty` zijn één, `EffectCatalog.UnknownCustom` en de getter van `AnimationLoop.Period` zijn weg, en `CustomEffectLibrary` zoekt een nieuw id op één plek. Het aantal tests ging van 5464 naar 5467 (+ 1 overgeslagen): drie tests voor de `SetOverlay` die niets verandert (ook `LedOverlayStore` houdt dan zijn instantie). Een frame is niet trager (toetsenbord 1,33 → 1,28 µs, 0 bytes; zie "Metingen" in `ontwikkelaars.md`) |
| #157 | Smalle controller-interfaces (`smalle-controller-interfaces`, refactorplan 26-11-2026, taak 11), zonder dat er voor de gebruiker iets verandert: `SimulatedDevicesSwitch` en `ZoneLengthKeeper` hangen aan `IDeviceSource`, `ZoneCounter` aan `IZoneCountTarget` en `CustomEffectLibrary` aan `ICustomEffectSink` (alle door `LightingController` ingevuld) in plaats van aan de hele controller; `LedColorStore.Set` en `LedOverlayStore.Set` delen `LedRuns.Write`, en de overlay blijft bij een wijziging een nieuwe instantie opleveren. Raakt de render-loop niet: alleen de typen van afhankelijkheden en een schrijfhulp die bij een bewerking draait, niet per frame. De twee `SameAs` zijn bewust niet gelijkgetrokken (dat verandert wanneer een scène een overgang geeft; blijft in `docs/ideas.md`). Het aantal tests ging van 5467 naar 5471 (+ 1 overgeslagen): drie tests voor `LedRuns.Write` en een voor een nieuwe overlay-instantie bij een wijziging |
| #158 | EngineHost en EngineApi dunner (`engine-host-dunner`, refactorplan 26-11-2026, taak 12), zonder dat er voor de gebruiker iets verandert: bewaren en terugzetten (`Export`, `Restore`, `FlushSaves`, het vervangen van de bestanden en terugzetten bij een fout) staan in `SettingsTransfer`, dat `EngineHost` maakt en in `StartAsync` de saver en de reloader geeft, met dezelfde volgorde HoldSaves → FlushSaves → ApplyChangedByHand; elke optie van de host staat één keer in `CreateOptions` (luisteren, afmelden, uit het bestand zetten, bewaren); `EngineApi` krijgt zijn delen als één `EngineServices` in plaats van 17 parameters en meldt zijn events af uit één lijst `_listeners`; de controle op een effect zonder kleuren staat in `EffectColors.ThrowIfNotTaken` en die op te veel eigen kleuren in `CustomColorList.ThrowIfTooMany`, met dezelfde meldingen en parameternamen. In de tests geeft `EngineApiParts` de vijf delen van een api in één veld, en `EventListeners` telt handlers voor `EngineHostListenerTests` en `EngineApiListenerTests` (alles afgemeld bij `Dispose`); `EngineHostTransferTests` is ongewijzigd en houdt daarom de korte constructor van `EngineApi` (blijft in `docs/ideas.md`). Raakt de render-loop niet: `Render`, `LightingController` en `DeviceOutput` zijn ongewijzigd en de api meldt zich nog steeds één keer per verbinding aan, nu uit een lijst. Het aantal tests ging van 5471 naar 5477 (+ 1 overgeslagen): twee listener-tests en vier voor de verhuisde controles |
| #159 | Engine-sessie in de UI (`engine-sessie-in-de-ui`, refactorplan 26-11-2026, taak 13), zonder dat er voor de gebruiker iets verandert: `MainViewModel` houdt de verbinding in één interne `EngineSession` (de verbinding van nu, de wachtrij, `Post`, `Read`, `TryCallAsync`, `WhenCurrent`), en de controle of een antwoord niet van een oude verbinding komt staat alleen daar (`IsCurrent`); `UiThread` vervangt de kopieën van de `SynchronizationContext` (`Run` meteen op de UI-thread, `Post` altijd erop) en `ReentrancyGuard` de vlaggen voor "toont wat de engine heeft". Een kind-view model is puur (vraagt alles met events; `AppInfoViewModel.Failed` heet nu `Message`) of een coördinator die de sessie krijgt (`SettingsBackupViewModel`, `SharingViewModel`, `LampSync`, `SceneCardLoader`); `MainViewModel` maakt ze in de constructor in een vaste volgorde, en de scènes tonen gaat op vier plekken via één `ShowProfiles`; bij het verbinden staan de namen, net als eerst, al in beeld voordat de tijden gelezen worden, en starten de kaarten daarna (`ShowSceneCards`). Een scènekaart die niet te lezen is, blijft donker zonder melding (zie `docs/ideas.md`). Raakt de render-loop niet: alleen de instellingen-app veranderde. De bestaande `MainViewModel*Tests` zijn ongewijzigd; alleen `AppInfoViewModelTests` volgt de nieuwe naam, en er kwam een test bij dat de scènenamen er staan als het lezen van de tijden faalt. Het aantal tests ging van 5477 naar 5478 (+ 1 overgeslagen) |
| #160, #161, #162 | MainViewModel opsplitsen (`mainviewmodel-opsplitsen`, refactorplan 26-11-2026, taak 14), zonder dat er voor de gebruiker iets verandert: drie delen van `MainViewModel` zijn een interne coördinator die de `EngineSession` krijgt. `StillPreviewCoordinator` houdt de frames, het stilstaande beeld van het voorbeeld en de flits (met de drie timers), `EngineOptionsCoordinator` leest, toont en stuurt de opties van Instellingen en de werkbalk op Kleur, en `SceneCoordinator` doet de scènes op Scènes (opslaan, laden, bijwerken, verwijderen, apparaten, automatisering, importeren, `ProfilesChanged`) en de tijden van "Alles uit"; `SceneCardLoader` is erin opgegaan. `EngineOptionsCoordinator` en `SceneCoordinator` geven wat voor de statusregel is als event `Message`; `MainViewModel` houdt dezelfde publieke eigenschappen (`WantsFrames`, `FlashRest` en `StillAfterFlash` sturen door) en is van 2252 naar 1743 regels gegaan (2387 toen het refactorplan geschreven werd). De sleutels in de wachtrij en de volgorde van de timers bleven gelijk; enkele abonnementen schoven, op events met maar één abonnee. Raakt de render-loop niet: alleen de instellingen-app veranderde. De bestaande `MainViewModel*Tests` en UI-tests zijn ongewijzigd; elke coördinator kreeg eigen tests (9, 4 en 8). Het aantal tests ging van 5478 naar 5499 (+ 1 overgeslagen) |
| #163 | Effecten en LED-bewerken uit MainViewModel (`mainviewmodel-effecten-en-leds`, refactorplan 26-11-2026, taak 15), zonder dat er voor de gebruiker iets verandert: nog twee delen van `MainViewModel` zijn een interne coördinator die de `EngineSession` krijgt. `CustomEffectsCoordinator` houdt de effecten van de engine en de eigen effecten (laden, opnieuw lezen na `CustomEffectsChanged`, opslaan, verwijderen, "+ Eigen effect maken", "LED-kleuren van dit apparaat overnemen") en maakt de editor van kaart 4, die namen bij hem controleert; de effectkeuze komt uit zijn `Options`, met `EffectOption.For` voor een eigen effect. `LedEditCoordinator` doet LED's kiezen in het voorbeeld (klik, reeks, Ctrl+klik, "Selectie opheffen") en ze kleuren, per LED of in de laag (`TryPaint`, verloop, "Laag weghalen"), en beëindigt de bewerking als het apparaat wegvalt of een andere lengte krijgt. Wat `MainViewModel` moet doen gaat als event (`EffectsChanged`, `Deleted`, `Created`, `Message`, `LedsSent`, `ChangeSent`, `SelectionShown`); de commando's van de XAML blijven op `MainViewModel` en sturen door. `MainViewModel` is van 1743 naar 1431 regels gegaan (956 korter dan de 2387 toen het refactorplan geschreven werd). De sleutels in de wachtrij, de laadvolgorde en de foutpaden bleven gelijk. Een eigen `LightingControlsViewModel` (V1 stap 7) bleef liggen, samen met de enum voor de volgorde van de kiezer (zie `docs/ideas.md`). Raakt de render-loop niet: alleen de instellingen-app veranderde. De bestaande `MainViewModel*Tests` en UI-tests zijn ongewijzigd; elke coördinator kreeg eigen tests (17 en 15). Het aantal tests ging van 5499 naar 5531 (+ 1 overgeslagen) |
| #164 | Zonetelling uit het voorbeeld (`voorbeeld-zonetelling-apart`, refactorplan 26-11-2026, taak 16), zonder dat er voor de gebruiker iets verandert: de boekhouding van het LED's tellen (de nieuwste stand van de engine, de telling die deze app zelf startte, een stop in de app) zit in de interne `ZoneCountTracker` zonder UI, en `PreviewViewModel` toont wat die bijhoudt (van 534 naar 422 regels). Wat de gebruiker in het voorbeeld vraagt, gaat niet meer als tien events via `MainViewModel`, maar naar de interne `PreviewActionsCoordinator`, die `PreviewViewModel` in zijn constructor krijgt (`IPreviewRequests`): een zonelengte, "Zones gelijk" en de telling naar de engine, een klik op LED's naar `LedEditCoordinator` en een flits naar `StillPreviewCoordinator`. `MainViewModel` is van 1432 naar 1388 regels gegaan. Het record voor een wijziging van de telling heet nu `ZoneCountChangeRequest` (bij `ChangeZoneCount`); `ZoneCountChange` en `SetZoneCountAsync` over de pipe bleven gelijk. De sleutels in de wachtrij, de volgorde van eigen tellingen tegenover die van de engine en de foutpaden bleven gelijk. Een `ZoneRef` voor de records met apparaat en zone bleef liggen (zie `docs/ideas.md`). Raakt de render-loop niet: alleen de instellingen-app veranderde. De `PreviewViewModel*Tests` krijgen de verzoeken nu via `RecordingPreviewActions` in plaats van via events (twee testnamen volgen dat), `LedEditCoordinatorTests` maakt het voorbeeld met de coördinator; `ZoneCountTracker` kreeg 22 eigen tests en `PreviewActionsCoordinator` 8. Het aantal tests ging van 5531 naar 5561 (+ 1 overgeslagen) |
| #165 | Kleine opruiming in de UI (`ui-kleine-opruiming`, refactorplan 26-11-2026, taak 17), zonder dat er voor de gebruiker iets verandert: het kiezen van de LED's voor een kleine strook (`DevicePreviewViewModel` en `LampsViewModel`) staat op één plek in `StripSampler`; `EffectOption.NameOf(id)` geeft de naam van een effect zonder er een optie voor te maken (`LampItem`, `SceneLook`, `CustomEffectsCoordinator`); `UiText` kent de dagnamen (`Week`, `ShortDay`, `LongDay`) en `DayOption` haalt ze daar, in plaats van andersom; `LoadTimeRow` en `WholeHouseTimeRow` delen de dagen in het interne `TimeAndDays` (`Days` en `Text` bleven op de rij); in `UI/Services` staat elk type in een eigen bestand (`AnimationEffectsOn`, `AppClipboard`, `ProcessReading`, `NoProcessMeter`); `WindowedPrograms` heet nu `RunningPrograms` en `WindowedProcess` `ProcessWindow` (de eigenschap `RunningPrograms` van `ProfileAutomationViewModel` bleef, want XAML bindt eraan). Raakt de render-loop niet: alleen de instellingen-app veranderde. De namen voor de schermlezer bleven gelijk (de `AccessibleNames`-tests ongewijzigd groen); `StripSampler` kreeg 3 tests en `EffectOption.NameOf` er 10. Het aantal tests ging van 5561 naar 5574 (+ 1 overgeslagen) |
| #166 | Ledvoorbeeld opsplitsen (`ledvoorbeeld-opsplitsen`, refactorplan 26-11-2026, taak 18), zonder dat er voor de gebruiker iets verandert: welke toets in het voorbeeld wat doet staat los van de view in `LedPreviewKeyboard` (`KeyPressOf`, en `PressOf`, dat voor pijl omhoog en omlaag de LED in de rij erboven of eronder kiest); de keuze van de schikking (ring, rooster of toetsenkaart) en het onthouden ervan zolang aantal, breedte, kaart, namen en tekstgrootte gelijk blijven staan in `LedArrangementCache`; de pennen van de selectie- en focusring zijn `[ThreadStatic]`, zoals in `ColorBrushes`, zodat elke UI-thread zijn eigen bevroren pen heeft; de rekensom van WCAG 2 (`Luminance`, `Ratio`, `Lift`) staat in `ColorContrast`, die `SwitchTrackBrushConverter`, `KeyCapDrawings` en (via `Wcag`) de contrasttests delen. Raakt de render-loop niet: alleen de instellingen-app veranderde. De `LedPreviewView*Tests` (toetsenbord, focusring, schermlezer) bleven groen; de tests van `KeyPressOf` en van de formule van WCAG verhuisden naar `LedPreviewKeyboardTests` en `ColorContrastTests`. `LedPreviewKeyboard` kreeg 5 tests, `LedArrangementCache` 12 en `ColorContrast` 6. Het aantal tests ging van 5574 naar 5597 (+ 1 overgeslagen) |
| #167 | Dialogen als service (`dialogen-als-service`, refactorplan 26-11-2026, taak 19), zonder dat er voor de gebruiker iets verandert: `IFileDialogs` en `IConfirmDialogs` in `UI/Services` vervangen de acht delegates die `MainWindow` aan de viewmodels hing, de vier dialoogmethoden van `MainWindow` en de eigen `OpenFileDialog` van Scènes ("Bladeren…" is nu `BrowseProgramCommand`); `UserFiles` zit erachter. `App` maakt één `WindowDialogs` met het hoofdvenster als eigenaar van elke dialoog, en na elke dialoog krijgt de knop die hem opende de focus terug als hij er nog is; zonder dialogen doet `NoDialogs` wat de oude delegates deden. Tests geven `FakeDialogs`. `CommitOnEnter` (Enter schrijft, Escape met `CancelCommand` annuleert) vervangt de toetsafhandeling van het naamvak van een eigen effect en van het tijdveld op Apparaten, zodat `LampsPage.xaml.cs` geen code meer heeft; `VisualTreeSearch.Ancestor<T>` en `ItemsControl.FocusItemAt<T>` vervangen drie kopieën in `LedPreviewPanel`, Kleur en Scènes, en `LedPreviewPanel.FallbackFocus` heet `ReturnFocusTo`. Raakt de render-loop niet: alleen de instellingen-app veranderde. `WindowDialogsTests` (12: eigenaar, opties, antwoord en focus terug), `CommitOnEnterTests` (5), `VisualTreeSearchTests` (5) en 3 tests voor "Bladeren…". Het aantal tests ging van 5600 naar 5625 (+ 1 overgeslagen); het verlaten van het naamvak en het hexveld met een commando staat in `docs/ideas.md` |
| #168 | XAML-stijlen opruimen (`xaml-stijlen-opruimen`, refactorplan 26-11-2026, taak 20), zonder dat er voor de gebruiker iets verandert: de vijf focusringen zijn één template met de hoekradius per stijl via `Corners.Radius` (een focusring staat in de adornerlaag en kan de hoeken van zijn element niet opzoeken); `RoundButtonBase` is de basis van `IconButton`, `DayToggle` en `IconRepeatButton`, zodat de lokale `ButtonRadius` van elk van hen weg is; de hoeken van `DeviceCardHeader`, `DeviceChip`, het tekstveld en de keuzelijst komen uit de tokens `ButtonRadius`, `RoundRadius` en `FieldRadius`; `Controls.xaml` is gesplitst in `Controls.Focus`, `.Icons`, `.Window`, `.Inputs`, `.Buttons` en `.Cards` (het plan noemde vijf bestanden: de iconen kregen een eigen bestand omdat keuzelijst en apparaatkaart ze allebei gebruiken); de ongebruikte `LedYellowBrush` is weg. Elk bestand voegt zelf `Tokens.xaml` samen, want een `StaticResource` kijkt niet in een bestand naast het zijne. Het `WarningMark`-blok bleef bewust een blok (zie `docs/ideas.md`). Raakt de render-loop niet: alleen XAML van de instellingen-app. `FocusRingStyleTests` (5) en `CornerRadiusStyleTests` (2) pinnen de hoeken; het aantal tests ging van 5629 naar 5635 (+ 1 overgeslagen). De vóór/na-schermafbeeldingen lukten niet: de sessie stond op Disc en gaf een egaal wit beeld |
| #169 | Kleurpagina opsplitsen (`kleurpagina-opsplitsen`, refactorplan 26-11-2026, taak 21), zonder dat er voor de gebruiker iets verandert: `ValueSlider` (naam, waarde en schuif, met de naam van de schuif voor een schermlezer, de help als tooltip, `ItemStatus` en een eigen vulkleur) vervangt het patroon dat acht keer op Kleur stond (Hold, Fade, Rood, Groen, Blauw, Helderheid, Snelheid en Richting); "Jouw effect" staat in `CustomEffectEditor` en het mengpaneel in `ColorMixer`, elk met de code-behind van zijn tegels (`StepTiles`, `CustomColorTiles`, `AddCustomColor`), en de focus na een weggehaalde tegel komt uit het gedeelde `ItemsControl.FocusTileAt`. Alle drie zijn een `StackPanel` met `x:Class`, geen `UserControl` zoals het plan noemde: een verborgen `UserControl` bouwt zijn inhoud pas als hij zichtbaar wordt, zodat de verborgen schuiven (Richting bij Statisch) uit de UI Automation-boom zouden verdwijnen, en een panel voegt geen element voor een schermlezer toe; `ColorMixer` is een `StackPanel` om de `CardGrid`, die sealed is. `FocusFallback.Target` naar `EffectTiles` staat op het gebruik in de pagina, en die van "Richting wissen" wijst naar `DirectionSlider.Slider`. De code van Richting bleef in `ColorPage.xaml.cs`, want de schuif bleef in de pagina. Een dump van de UI Automation-boom en de opmaak van Kleur in negen standen (Statisch, eigen effect en Golf, op 1400 en 960 px en op 200 %) is na elke stap gelijk aan die van vóór. Raakt de render-loop niet: alleen XAML en code-behind van de instellingen-app. `ValueSliderViewTests` (4) en `ColorPagePartsViewTests` (1); het aantal tests ging van 5636 naar 5641 (+ 1 overgeslagen). De vóór/na-schermafbeeldingen lukten niet: de sessie stond op Disc |
| #170 | Scènebibliotheek opsplitsen (`scenebibliotheek-opsplitsen`, refactorplan 26-11-2026, taak 22), zonder dat er voor de gebruiker iets verandert: welke scène aan staat houdt `ActiveSceneTracker` bij (eigen lock, de draad van `Show` en het event), dat `ActiveChanged` buiten de lock vanuit één methode afvuurt in plaats van vier (`Delete`, `ReplaceFile`, `OnLightingChanged` en `SetActive`); `ProfileLibrary` neemt, als hij beide locks houdt, eerst de zijne en dan die van de tracker, nooit andersom. Het lezen dat bij een onleesbaar `profiles.json` terugvalt (`TryGetAutomated`, `TryGetTimed` en de bewaarde naam van een scène) staat in één `ReadOrDefault`, en `ProfileTimer` loopt de tijden van alle scènes af met één iterator `Occurrences` voor `Schedule` en `LoadLatest`, waarbij bij gelijke tijden dezelfde scène wint. De tijden voor het hele huis bleven in `ProfileLibrary` (zie `docs/ideas.md`). Raakt de render-loop niet: `Render`, `LightingController` en `DeviceOutput` zijn ongewijzigd en `LightingChanged` komt alleen bij een wijziging van de verlichting. `ActiveSceneTrackerTests` (4: de regel van de draad en `Changed` alleen bij een andere naam); het aantal tests ging van 5641 naar 5645 (+ 1 overgeslagen) |
| #171 | Namen die weer kloppen (`namen-scene-profiel`, refactorplan 26-11-2026, taak 23), zonder dat er voor de gebruiker iets verandert: `SceneNames` en `SceneAutomation` (waren `ProfileNames` en `ProfileAutomation`), `ProfileLibrary.SceneNames`, `TrayPresenter.LoadScene`, de Strings-sleutels `Scene*` (waarden gelijk) en de exceptiontekst "There is no scene"; `LightingSettingsSaver` is `EngineSettingsSaver`, `SettingsFiles` is `SettingsFolder`, `ProcessList` is `RunningPrograms`; `RunningProcess`, `SharedFormat`, `ProfilesFile` en `HeldLighting` hebben een eigen bestand; `DeviceOutput.IsAnimated` is `NeedsFrames`, `ZoneCount` is `ZoneCountRun`, `LightingController.Count` is `CurrentZoneCount`. De afspraak profiel, scène en "Lamp*" staat in `docs/ontwikkelaars.md` ("Namen"), het commentaar bovenaan `IEngineApi` zegt dat "Profile" op de lijn een scène is, en de "Lampen"-commentaren kloppen weer. RPC-namen, JSON-propertynamen, command-line-argumenten, `Local\BuurmansRgb.Engine*`, `AutomationProperties.Name` en `AutomationId` bleven gelijk (gecontroleerd met een vergelijking van `git grep` vóór en na; de DTO's hebben geen type-discriminator), en de bestaande round-triptests van `settings.json`, `profiles.json` en gedeelde scènes bleven ongewijzigd groen. Tests: 5645 geslaagd en 1 overgeslagen, zoals ervoor. Raakt de render-loop niet: alleen namen en bestanden veranderen, geen regel logica |
| #172 | Mappen indelen (`mappen-indelen`, refactorplan 26-11-2026, taak 24), zonder dat er voor de gebruiker iets verandert: alleen bestanden verhuisd met `git mv`, de inhoud en alle namespaces bleven gelijk (`git diff --stat -M` laat naast `.editorconfig` en de docs alleen hernoemingen zien). `Engine/Lighting/` is `Rendering/`, `Zones/`, `CustomEffects/` (met `JsonCustomEffectStore`) en `Devices/`; `Engine/Settings/` is `Json/`, `Backup/` en `Files/`; `ForegroundHook`, `MemoryTrimmer` en `MessageOnlyWindow` staan in `Engine/Interop/`; `UI/ViewModels/` is `Devices/`, `Color/`, `Scenes/`, `Settings/` en `Shared/` (de view models van het venster zelf blijven in de root), en in `UI/Views/` staan de eigen controls in `Controls/` (ook `LedPreviewView` en `DecorativeText`) en verder `Converters/`, `Layout/` en `Automation/`; de attached behaviors, de thema- en tekstgroottehulpen en een paar kleine hulpklassen blijven bewust in `Views/`. `.editorconfig` zet IDE0130 uit voor Engine en UI, zodat de IDE de namespaces niet naar de mappen terugzet. `KeyCapText` is net als `UiText` `internal` (niets buiten de UI gebruikt hem). XAML, `.resx`, pack-URI's, `InternalsVisibleTo`, de installer en CI verwijzen niet naar deze mappen en bleven ongewijzigd; RPC-namen, JSON-propertynamen, command-line-argumenten, mutexnamen, `AutomationProperties.Name` en `AutomationId` zijn niet aangeraakt. De indeling staat in `docs/ontwikkelaars.md` ("Mappen en namespaces"). Tests: 5645 geslaagd en 1 overgeslagen, zoals ervoor. Raakt de render-loop niet: alleen bestanden verhuisden, geen regel logica |
| #173 | Refactor na de review van #147–#172 (`refactor-na-review-2026-11-26`, refactorplan 26-11-2026), zonder dat er voor de gebruiker iets verandert: `ZoneCountRun` verloor de dode `ZoneName` (sinds `zone-herkennen-op-key` herkent de telling de zone op `ZoneKey`; het log gebruikt de naam van `ZoneCounter`); `EngineApi` heeft alleen nog `EngineApi(EngineServices)`, en `EngineHostTransferTests` bouwt hem zo, met dezelfde asserts; en `docs/ontwikkelaars.md` en `docs/ideas.md` volgen de namen en plekken van de nacht (`FileLog` en `ShellLauncher` in `Platform`, `HasConnection`, `CurrentZoneCount`, `RangeOf`, `StillPreviewCoordinator`, `ConnectedViewModel.CreateAsync`, de zone bij index én `Key`). Tests: 5645 geslaagd en 1 overgeslagen, zoals ervoor. Raakt de render-loop niet: er verdwijnt alleen een veld dat bij `StartCount` gezet wordt, en de rest is IPC, een test en tekst |

Daarvoor kwamen al: een refactor na de code-review (#11), de installatie-uitleg (#12, #15) en
het onderzoek naar OpenRGB meeleveren (#13). Herstel-PR's zonder nieuwe functie krijgen geen rij,
zoals #36 (een proces waarvan de naam niet te lezen is na drie pogingen overslaan) en #68 (een
ander effect kiezen heft de LED-selectie op); de afronding van taak 4 (#37) en taak 9 (#38) staat
bij die taken.

## Plan: WLED en schermsync (ambilight)

Doel: LED-strips met WLED achter de monitoren laten meekleuren met wat er op dat scherm staat,
zoals Hyperion, HyperHDR en SignalRGB dat kunnen. De pc waar het om gaat heeft **twee monitoren
met elk een eigen WLED**: elke WLED volgt zijn eigen scherm, met zijn eigen indeling van LED's
en zijn eigen kleuren. Dat is de harde eis; alles hieronder is daarop ingericht.

Het plan is in vijf delen geknipt, elk een eigen branch en PR, in deze volgorde. Na deel 1 werkt
WLED als gewoon apparaat met alle bestaande effecten; schermsync komt pas daarna. Het plan is op
21-12-2026 met de gebruiker doorgelopen; de besluiten (V1–V21) staan onderaan in "Besluiten" en
zijn hieronder verwerkt.

| Deel | Branch | Wat | Hangt af van |
| --- | --- | --- | --- |
| 1 | `wled-koppeling` | WLED als apparaat: toevoegen op adres, kleuren sturen, bereikbaarheid | – |
| 2 | `schermsync-meting` | Meting met Desktop Duplication: geheugen en snelheid, binnen of buiten de engine | – (kan naast deel 1) |
| 3 | `schermsync` | Schermopname per monitor en het effect Scherm, eerst met indeling in `settings.json` | 1 en 2 |
| 4 | `schermsync-indeling` | De indeling van de LED's rond het scherm instellen in de app | 3 |
| 5 | `wled-zoeken` | WLED's zoeken op het netwerk (mDNS) | 1 (los van 2–4, mag later) |

Wat bewust buiten dit plan valt en naar `docs/ideas.md` gaat: zwarte balken herkennen, HDR met
tonemapping (beide monitoren staan in SDR), andere apparaten (kast, toetsenbord) de gemiddelde
schermkleur laten volgen, WLED via USB (Adalight), WLED-segmenten als aparte zones, kleurcorrectie
per WLED en herkennen dat een ander programma dezelfde WLED aanstuurt.

### Uitgangspunten

- **WLED is een provider, geen apart programma.** Een nieuw project `BuurmansRgb.Providers.Wled`
  met een `IDeviceProvider` (en `IDynamicDeviceProvider` voor komen en gaan). Een WLED is dan
  een `RgbDevice` van type `LedStrip` zoals elk ander: helderheid, aan en uit, scènes, pauzeren,
  knipperen en alle effecten werken er vanzelf op.
- **De engine stuurt alleen, hij luistert niet (V5).** De provider doet uitgaand HTTP (de
  JSON-API van WLED, om het apparaat te leren kennen) en uitgaand UDP (de kleuren). Er gaat geen
  poort open op de pc. De afspraak bij de brug naar Home Assistant in `docs/ideas.md` is daarom
  aangescherpt: de engine luistert niet op het netwerk; uitgaand verkeer naar apparaten die je
  zelf toevoegde mag, zoals de provider van OpenRGB al via TCP praat.
- **Kleuren via UDP realtime, protocol DNRGB** (poort `udpport` uit `/json/info`, standaard
  21324). Byte 1 is de time-out in seconden: daarna gaat WLED terug naar zijn eigen effect. Dat
  is precies wat we willen als de engine stopt of vastloopt. DNRGB heeft een startindex, dus
  strips boven de 489 LED's gaan in meer pakketjes. Overwogen en niet gekozen: DDP (poort 4048;
  de terugval-time-out stel je dan in WLED zelf in, niet vanuit ons) en E1.31 via OpenRGB (moet
  je met de hand in OpenRGB instellen, zonder naam, MAC of LED-aantal van het apparaat).
- **Bijhouden (keepalive).** De engine stuurt een frame dat niets verandert niet opnieuw en zet bij
  een statische kleur de render-timer stil. Voor WLED zou de strip dan na de time-out terugvallen.
  Daarom stuurt de WLED-provider zelf het laatste frame elke seconde opnieuw (time-out 2 s),
  zolang er een frame is; dat kost een paar honderd bytes per seconde per WLED.
- **Uit is zwart, stoppen is loslaten (V8, V9).** Zet je een WLED uit in BuurmansRgb, of kies je
  "Alles uit" of pauzeren met uitzetten, dan stuurt de engine zwart en houdt dat vast, zoals bij
  elke lamp. Stopt de engine (afsluiten, crash, pc uit), dan komt er niets meer en gaat de WLED
  na 2 s terug naar zijn eigen effect of preset; een strip blijft nooit op een oude kleur hangen.
- **Helderheid van WLED zelf (V13, V17).** De WLED-documentatie zegt niet zeker of de eigen
  helderheid van WLED ook geldt voor de kleuren die wij sturen. De handtest van deel 1 kijkt dat
  na. Telt hij mee, dan zet de provider bij elk verbinden de helderheid in de WLED op 100 %
  (`{"bri":255}` naar `/json/state`), zodat alleen de helderheid van BuurmansRgb telt. Hij zet
  hem niet terug, ook niet bij afsluiten; de handleiding zegt dat het eigen effect van de WLED
  daarna op 100 % draait. Telt hij niet mee, dan wijzigt BuurmansRgb niets in de WLED.
- **Een WLED die niet bereikbaar is, blijft zichtbaar (V12, V16).** De engine bewaart per
  toegevoegde WLED het adres, het id, de naam en het LED-aantal van het laatste contact. Is hij
  niet bereikbaar, dan staat hij niet in de apparatenlijst van de verlichting (geen "offline"
  apparaten in `LightingController`), maar wel in een aparte lijst met WLED's en hun status die
  `IEngineApi` aan de app geeft. De app toont hem op Apparaten als grijze kaart "Niet bereikbaar"
  met **Weghalen**. Hij telt niet mee in "x van y aan" bij Hele huis en staat niet in de
  keuzelijst op Kleur. Zijn kleur, effect en schermindeling blijven bewaard en gelden weer als hij
  terugkomt. Dit geldt alleen voor WLED; een apparaat van OpenRGB verdwijnt zoals nu.
- **Herkennen aan het MAC-adres.** Id van het apparaat: `wled:<mac>` (uit `/json/info`, zonder
  dubbele punten). Verandert het IP-adres via DHCP, dan blijven kleuren, scènes en de
  schermindeling bij het apparaat. Het adres (IP of hostnaam) is alleen hoe we hem bereiken.
- **Elke WLED kiest zijn eigen monitor.** De schermindeling hoort bij het apparaat, niet bij de
  monitor: per WLED een monitor, LED's per zijde, beginhoek, richting en diepte. Twee WLED's op
  dezelfde monitor (bijv. links en rechts) kan dus ook; de opname van die monitor wordt gedeeld.
- **Het effect heet Scherm en is er alleen voor WLED (V10, V14).** De tegel Scherm staat op de
  pagina Kleur alleen bij een WLED-apparaat, ook bij de gesimuleerde WLED. Een `RgbDevice` krijgt
  daarvoor een eigenschap die zegt dat het een WLED is, los van `Source`, want de gesimuleerde
  WLED is gesimuleerd én een WLED. Andere apparaten het scherm laten volgen is een later idee
  (V4). "Ambilight" is een merknaam van Philips en komt niet in de app.
- **Opnemen alleen als het nodig is.** De schermopname loopt alleen zolang minstens één apparaat
  het effect Scherm heeft, aan staat en de verlichting niet gepauzeerd is. Een monitor die geen
  WLED volgt, wordt niet opgenomen. Bij vergrendelen pauzeert de engine al, dus dan stopt ook de
  opname.
- **De engine blijft altijd onder de 60 MB (V3).** Ook met Scherm aan. Brengt Direct3D de engine
  daarboven (de meting van deel 2 wijst het uit), dan komt de opname in een eigen proces dat de
  engine alleen start zolang Scherm op een WLED staat, met een eigen budget: < 80 MB en < 3 % van
  één kern met twee monitoren op 30 fps.
- **Schermbeeld blijft op de pc.** Er gaan alleen LED-kleuren de deur uit, naar de WLED's die je
  zelf toevoegde. Geen beelden in logbestanden, instellingen of het voorbeeld van de app.
- **Testen zonder hardware.** Een nep-WLED (kleine HTTP-server voor `/json/info` en
  `/json/state`, en een UDP-ontvanger) in `tests/BuurmansRgb.Providers.Wled.Testing`, zoals de
  nep-OpenRGB-server, en een nepbron voor schermbeelden. In de app een gesimuleerde WLED bij de
  nep-apparaten ("WLED achter monitor", 100 LED's) in `Providers.Simulated`, zodat je Scherm en
  de editor ziet zonder echte WLED (V18). Echte WLED's en echte monitoren test de gebruiker zelf.

### Architectuur na dit plan

```text
                 ┌───────────────────────────────┐
                 │  BuurmansRgb.UI (WPF)         │  WLED toevoegen, effect Scherm, indeling
                 └───────────────┬───────────────┘
                                 │ named pipe
┌────────────────────────────────▼─────────────────────────────────────┐
│  BuurmansRgb.Engine                                                  │
│   Render-loop ── effect Scherm leest het laatste kleine beeld        │   ┌─────────────────────────┐
│        │                 ▲ per monitor                               │   │ BuurmansRgb.Capture     │
│        │      ┌──────────┴──────────────┐      stdout: beelden       │   │ (eigen proces)          │
│        │      │ IScreenFrameSource      │◄───────────────────────────┼───┤ Desktop Duplication,    │
│        │      │ start, stopt en bewaakt ├────────────────────────────┼──►│ verkleind op de GPU     │
│        │      │ het opnameproces        │      stdin: monitoren      │   └─────────────────────────┘
│        │      └─────────────────────────┘                            │
│   ┌────▼───────────┐ ┌────────────────────┐ ┌──────────────────────┐ │
│   │ Providers.     │ │ Providers.OpenRgb  │ │ Providers.Wled       │ │
│   │ Simulated      │ │                    │ │ HTTP /json/info, UDP │ │
│   └────────────────┘ └────────────────────┘ └──────────┬───────────┘ │
└────────────────────────────────────────────────────────┼─────────────┘
                                                         │ wifi/LAN, UDP 21324
                                    WLED monitor 1 · WLED monitor 2
```

Nieuwe en gewijzigde onderdelen:

| Onderdeel | Project | Wat |
| --- | --- | --- |
| `WledDeviceProvider` | `Providers.Wled` (nieuw) | Apparaten uit de lijst met adressen, `/json/info` lezen, DNRGB-pakketjes, keepalive, bereikbaarheid |
| `WledPacket`, `WledFrame` | `Providers.Wled` | Frame → één of meer DNRGB-pakketjes, zonder allocaties (vooraf gemaakte buffers per apparaat in `WledFrame`) |
| WLED-lijst | `Contracts`, `Engine` | De toegevoegde WLED's met adres, naam, LED-aantal en of ze bereikbaar zijn; toevoegen, proberen en weghalen via `IEngineApi` |
| Gesimuleerde WLED | `Providers.Simulated` | "WLED achter monitor" met 100 LED's, zodat Scherm zonder hardware te zien is |
| `ScreenFrame` | `Core` | Een klein RGB-beeld van één monitor (bijv. 64 × 36), met tijdstip |
| `ScreenLayout` | `Core` | LED's per zijde (boven, rechts, onder, links), beginhoek, richting, gat onderaan voor de voet, diepte in % |
| `ScreenMapper` | `Effects` | Beeld + indeling → kleur per LED (gemiddelde van het stuk rand bij elke LED) |
| `ScreenSyncEffect` | `Effects` | `IEffect` die het laatste beeld van zijn monitor ophaalt en met `ScreenMapper` en vloeiing (tijdconstante) de LED's vult |
| `IScreenFrameSource` | `Core` | Levert het laatste beeld per monitor; een nepversie voor tests |
| Schermopname | `BuurmansRgb.Capture` (nieuw, eigen exe) | Desktop Duplication per monitor, verkleinen op de GPU, herstellen na een onderbreking |
| Berichten en monitoren | `BuurmansRgb.Screen` (nieuw) | Wat engine en opnameproces delen: monitoren herkennen, de berichten tussen beide, het jobobject |
| `CaptureProcessFrameSource` | `Engine` | `IScreenFrameSource` met het opnameproces erachter: starten, stoppen, bewaken, opnieuw starten |
| Effect "Scherm" | `EffectCatalog`, `Contracts` | Nieuw effect-id; de indeling per apparaat in de verlichting van het apparaat |

`Core` blijft vrij van hardware en IPC: `ScreenFrame`, `ScreenLayout` en `IScreenFrameSource` zijn
gewone modellen. De echte opname zit in een eigen proces; de engine praat er alleen via
`IScreenFrameSource` mee, zodat een opname in de engine later in de plaats kan komen.

### Deel 1 – WLED-koppeling (`wled-koppeling`)

**Opdracht:** Bouw `BuurmansRgb.Providers.Wled`. De engine leest een lijst uit `settings.json`
(`wledDevices`: per WLED `host`, en na het eerste contact `id`, `name` en `ledCount`). Per adres
haalt de provider `/json/info` op: `name`, `mac`, `leds.count`, `udpport` en `ver`. Elk
bereikbaar apparaat wordt een `RgbDevice` (`wled:<mac>`, type `LedStrip`, één zone met
`leds.count` LED's, `Source = Hardware`, gemerkt als WLED). Twee adressen met hetzelfde MAC-adres
zijn één WLED. `SetLeds` stuurt DNRGB-pakketjes met time-out 2 s en houdt per apparaat het
laatste frame bij voor de keepalive (elke seconde, alleen zolang er een frame is). De provider
vraagt `/json/info` per WLED opnieuw op: elke 2 min zolang hij antwoordt, elke 30 s zolang hij weg
is, en binnen 30 s na slaapstand. Komt een apparaat terug, gaat het weg of verandert het
LED-aantal, dan meldt hij `DevicesChanged` en werkt hij `name` en `ledCount` in `settings.json`
bij. Uit, "Alles uit" en pauzeren met uitzetten: zwart, vastgehouden. Afsluiten: niets meer
sturen, zodat WLED na 2 s terugvalt op zijn eigen effect.

De helderheid in de WLED zelf: kijk in de handtest na of die meetelt (een WLED op 50 % en
BuurmansRgb op 100 %: is de strip vol of half?). Alleen als hij meetelt, zet de provider bij elk
verbinden `{"bri":255}` op `/json/state`, zonder terugzetten (zie de uitgangspunten).

Op de pagina Apparaten komt naast "Hoe komt een apparaat erbij?" de link **WLED toevoegen**, in
dezelfde linkstijl. Die opent een klein venster met een veld voor het adres (IP-adres of
hostnaam, bijv. `wled-bureau.local`) en **Toevoegen**, dat eerst `/json/info` probeert en zegt wat
het vond ("WLED-Bureau, 120 LED's") of waarom het niet lukt. De kaart van een WLED krijgt
**Weghalen**. Een WLED die niet bereikbaar is, staat als grijze kaart "Niet bereikbaar" met
alleen Weghalen; hij telt niet mee bij Hele huis en staat niet op Kleur. Daarvoor krijgt
`IEngineApi` methodes om de WLED-lijst met status te lezen, een adres te proberen, toe te voegen en
weg te halen, en een event als die lijst verandert. Bij de nep-apparaten komt de gesimuleerde
WLED (zonder Weghalen; hij volgt de schakelaar "Gesimuleerde apparaten tonen"). UI-teksten in
`Strings.resx`, in de toon van `design/DESIGN.md` § 8.

**Acceptatie:**

- [x] Een WLED toevoegen op IP-adres of hostnaam via "WLED toevoegen" op Apparaten laat hem
  verschijnen met de naam en het LED-aantal van WLED; een adres zonder WLED geeft een nette
  melding; hetzelfde apparaat twee keer toevoegen (IP en hostnaam) geeft één WLED
- [x] Statische kleur, helderheid, aan en uit, Regenboog en knipperen werken op de WLED, ook als
  de kleur minutenlang niet verandert (keepalive), en ook voor een strip van meer dan 489 LED's
- [x] Uitzetten en "Alles uit" maken de strip zwart en houden dat vast
- [x] Engine afsluiten: de WLED gaat binnen een paar seconden terug naar zijn eigen effect
- [x] WLED uit het stopcontact: hij wordt binnen ongeveer 2 min een grijze kaart "Niet
  bereikbaar" die niet meetelt bij Hele huis; terug in het stopcontact: binnen 30 s weer gewoon,
  met zijn kleur, zonder herstart van de engine; een ander IP-adres met hetzelfde MAC-adres geeft
  geen nieuw apparaat
- [x] Weghalen werkt op een bereikbare en op een grijze kaart, en haalt hem uit `settings.json`
- [x] Twee WLED's tegelijk krijgen elk hun eigen kleur
- [x] De gesimuleerde WLED staat bij de nep-apparaten
- [ ] Handtest helderheid gedaan en de uitkomst (wel of niet op 100 % zetten) gebouwd en in
  `hardware.md` genoteerd
- [x] Tests met de nep-WLED: pakketopbouw (DNRGB, splitsen, startindex), keepalive en
  bereikbaarheid met een nepklok, zwart bij uit, één WLED bij hetzelfde MAC-adres, 0 allocaties
  per frame in `SetLeds`
- [x] Gemeten: CPU en geheugen van de engine met twee nep-WLED's, statisch en Regenboog op
  30 fps, binnen het prestatiebudget
- [x] `handleiding.md` (WLED toevoegen, een vast IP-adres of de `.local`-naam, wat er over het
  netwerk gaat, één programma per WLED, de helderheid van WLED), `ontwikkelaars.md` (de nep-WLED,
  handtest) en `hardware.md` (de eigen WLED's) bijgewerkt

Gebouwd op de branch `wled-koppeling` en getest met de nep-WLED; met echte WLED's test de
gebruiker de criteria nog zelf (stappen in `ontwikkelaars.md` onder "WLED"). De handtest
helderheid staat nog open; tot dan stuurt de provider geen `bri`. De poll ging eerst elke 30 s naar
alle WLED's en was de grootste kostenpost bij een vaste kleur; sinds een WLED die antwoordt elke
2 min een vraag krijgt, kost hij minder. De meting (`ontwikkelaars.md`, "Metingen", drie rondes,
zonder gesimuleerde apparaten) zit binnen het budget: Regenboog met twee WLED's 0,61–0,71 % van
één kern (was 0,68–0,79 %), statisch 0,15–0,16 % (was 0,21–0,27 %) en het geheugen onder de 43 MB.
Zonder WLED's kost de engine statisch 0,10–0,14 %, dus de WLED's voegen er nog zo'n 0,03–0,05
procentpunt aan toe. Met een WLED lopen er altijd timers, anders dan bij de ~0 % zonder WLED; de
gebruiker vond 0,15–0,16 % goed genoeg (22-12-2026), en daarom heeft een statische kleur met WLED's
een eigen regel in het budget.

### Hoe Hyperion en HyperHDR het scherm opnemen (onderzoek 21-12-2026)

Uitgezocht in de broncode van Hyperion.ng (`libsrc/grabber/dda/DDAGrabber.cpp`, na 2.2.1) en
HyperHDR (`sources/grabber/windows/DX/DxGrabber.cpp`, master van 20-12-2026), in hun
changelogs, en in de documentatie van Microsoft. Ter vergelijking: OBS en Sunshine.

| | Hyperion.ng | HyperHDR |
| --- | --- | --- |
| Opname op Windows | Desktop Duplication (`DuplicateOutput`, alleen BGRA8), sinds 2.1.0 de aanbevolen grabber; de oude DirectX9-grabber (`GetFrontBufferData`) is afgeschreven; Qt/GDI (`BitBlt`) als terugval | Alleen Desktop Duplication, via `DuplicateOutput1` |
| Verkleinen | Op de GPU: Direct2D `DrawBitmap` (lineair) naar een kleine textuur, standaard 1/8 van de resolutie | Op de GPU: `GenerateMips` en dan het mipniveau dat past (max. 512 px breed) |
| HDR | Niet; Windows geeft een SDR-beeld, vaak flets (daarvoor `saturationGain` en `brightnessGain`); open melding over flikkeren in HDR (#2042) | Herkent een HDR-monitor (kleurruimte `G2084_P2020`), neemt op in FP16 of 10 bit en zet het met een pixelshader om naar SDR (PQ naar 200 nits) |
| Fouten | `ACCESS_LOST` en `INVALID_CALL`: opname opnieuw; `ACCESS_DENIED` (UAC): elke 2 s opnieuw proberen; `DEVICE_REMOVED`: nieuw Direct3D-apparaat | `ACCESS_LOST` en `INVALID_CALL`: alles opnieuw na 1 s |
| Snelheid | Timer, standaard 10 fps (tot 144); `AcquireNextFrame` met 20 ms | Timer, standaard 20 fps (tot 120); `AcquireNextFrame(0)`, geen nieuw beeld = het vorige opnieuw |
| Muis | Komt niet in het beeld | Komt niet in het beeld |
| Kleur per LED | Elke LED een rechthoek in fracties van het beeld; gemiddelde (standaard), wortel van het kwadratisch gemiddelde of dominante kleur | Zelfde rechthoeken; gemiddelde in lineair licht (eerst sRGB terugrekenen) |
| Vloeiing | 150 ms, 25 Hz | 150 ms, 50 Hz, met een filter tegen flikkeren |
| Zwarte balken | Ja (vier soorten) | Ja (vier soorten) |
| Twee monitoren, elk een eigen strip | **Nee**: één opname voor het hele programma, gedeeld door alle instanties. Omweg: "All Displays" maakt één breed beeld en elke instantie neemt de helft | **Nee**: zelfde beperking. Omweg: "multi-monitor" plakt de monitoren van één videokaart naast elkaar en elke instantie neemt de helft |

Geen van beide gebruikt Windows.Graphics.Capture. OBS kiest standaard ook Desktop Duplication en
valt alleen terug op Windows.Graphics.Capture als de monitor aan een andere videokaart hangt dan
waar het programma op draait (laptops met twee videokaarten). Sunshine gebruikt Desktop
Duplication als hoofdroute. Geen van de projecten noemt cijfers voor CPU of geheugen.

**Wat het beste is voor BuurmansRgb:**

- **Desktop Duplication, via `DuplicateOutput1`.** Bewezen bij Hyperion, HyperHDR, OBS en Sunshine,
  vanaf Windows 10. Het levert alleen een beeld als er iets veranderde, de muis komt er niet in, en
  het kan HDR goed opnemen. Windows.Graphics.Capture is hier niet nodig: het helpt alleen bij
  laptops met twee videokaarten, vraagt Windows 11 om de gele rand weg te laten, en zou de engine
  laten overstappen op een Windows-SDK-doel met een projectie van zo'n 23 MB (niet officieel
  gemeten). Een terugval met Windows.Graphics.Capture is een later idee.
- **Eén duplicatie per monitor, elk een eigen beeld.** Daarmee doen we het beter dan Hyperion en
  HyperHDR voor de eis van twee WLED's met elk een eigen scherm: geen breed samengevoegd beeld,
  monitoren met een andere resolutie of verversing lopen los van elkaar, en een monitor die
  wegvalt, raakt de andere niet. Het Direct3D-apparaat maken we op de videokaart waar de monitor
  aan hangt (anders `DXGI_ERROR_UNSUPPORTED`). Windows staat per sessie hooguit vier programma's
  toe die tegelijk dupliceren; draaien OBS of Hyperion mee, dan kan dat op zijn.
- **Verkleinen met `GenerateMips`, zoals HyperHDR.** De textuur met mipmaps heeft de vlaggen render
  target, shader resource en `GENERATE_MIPS` nodig, anders gebeurt er stil niets. Alleen een klein
  mipniveau (bijv. 1920 × 1080 → niveau 5, 60 × 33) gaat naar de CPU: een paar KB per beeld.
- **Alleen SDR.** Beide monitoren staan in SDR (V2), dus deel 3 vraagt alleen BGRA8, zoals
  Hyperion. Op een HDR-monitor zet Windows het beeld dan om en kan het flets zijn. Opnemen in FP16
  met een shader die omzet naar SDR, zoals HyperHDR, is een later idee (staat in `docs/ideas.md`).
- **Kleur per LED zoals HyperHDR:** het gemiddelde van de rechthoek in lineair licht, met 150 ms
  vloeiing. Dominante kleur en zwarte balken zijn latere ideeën.
- **Fouten zoals Hyperion:** `ACCESS_LOST` en `INVALID_CALL` opnieuw opzetten, `ACCESS_DENIED`
  (UAC-vraag) elke 2 s opnieuw proberen, `DEVICE_REMOVED` een nieuw apparaat. Geen nieuw beeld
  betekent het vorige houden.
- **Interop:** CsWin32 maakt bij het bouwen alleen de COM-interfaces die we gebruiken, zonder pakket
  dat meegaat. Vortice.Direct3D11 en Vortice.DXGI zijn het alternatief: klein (~1,5 MB), bijgehouden
  en voor .NET 10. Silk.NET en TerraFX zijn te groot voor wat we nodig hebben.
- **In de engine of in een eigen proces.** Niemand noemt wat een Direct3D-apparaat aan geheugen
  kost; dat moet de meting uitwijzen. De regel staat vast: de engine blijft altijd onder de 60 MB
  (V3), anders een eigen proces. Voorlopig is het een eigen proces (zie deel 2). Het apparaat krijgt
  `D3D11_CREATE_DEVICE_PREVENT_INTERNAL_THREADING_OPTIMIZATIONS`, zodat de driver (bij NVIDIA
  gezien) geen eigen threadpool start.

### Deel 2 – Meting schermopname (`schermsync-meting`)

**Opdracht:** Bouw een klein proefprogramma in `Ai-work\adhoc\BuurmansRgb\` (niet in de repo) met
de aanpak hierboven: per monitor een duplicatie via `DuplicateOutput1` (BGRA8), verkleinen met
`GenerateMips` en alleen een klein mipniveau terug naar de CPU. Bouw het met CsWin32; lukt dat
niet binnen een dag, dan met Vortice.

De meting draait op de pc met de twee monitoren, en dat is niet de ontwikkel-pc (V19): de agent
levert het proefprogramma als zelfstandige exe (self-contained, geen .NET nodig) met een
meetscript, en de gebruiker draait dat zelf en levert de uitvoer aan. Het script schrijft alles
naar één tekstbestand en vraagt de gebruiker met korte stappen om de situaties hieronder na te
spelen. Op de ontwikkel-pc test de agent alleen dat het programma werkt (één monitor is genoeg).

Wat het meet, elke monitor opgenomen op 30 en 60 fps:

- CPU, GPU en working set, en vooral wat het maken van het Direct3D-apparaat kost aan geheugen
  (private working set voor en na); en hoeveel daarvan terugkomt als je het apparaat weer
  opruimt;
- vertraging van beeld tot kleur (bijv. een venster dat wisselt van zwart naar wit en de tijd tot
  het kleine beeld wit is);
- gedrag bij een game op volledig scherm (ook op Windows 11 24H2, waar OBS problemen meldt), bij
  een UAC-vraag, bij het wisselen van resolutie en bij een monitor die uit of los gaat;
- een video met DRM (zwart beeld);
- hoe we een monitor stabiel herkennen na een herstart of als Windows de nummers wisselt (het
  apparaatpad van `DisplayConfig`, niet `\\.\DISPLAY1`), en hoe we hem een leesbare naam geven.

Kies op basis daarvan: (a) CsWin32 of Vortice; (b) de opname **in de engine** of in een **eigen
proces** dat de engine alleen start zolang het effect Scherm aan staat en dat de kleine beelden via
een pipe aan de engine geeft (zoals de instellingen-app een apart proces is). De regel (V3): blijft
de engine met Direct3D erin onder de 60 MB, dan in de engine; anders een eigen proces met een
budget van < 80 MB en < 3 % van één kern. Verwachting vooraf: een eigen proces.

**Acceptatie:**

- [ ] Proefprogramma en meetscript geleverd; de gebruiker heeft ze op de pc met twee monitoren
  gedraaid
- [ ] Metingen en keuze (a) en (b) met reden in `ontwikkelaars.md` onder "Metingen"
- [ ] Bewezen dat twee monitoren tegelijk elk hun eigen beeld leveren, ook met een verschillende
  resolutie of verversingsfrequentie
- [ ] Wat met een game op volledig scherm en DRM wel en niet werkt, staat erbij; wat niet werkt en
  later kan, gaat naar `docs/ideas.md`
- [ ] Deel 3 hieronder bijgewerkt met de keuze

**Voorlopige keuze (23-12-2026), nog te bevestigen met de meting op de pc met twee monitoren:**

- **(a) CsWin32.** Het proefprogramma is er helemaal mee gebouwd, met beide monitoren tegelijk, en
  er gaat geen pakket mee.
- **(b) Een eigen proces.** Op de ontwikkel-pc (Intel UHD 630, twee monitoren van 1920 × 1080)
  voegt Direct3D met de opname 41,7 MB toe. In de engine zou dat naar schatting 85 MB worden, boven
  de 60 MB van V3; het eigen proces bleef daar met 67,7 MB en 0,60 % van één kern binnen zijn
  budget. Een pc met een losse videokaart kan andere cijfers geven.

Het proefprogramma en het meetscript zijn klaar en draaien op de ontwikkel-pc. Wat nog open staat
(vertraging, games, UAC, resolutie, DRM), komt uit de meting van de gebruiker. Valt de keuze dan
anders uit, dan hoeft alleen wat achter `IScreenFrameSource` zit te veranderen.

### Deel 3 – Schermsync (`schermsync`)

**Opdracht:** Bouw de schermopname volgens de keuze van deel 2 en het effect **Scherm**. Per
monitor die door minstens één apparaat gevolgd wordt, loopt één opname die steeds het laatste
kleine beeld (`ScreenFrame`) klaarzet. Het effect Scherm op een apparaat heeft een
`ScreenLayout`: welke monitor, hoeveel LED's boven, rechts, onder en links, de hoek waar LED 1
zit, met of tegen de klok in, een gat onderaan (voet van de monitor) en de diepte van de rand die
telt (standaard 10 % van het beeld). `ScreenMapper` maakt daar per frame een kleur per LED van
(het gemiddelde van zijn stuk rand in lineair licht, zoals HyperHDR);
`ScreenSyncEffect` vloeit dat met een tijdconstante (standaard 150 ms) zodat het niet flikkert, en
zet bijna-zwart op zwart. Helderheid, pauze en aan en uit van de engine gelden zoals bij elk
effect.

De tegel Scherm staat op Kleur alleen bij een WLED, ook de gesimuleerde (V14, V18). In deze fase
staat de indeling in `settings.json` bij de verlichting van het apparaat (onder `screen`); de
engine pikt een wijziging daar live op, zodat je de sync al met de hand kunt instellen en testen.
Op de pagina Kleur kies je alleen het effect en de monitor; de editor komt in deel 4 (V11). Een
gedeelde scène met Scherm werkt op een andere pc zoals elk apparaat: een WLED die er niet is, telt
niet; een monitor die er niet is, maakt de WLED zwart met de melding hieronder (V21).
De engine begint en stopt de opname zelf: bij het eerste apparaat met Scherm, bij het laatste dat
het verlaat, bij pauze en hervatten. Een monitor die weg is: de apparaten die hem volgen worden
zwart, met een melding in de app ("Monitor 'DELL U2723QE' niet gevonden"); komt hij terug, dan
gaat het vanzelf weer. Opname kwijt (game, UAC, resolutie): opnieuw beginnen zonder melding,
volgens de foutafhandeling onder "Hoe Hyperion en HyperHDR het scherm opnemen".

**Acceptatie:**

- [ ] Twee WLED's op twee monitoren volgen elk hun eigen scherm: een rood venster op monitor 1 en
  een blauw op monitor 2 kleurt alleen de strip van die monitor, aan de kant waar het venster staat
- [x] Twee apparaten op dezelfde monitor gebruiken één opname
- [x] De tegel Scherm staat alleen bij WLED's (ook de gesimuleerde), niet bij andere apparaten
- [ ] De engine blijft met Scherm aan onder de 60 MB; met een eigen proces haalt dat proces zijn
  budget (< 80 MB, < 3 % van één kern met twee monitoren op 30 fps)
- [x] Geen apparaat met Scherm, of gepauzeerd of vergrendeld: er loopt geen opname (geen
  Direct3D-apparaat, geen eigen proces)
- [ ] Resolutie wisselen, een game op volledig scherm starten en stoppen en een monitor uit- en
  aanzetten: de sync gaat daarna vanzelf verder
- [x] Scènes bewaren en laden het effect Scherm met de indeling; een scène "Ambilight" kan beide
  WLED's tegelijk aanzetten
- [x] Tests zonder scherm: `ScreenMapper` met vaste beelden (elke zijde, beginhoek, richting,
  gat, ongelijke aantallen), vloeiing met een nepklok, starten en stoppen van de opname, 0
  allocaties per frame in het effect
- [x] Gemeten en genoteerd: CPU en geheugen van de engine (en van het eigen proces) met twee
  monitoren op 30 en 60 fps; de engine blijft zonder Scherm binnen het prestatiebudget
- [x] `handleiding.md` (Scherm gebruiken, de indeling in `settings.json` tot deel 4, wat niet
  werkt: DRM, een monitor in HDR-stand), `ontwikkelaars.md` en de README (één regel en een
  schermafbeelding) bijgewerkt

Gebouwd op de branch `schermsync`, met de opname in een eigen proces, en getest op de ontwikkel-pc:
de echte engine en het echte opnameproces, twee monitoren van 1920 × 1080 en twee nep-WLED's van 120
LED's. Beide strips kregen kleuren van hun eigen monitor. Het opnameproces stopte bij uitzetten, bij
een nagebootste vergrendelmelding en als de engine hard gestopt werd, en kwam na een crash vanzelf
terug. Een scène zette beide strips weer op Scherm, elk op zijn eigen monitor.

De meting (`ontwikkelaars.md`, "Metingen") met twee monitoren op 30 fps en de app dicht: engine
0,64–0,99 % van één kern en hooguit 39 MB, opnameproces 0,52–0,82 % en 66 MB. Dat past in het
budget, maar de schermen stonden meestal stil, dus met een film of game kost het opnameproces meer.

Drie criteria staan nog open, omdat ze de echte opstelling thuis vragen (stappen in
`ontwikkelaars.md` onder "Scherm"):

- **Rood en blauw venster op twee WLED's:** getest met nep-WLED's en in `ScreenMapperTests`, niet
  met een echte strip.
- **Geheugen en CPU:** gehaald op de ontwikkel-pc, nog niet gemeten op de pc met de twee
  monitoren. Twee strips op één monitor met een verbonden app kwam op 59,8 MB, maar 0,2 MB onder de
  grens. Meet dat geval apart en vink het criterium alleen daarop af.
- **Resolutie, game, monitor uit en aan:** het herstel is alleen getest met een nepopname, ook als
  de monitoren intussen een ander nummer kregen, niet met een echte onderbreking.

### Deel 4 – Indeling instellen in de app (`schermsync-indeling`)

**Opdracht:** Bij het effect Scherm op de pagina Kleur een editor voor de indeling volgens
`design/DESIGN.md`: een rechthoek als monitor met de LED's eromheen, − en + per zijde, de
beginhoek en richting, het gat onderaan, de diepte als schuif en de vloeiing als keuze uit
**Vlot**, **Normaal** en **Rustig** (bijv. 80, 150 en 300 ms; Normaal is de standaard). Meer
knoppen komen er niet (V15): gemiddelde in lineair licht en bijna-zwart op zwart liggen vast, en
kleurcorrectie is een later idee. Wat over is of tekortkomt ten
opzichte van het LED-aantal staat er direct bij ("Nog 6 LED's niet ingedeeld"). Twee hulpmiddelen
om de strip te vinden: **LED 1 laten oplichten** (de eerste LED wit, de rest donker, en daarna
een LED die langs de strip loopt, zodat je beginhoek en richting ziet) en **Monitoren
herkennen** (een groot nummer op elk scherm, zoals Windows dat doet). Het voorbeeld van de app
toont de LED-kleuren rond de rechthoek, nooit het schermbeeld zelf.

**Acceptatie:**

- [x] De indeling van beide WLED's is helemaal in de app in te stellen, zonder `settings.json`
- [x] Een wijziging is binnen 100 ms op de strip te zien
- [ ] Met LED 1 laten oplichten en Monitoren herkennen kan iemand zonder uitleg de juiste
  beginhoek, richting en monitor kiezen (handtest door de gebruiker)
- [x] Met het toetsenbord en een schermlezer te bedienen, zoals de rest van de app
- [x] Tests voor het viewmodel van de editor; schermafbeelding in `docs/images/` en
  `handleiding.md` bijgewerkt

Gebouwd op de branch `schermsync-indeling` en getest zonder echte strip:

- **100 ms:** gemeten met de echte engine en een nep-WLED op dezelfde pc, van de aanroep in de
  engine tot het pakket met de nieuwe kleuren: mediaan ongeveer 31 ms, hoogste 47 ms (27
  wijzigingen). De weg van de app naar de engine, de wifi en de WLED zelf komen daar thuis nog bij.
- **Toetsenbord en schermlezer:** nagekeken via Tab, de pijltjes en UI Automation in de tests, niet
  met Verteller zelf beluisterd.

Eén criterium staat nog open, want het is de handtest (stappen in `ontwikkelaars.md` onder
"Scherm"): **de juiste hoek, richting en monitor kiezen zonder uitleg.** Getest is dat de eerste LED
en de lopende LED in de goede volgorde naar een nep-apparaat gaan, en dat elk nummer op de plek van
zijn eigen monitor staat, met het venster verborgen, op twee monitoren van 100 %. Niet getest: een
echte strip, en monitoren met een verschillende schaal.

Later erbij (`scherm-kleurcorrectie`), na de test thuis: de schuif **Kleurkracht**, in afwijking van
V15. Op de echte strips was groen op het scherm bijna wit: WLED zet live kleuren standaard zonder
gamma op de LED's. De gamma van WLED zelf (2.8) gaf goede kleuren maar te weinig licht, daarom laat
BuurmansRgb de felste kleur van elke LED gelijk en verlaagt het alleen de andere twee.

### Deel 5 – WLED zoeken op het netwerk (`wled-zoeken`)

**Opdracht:** In het venster "WLED toevoegen" van deel 1, naast het adresveld, een knop
**Zoeken** die WLED's op het lokale netwerk vindt via mDNS (WLED meldt zich als `_wled._tcp`;
nakijken op een echt apparaat). Het deel blijft in het plan (V7), ook al werkt een `.local`-naam
of een vast IP-adres zonder zoeken. Het zoeken gebeurt in de
instellingen-app, alleen als je op de knop drukt, zodat de engine geen multicast hoeft te
ontvangen. Gevonden apparaten die nog niet zijn toegevoegd, staan in een lijstje met
**Toevoegen**. Het adres dat bewaard wordt, is de hostnaam (`<naam>.local`) of het IP-adres, naar
keuze.

**Acceptatie:**

- [ ] Beide WLED's thuis worden gevonden en zijn met één klik toe te voegen
- [x] Een vraag van de Windows Firewall bij het zoeken is uitgelegd in `handleiding.md`, of
  blijft weg
- [x] Tests met een nep-mDNS-antwoord

Gebouwd op de branch `wled-zoeken` en getest met nagebootste antwoorden op de eigen pc, niet met een
echte WLED en niet op een echt netwerk:

- **Naam of IP-adres:** de naam (`<naam>.local`) is de standaard, het IP-adres de andere keuze.
- **Windows Firewall:** dat Windows antwoorden op een eigen multicastvraag standaard 3 seconden
  doorlaat, staat in de documentatie van Microsoft. Dat er geen vraag in beeld komt, is een
  verwachting (de app opent geen vaste poort), niet met een echte zoekopdracht gezien. Daarom staat in
  `handleiding.md` ook wat je doet als de vraag toch komt.

Eén criterium staat nog open: **beide WLED's thuis vinden en met één klik toevoegen** (stap 9 van
"WLED" in `ontwikkelaars.md`). Dat WLED zich meldt als `_wled._tcp`, is nagekeken in de broncode van
WLED, nog niet op een echt apparaat.

### Risico's van dit plan

| Risico | Gevolg | Aanpak |
| --- | --- | --- |
| Direct3D in de engine | Geheugen van de engine boven het budget, ook na het stoppen van de opname | Voorlopig opgelost met een eigen proces dat alleen draait met het effect Scherm; de meting op de pc met twee monitoren moet dat nog bevestigen |
| Game op volledig scherm of UAC-vraag | Desktop Duplication verliest de opname (`ACCESS_LOST`) | Opnieuw beginnen; in deel 2 per situatie vastleggen wat werkt |
| Beschermde video (DRM) | Zwart beeld, strip gaat uit | Niet op te lossen; uitleggen in `handleiding.md` |
| Monitor in HDR-stand | Kleuren flets of te fel | Beide monitoren thuis staan in SDR (V2); de handleiding noemt het, tonemapping is een later idee |
| Wifi | Haperen of een gemist frame | UDP verdraagt een gemist pakket; vloeiing dempt het; aanraden: de WLED op 2,4 GHz met goed bereik of ethernet |
| Stroombegrenzing van WLED (ABL) | Bij veel wit dimt de strip zelf | Uitleggen; geen eigen begrenzing in de engine |
| Eigen helderheid van WLED | De strip is dubbel gedimd | Handtest in deel 1; telt hij mee, dan bij verbinden op 100 % (V13, V17) |
| WLED-instellingen | "Receive UDP realtime" uit of een andere poort | `udpport` uit `/json/info`; een melding als WLED niet in realtime gaat (`live` in `/json/info`) |
| Iets anders stuurt de WLED ook (Hyperion, SignalRGB, Home Assistant) | Kleuren springen heen en weer | De handleiding zegt: één programma per WLED. Herkennen is een later idee (V20) |
| Monitornummers van Windows wisselen | Strip volgt het verkeerde scherm | Monitor herkennen aan zijn apparaatpad, niet aan het nummer (deel 2); na elk verlies van de opname opnieuw opzoeken (deel 3) |
| Meting niet op de ontwikkel-pc | De agent kan de cijfers niet zelf halen | Proefprogramma als zelfstandige exe met meetscript; de gebruiker draait het (V19) |

### Besluiten (doorgelopen met de gebruiker op 21-12-2026)

1. De WLED's hangen aan wifi of ethernet; USB (Adalight) is een later idee (V1).
2. Beide monitoren staan in SDR; HDR is een later idee (V2).
3. De engine blijft altijd onder de 60 MB; anders komt de opname in een eigen proces met een eigen
   budget (V3).
4. Andere apparaten het scherm laten volgen is een later idee (V4).
5. De WLED-provider zit in de engine en stuurt alleen; de engine luistert niet op het netwerk (V5).
6. Een WLED voeg je toe op de pagina Apparaten, met de link "WLED toevoegen" (V6).
7. Zoeken op het netwerk blijft als deel 5 (V7).
8. Stopt de engine, dan gaat de WLED na 2 s terug naar zijn eigen effect (V8).
9. Uit en "Alles uit" sturen zwart en houden dat vast (V9).
10. Het effect heet Scherm (V10).
11. Deel 3 eerst met de indeling in `settings.json`, de editor in deel 4 (V11).
12. Een WLED die niet bereikbaar is, blijft als grijze kaart op Apparaten, met alleen Weghalen;
    hij telt niet mee bij Hele huis en staat niet op Kleur; alleen voor WLED (V12, V16).
13. De helderheid in de WLED gaat bij verbinden op 100 %, maar alleen als de handtest laat zien
    dat hij meetelt, en wordt niet teruggezet (V13, V17).
14. Scherm staat alleen bij WLED-apparaten (V14).
15. De editor heeft diepte en vloeiing (Vlot, Normaal, Rustig) als knoppen (V15).
16. Er komt een gesimuleerde WLED bij de nep-apparaten (V18).
17. De meting van deel 2 draait de gebruiker op de pc met twee monitoren (V19).
18. Herkennen dat een ander programma de WLED aanstuurt, is een later idee (V20).
19. Een gedeelde scène met Scherm werkt zoals bij elk apparaat (V21).

Nog te weten voor de handtest van deel 3 en 4: hoeveel LED's elke strip heeft en of ze rond alle
vier de zijden lopen of een gat bij de voet hebben.

## Risico's en aandachtspunten

Het grootste risico is fabrikantsoftware die tegelijk dezelfde LED's aanstuurt; sluit die af voordat je test.

| Risico | Gevolg | Aanpak |
| --- | --- | --- |
| iCUE, Armoury Crate, Synapse, G Hub, Mystic Light draaien mee | Flikkeren, kleuren springen terug | Uitschakelen of autostart uitzetten; wat thuis uit moet, staat in `docs/hardware.md`. De app meldt ze in de statusregel (`conflict-melding`; G HUB sinds #143) |
| Moederbord, RAM en GPU gaan via SMBus | OpenRGB heeft eenmalig adminrechten en een low-level driver nodig | De installer zet OpenRGB als service onder LocalSystem en de driver PawnIO neer (taak 9, `docs/installatie.md`); BuurmansRgb zelf blijft zonder admin |
| Anti-cheat in sommige games | Low-level hardwaretoegang kan gemarkeerd worden | Geldt voor OpenRGB en de driver PawnIO, niet voor BuurmansRgb; wat bekend is per anti-cheat staat in `docs/installatie.md` ("Games met anti-cheat") |
| Apparaat niet ondersteund door OpenRGB | Geen aansturing mogelijk | Check de supported-devices-lijst van OpenRGB; headsets zijn het vaakst niet ondersteund. Thuis ziet OpenRGB de videokaart niet en de G733 niet altijd (`docs/hardware.md`) |
| Apparaten resetten na slaapstand | Standaard fabriekseffect na hervatten | De engine past na `PowerModeChanged.Resume` alles opnieuw toe, kort na het ontwaken en nog een keer later (`ResumeRestorer`); thuis gezien op moederbord, G213 en G502, niet bevestigd op de G733 |
| OpenRGB SDK-protocolversie wijzigt | Verbinding of functies vallen weg | `OpenRGB.NET` en OpenRGB samen bijwerken; de engine logt de protocolversie bij verbinden (`engine.log`) |
