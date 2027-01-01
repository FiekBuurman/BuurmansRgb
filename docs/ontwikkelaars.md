# Voor ontwikkelaars

Bouwen, starten en testen, de installer, en hoe BuurmansRgb van binnen werkt. Hoe je de app
gebruikt, staat in de [handleiding](handleiding.md); het plan en de stand per taak in
[bouwplan.md](bouwplan.md).

## Bouwen, starten en testen

Nodig: Windows 10/11 en de .NET 10 SDK. Voor echte hardware ook OpenRGB met de SDK-server aan
(zie "OpenRGB koppelen" in de [handleiding](handleiding.md#openrgb-koppelen)); zonder OpenRGB
werkt alles met gesimuleerde apparaten.

Open `BuurmansRgb.slnx` in Visual Studio 2026, of vanaf de commandline:

```bash
dotnet build BuurmansRgb.slnx -warnaserror
dotnet test --solution BuurmansRgb.slnx
```

Engine en instellingen-app bouwen allebei naar `artifacts/app/<Debug|Release>/`, zodat de
engine de instellingen-app naast zich vindt. Bouw dus eerst de hele solution; alleen de engine
bouwen neemt de instellingen-app niet mee. De instellingen-app draait zonder tiered compilation
(`TieredCompilation` uit in `BuurmansRgb.UI.csproj`): .NET compileert elke methode één keer,
in plaats van eerst snel en later nog eens geoptimaliseerd, en dat scheelt 8–17 MB working set
(zie "Metingen"). Elke `dotnet publish` van de app, met de installer of zonder, compileert hem
vooraf met ReadyToRun (`PublishReadyToRun`), zodat hij bijna even snel start als met tiered
compilation (~0,15 s later bruikbaar); een gewone build heeft dat niet en staat 0,2–0,7 s later
klaar. Elke restore zou de pakketten voor ReadyToRun halen als het altijd aanstond, dus staat
`PublishReadyToRun` alleen aan als `dotnet publish` loopt (`_IsPublishing`, ook bij de restore van
die publish): een gewone `dotnet build` of `dotnet test` haalt geen extra pakketten en kan offline
met wat er al in de NuGet-cache staat; de pakketten voor ReadyToRun haalt pas de eerste publish
(zie "Installer bouwen en testen"). Alleen de eigen DLL van de app en `CommunityToolkit.Mvvm`
krijgen die code (`ReadyToRunAssemblies`): de app komt in dezelfde map als de engine, en de DLL's
die de engine ook laadt (Contracts, Core, StreamJsonRpc, MessagePack en de rest) blijven gelijk
aan die van de engine zelf (zie "Metingen"). Daarna:

```bash
dotnet run --project src/BuurmansRgb.Engine   # engine met tray-icoon
dotnet run --project src/BuurmansRgb.UI       # instellingen-app los (of via het tray-menu)
```

Zonder OpenRGB staan er dertien gesimuleerde apparaten klaar, zie "Instellingen" in de
[handleiding](handleiding.md#instellingen).

Dezelfde twee commando's draait GitHub ook: `.github/workflows/build.yml` bouwt en test de
solution op een Windows-runner bij elke pull request naar `main` en bij elke push naar `main`, met
de .NET-versie uit `global.json`, zodat een pull request een groene of rode check krijgt voordat
hij gemerged wordt. Een nieuwe push naar dezelfde pull request breekt de lopende run af. De
testresultaten staan op GitHub bij **Actions → de run → Artifacts → testresultaten**, ook als een
test faalt: één TRX-bestand per testproject, `<project>.trx`, via `-p:TrxReport=true` uit
`tests/Directory.Build.props` (een kale `--report-xunit-trx` van xUnit noemt de bestanden naar
gebruiker, machine en tijdstip, en dan zie je niet welk bestand bij welk project hoort). Lokaal
werkt dat ook: `dotnet test --solution BuurmansRgb.slnx -p:TrxReport=true` zet ze in `TestResults/`
in de map waar je het draait (in `.gitignore`), en met `--results-directory <map>` erbij komen ze
in een map naar keuze. Deze workflow bouwt geen installer en
publiceert niets; dat doet `release.yml` apart (zie "Een release maken").

## Projecten

| Project | Wat erin zit |
| --- | --- |
| `BuurmansRgb.Core` | Modellen (`RgbColor`, `RgbDevice`, `RgbZone`, `LedMatrix`), de plekken van de LED's (`LedPlaces`, `WideKeys`), `IDeviceProvider`, `IEffect`, `IDirectedEffect`, `ServerStatus`, en voor Scherm het kleine schermbeeld en de indeling (`ScreenFrame`, `ScreenLayout`, `ScreenMonitor`) met `IScreenFrameSource`; geen hardware, UI of IPC |
| `BuurmansRgb.Effects` | De effecten, tijdgebaseerd, schrijven in een buffer die de engine hergebruikt; voor Scherm rekent `ScreenMapper` een beeld om naar een kleur per LED en laat `ScreenSyncEffect` die vloeien |
| `BuurmansRgb.Contracts` | Het contract tussen engine en app: `IEngineApi`, de DTO's en de opzet van pipe en StreamJsonRpc, en de regels die beide kanten delen (`ProgramNames`, de grenzen en de code van een gedeelde scène: `SharedFiles`, `ShareCode`) |
| `BuurmansRgb.Platform` | Wat engine en app als Windows-proces delen, los van het contract: één instantie per sessie (`SingleInstance`, met `CommandMailbox` voor de opdrachten van een tweede start), `FileLog`, `DataFolder`, `ProcessImageName` en `ShellLauncher`; kent `Core` en `Contracts` niet |
| `BuurmansRgb.Providers.Simulated` | De gesimuleerde apparaten |
| `BuurmansRgb.Providers.OpenRgb` | De koppeling met de SDK-server via OpenRGB.NET |
| `BuurmansRgb.Providers.Wled` | De WLED's van `wledDevices`: `/json/info` via HTTP (`WledClient`, `WledInfo`, `WledAddress`), de kleuren als DNRGB via UDP (`WledPacket` schrijft een pakket, `WledFrame` houdt het laatste frame als kant-en-klare pakketten voor de keepalive, `UdpWledSender` verstuurt), en `WledDeviceProvider` met keepalive, de vraag per WLED (elke 2 min, elke 30 s zolang hij weg is, en binnen 30 s na slaapstand via `IRestorableDeviceProvider`, bij een handmatige pauze pas nadat die eindigt) en proberen, toevoegen en weghalen (`WledCheck`); kent alleen `Core`, zonder NuGet-pakketten |
| `BuurmansRgb.Screen` | Wat de engine en het opnameproces delen: de berichten over de pipe (`FollowCommand`, `FrameMessage`), de monitoren van DisplayConfig (`DisplayTargetReader`, ook voor de nummers van de instellingen-app) en het jobobject (`ChildProcessJob`) |
| `BuurmansRgb.Capture` | Het opnameproces (WinExe zonder venster): Desktop Duplication en Direct3D 11 per gevolgde monitor. De engine start en stopt het; los starten doet niets |
| `BuurmansRgb.Engine` | Tray, render-loop, IPC-server, opslag, scènes, pauzeren (WinExe met WinForms) |
| `BuurmansRgb.UI` | De instellingen-app (WPF, CommunityToolkit.Mvvm) |

Pakketversies staan centraal in `Directory.Packages.props`; `nuget.config` gebruikt alleen
nuget.org. `MessagePack` is vastgepind op een versie zonder bekend lek, omdat StreamJsonRpc
een oudere meebrengt. `BuurmansRgb.Screen` en `BuurmansRgb.Capture` maken hun Windows-aanroepen met
CsWin32 (`NativeMethods.txt`); dat pakket is er alleen bij het bouwen en gaat niet mee. UI-teksten
staan in `src/BuurmansRgb.UI/Resources/Strings.resx` en
`src/BuurmansRgb.Engine/Resources/Strings.resx`; de namen van de gesimuleerde apparaten en hun zones in
`src/BuurmansRgb.Providers.Simulated/Resources/Strings.resx`.

### Namen: profiel, scène en apparaat

- **Profile** is het opgeslagen record, in Contracts en de Engine (`Profile`, `ProfileLibrary`,
  `ProfilesFile`, `profiles.json`, de `…Profile…`-methoden en -events van `IEngineApi`).
- **Scene** is wat de gebruiker ziet: UI-teksten, Strings-sleutels (`Scene*`) en de types die de
  scène zelf beschrijven (`SceneNames`, `SceneAutomation`, `SceneDevices`, `ProfileLibrary.SceneNames`,
  `TrayPresenter.LoadScene`).
- **Lamp\*** in de code is de pagina "Apparaten" (besluit bouwplan #75). Geen grote hernoeming: die
  botst met `DeviceItem` en raakt AutomationIds.
- Wat over de lijn of op schijf gaat, blijft zoals het was: RPC-methodenamen, JSON-propertynamen,
  command-line-argumenten, `Local\BuurmansRgb.Engine*`, `AutomationProperties.Name` en `AutomationId`
  (ook `ProfileAutomationError`). Een C#-type hernoemen verandert die niet: de DTO's hebben geen
  type-discriminator.
- Aan de Engine-kant heet het wijzigen van een telling `Change…` en op de lijn `SetZoneCountAsync`.

### Mappen en namespaces

- **Engine** (`src/BuurmansRgb.Engine`): `Lighting/Rendering/` (`LightingController`, de render, de
  animatielus, het effectenoverzicht), `Lighting/Zones/` (LED's tellen en zonelengtes),
  `Lighting/CustomEffects/` (de bibliotheek, de spelers en `JsonCustomEffectStore`),
  `Lighting/Devices/` (uitvoer per apparaat, LED-kleuren, de laag, het schakelen van de
  gesimuleerde apparaten); `Settings/Json/` (het model van `settings.json` en `profiles.json`,
  de converters en `JsonSettingsStore`), `Settings/Backup/` (export en import), `Settings/Files/`
  (de map, de bestandswachter en het herladen); `ScreenCapture/` (het opnameproces starten, bewaken
  en lezen, voor het effect Scherm); `Interop/` (`ForegroundHook`, `MessageOnlyWindow`,
  `MemoryTrimmer`).
- **UI** (`src/BuurmansRgb.UI`): `ViewModels/Devices/`, `Color/`, `Scenes/`, `Settings/` en
  `Shared/` (`UiText`, `KeyCapText`, `EnumOption`, `ReentrancyGuard`, `UiThread`); de view
  models van het venster zelf (`MainViewModel`, `NavigationViewModel`, `EngineSession`, de
  statusregel) staan in `ViewModels/`. In `Views/` staan de eigen controls in `Controls/` (ook
  `LedPreviewView` en `DecorativeText`), en verder `Converters/`, `Layout/` en `Automation/`;
  een view met XAML staat in `Views/` of `Views/Pages/`. De attached behaviors (focus, Enter,
  schuiven), de thema- en tekstgroottehulpen en een paar kleine hulpklassen (`DeviceIcons`,
  `Corners`, `VisualTreeSearch`, `WindowFrame`, `ResourceOverlay`) blijven bewust los in
  `Views/`.
- **De namespaces volgen de mappen niet.** Een bestand in `Lighting/Rendering/` heeft
  `namespace BuurmansRgb.Engine.Lighting`, een bestand in `ViewModels/Scenes/`
  `BuurmansRgb.UI.ViewModels`, enzovoort. Zo bleven `xmlns:vm` in de XAML en alle tests gelijk.
  Zet een nieuw bestand in de map die bij het onderwerp past en geef het de namespace van zijn
  buren (uitzondering: `JsonCustomEffectStore` houdt `BuurmansRgb.Engine.Settings`); maak geen
  namespace per map. `.editorconfig` zet IDE0130 uit voor Engine en UI, zodat "Sync namespaces"
  ze niet terugzet; in de andere projecten volgen de namespaces de mappen wel en blijft IDE0130
  aan.
- Een XAML-bestand of een `.resx` verhuis je niet zomaar: de pack-URI's en de resourcenamen
  hangen van de map en de namespace af.

## Tests

Tests gebruiken xUnit v3 op Microsoft.Testing.Platform (ingesteld in `global.json`) en draaien
zonder hardware. Per project een testproject in `tests/`. Helpers die elk testproject gebruikt
(`Allocations`, `Eventually`, `TestColors`, `TestCancellation`, `TestTimeouts`, `UseCulture`,
`UseUICulture`, `TempDirectory` en `RepoFiles`) staan in `tests/Shared`;
`tests/Directory.Build.props` bouwt ze mee. De OpenRGB-server in het geheugen
(`FakeOpenRgbConnector`, `InMemoryOpenRgb`) staat in het hulpproject
`tests/BuurmansRgb.Providers.OpenRgb.Testing`, zonder eigen tests; daarnaast is er een kleine
SDK-server op een loopback-socket (`OpenRgbTestServer`, in `BuurmansRgb.Providers.OpenRgb.Tests`).
De nep-WLED staat in het hulpproject `tests/BuurmansRgb.Providers.Wled.Testing`, ook zonder eigen
tests: `FakeWled.Start(naam, mac, ledCount)` start op 127.0.0.1 een HTTP-server voor
`/json/info` en `/json/state` en een UDP-ontvanger, met `Host` (adres met poort, zoals je het in
`wledDevices` zet), `Packets` (de ontvangen pakketten), `Requests`, en `IsReachable` en `IsWled`
om hem te laten zwijgen of als iets anders te laten antwoorden. `TestWledProviders.Create` maakt
er een `WledDeviceProvider` bij die echt via UDP stuurt, op de klok van de test.
Voor Zoeken in "WLED toevoegen" bouwt `MdnsPacket` (in `BuurmansRgb.UI.Tests`) een mDNS-antwoord op,
ook een kapot, stuurt `FakeMdnsResponder` het op 127.0.0.1 terug, en geeft `FakeWledFinder` het
viewmodel een vaste lijst. Geen test stuurt iets het netwerk op.
Voor het effect Scherm speelt `FakeScreenFrameSource` (`tests/Shared`) de monitoren en hun beeld,
`FakeCaptureProcessStarter` het opnameproces en `FakeMonitorCapture` de opname zelf. Geen test heeft
een echt scherm nodig.

Wacht in een test op een signaal, niet op een vaste pauze: `Eventually.TrueAsync` wacht tot iets
waar is, `Eventually.StableAsync` tot een teller niet meer verandert. Een pauze gevolgd door
`Assert.False(task.IsCompleted)` kan alleen ten onrechte groen blijven, nooit rood worden; zet
daar een commentaar bij. Zet de regio-instelling (getal- en datumnotatie) van een test met
`using var culture = new UseCulture("nl-NL")` en de taal van de resx-teksten met
`using var language = new UseUICulture("nl-NL")`, nooit de static `Strings.Culture`: die geldt
voor het hele proces, dus ook voor de tests die ernaast draaien.

Een test die een map nodig heeft, maakt een `TempDirectory` (`Path`, `File(naam)`) en ruimt hem
in `Dispose` op; de map wordt met een paar pogingen gewist, want Windows houdt een bestand soms
nog even vast. `RepoFiles.Root` is de map met `BuurmansRgb.slnx`, ook voor een test die
`installer/BuurmansRgb.iss` leest. Een apparaat voor de tests van de instellingen-app komt uit
`TestDevices` (`Create`, `Board()`, `Motherboard()`, `Board(argb1, argb2)`, `Strip(ledCount)`),
een moederbord voor de zonetests van de engine uit `TestBoards` (`Of(zones)`, `Board(header)`,
`BoardWith(header, second)`; `ResizableDeviceProvider.Board` bouwt erop). Een fake die meer dan
één klasse gebruikt (`FakeHighContrast`, `FakeProcessMeter`, `RecordingTrigger`, …) staat in
een eigen bestand, niet genest in een testklasse.

`EngineApiParts` geeft een testklasse van de engine in één veld de vijf delen die elke `EngineApi`
nodig heeft, op gesimuleerde apparaten, en ruimt ze in `Dispose` op; `Services with { SaveEvents = … }`
voegt toe wat een test verder nodig heeft. `EventListeners.CountEach(parts)` telt per deel de
handlers op zijn events; zo bewijzen `EngineHostListenerTests` en `EngineApiListenerTests` dat
`Dispose` alles afmeldt wat de host of de api aanmeldde.

De nep-engine, `FakeEngineApi`, staat in het hulpproject `tests/BuurmansRgb.Contracts.Testing`
(zonder eigen tests) en is er één keer, voor de RPC-tests van `BuurmansRgb.Contracts.Tests` en de
tests van de instellingen-app. Hij is in partial-bestanden verdeeld per deel van `IEngineApi`
(`FakeEngineApi.Lighting.cs`, `.Profiles.cs`, `.Options.cs`, `.Sharing.cs`, `.CustomEffects.cs`,
…); wat hij antwoordt zet een test met properties (`Devices`, `Effects`, `RescanOutcome`,
`ExportedShare`, …) en elke aanroep komt als regel in `Calls` (`"scene fade 0.25"`).
`SetGate`, `SetException` en `FailOnce` houden een aanroep vast of laten hem mislukken. In
`BuurmansRgb.UI.Tests` staan `FakeEngineConnector` en `FakeEngineConnection` in eigen bestanden.
Een view model dat met de nep-engine verbonden is, maakt een test met
`ConnectedViewModel.CreateAsync(arrange, connector, …)`: `arrange` zet de nep-engine klaar, ook
bij opnieuw verbinden, en de optionele parameters geven een klok, programma's, een klembord en
dergelijke mee. Een testklasse met eigen standaarden (zoals een vaste lijst effecten) houdt een
korte `ConnectAsync` die `CreateAsync` aanroept. Lijsten effecten die vaak terugkomen staan in
`TestEffects` (`AllEffects`, `StaticAndRainbow`, `StaticRainbowAndPerLed`, `StaticAndColorLoop`,
`StaticColorLoopAndComet`).

De viewtests van de instellingen-app draaien in een echt venster buiten beeld (`OffscreenWindow`,
op `OffscreenWindow.Offset`); `PageViews.Press` drukt er een toets zoals het toetsenbord dat doet,
en `LiveRegionCapture` vangt wat een schermlezer zou voorlezen en zet `LiveRegion` daarna terug.
Een testklasse die XAML van het thema laadt (`AppTheme.Run`, `AppTheme.Load`, of zelf met
`Application.LoadComponent` of een `ResourceDictionary` met een pack-URI als `Source`) staat in de
collectie `AppThemeCollection`, die niet parallel loopt: dat laden is niet thread-safe en faalt af
en toe als twee klassen het tegelijk doen. Een test die een bronbestand van de app leest, vindt het
met `RepoFiles` (`Root`, `AppSource`), en de XAML van de app als tekst met `AppXaml` (`Files`,
`StaticReferences`, `LineOf`).

| Onderdeel | Belangrijkste testklassen |
| --- | --- |
| Effecten en render-loop | Een klasse per effect in `BuurmansRgb.Effects.Tests` (`EffectSamples` volgt één LED door de tijd, bijv. hoe één LED van een muis pulseert; bij Fonkelen, Komeet, Scanner en Vuur ook met een lijst van kleuren: Komeet elke ronde de volgende en de staart van de vorige ronde in zijn eigen kleur, Scanner elke keer heen of terug de volgende, Fonkelen elke fonkeling één kleur uit de lijst die hij houdt, Vuur van de eerste naar de laatste kleur, en één kleur in een lijst geeft precies het beeld van vóór de lijsten, vastgelegd als LED-kleuren), `EffectMathTests` (de vaste toevalsbron van Fonkelen en Vuur: elke uitkomst even vaak, dezelfde invoer hetzelfde getal, een eigen reeks per seed), `EffectCatalogTests` (ook dat precies de effecten die `EffectIds.UsesDeviceColor` noemt, er in een andere kleur van het apparaat anders uitzien; `EffectIdsTests` voor een eigen en een onbekend effect; dat elk effect van de catalogus een rij in `EffectTraits` heeft), `EffectTraitsTests` (elke id van `EffectIds` een rij, eigen en onbekende id's), `EffectLookupsTests` (per opzoekmethode de uitkomst voor elk effect, een eigen effect en onbekende id's, zoals vóór `EffectTraits`), `SceneLookTests` (de bolletjes en de ene kleur van een scènekaart per effect) en `LightingControllerEffectTests` (elk effect zijn eigen lijst, zonder lijst de kleur van het apparaat of het warme vuur; de seed per apparaat, een FNV-1a-hash van zijn id: twee even lange apparaten fonkelen en branden bij "Hele huis" anders, en na een herstart weer hetzelfde), `FireEffectTests` (ook geen strepen om de drie LED's, en tussen twee stappen in de tijd niet vlakker dan op een stap), `AnimationLoopTests`, `LightingControllerAnimationTests` (een frame zonder verbonden app alloceert 0 bytes, met Regenboog, Fonkelen, Komeet, Scanner, Vuur en Kleurenloop, de laatste vijf ook met vier en met twaalf kleuren), `LightingControllerSpeedTests`, `EffectClockTests` |
| Instellingen | `JsonSettingsStoreTests` en `EngineSettingsTests` (ook `effectColors`: bewaren per effect, zonder lijst de standaard, na "Standaardkleuren" weer uit het bestand, een kleur die niet te lezen is, een lijst die te lang, leeg of van een ander effect is; 12 kleuren in `colorLoop` en `effectColors` gelezen, 13 de standaard), `EngineSettingsSaverTests` (ook `HoldSaves`, `Adopt` en wachten op een wijziging met de hand), `EngineHostTests`, `JsonSettingsStoreChangeTests` (een wijziging met de hand tegenover de eigen opslag, half geschreven en kapot, een bestand dat open is of weg, `SaveIfUnchanged`), `SettingsReloaderTests` (de rust na de laatste wijziging, geen pollen; met `FakeSettingsFileEvents` en een nepklok), `EngineHostReloadTests` (opties, verlichting en zonelengtes toepassen en wat de app hoort; ook twee met de echte `FileSystemWatcher` in een tijdelijke map: de eigen opslag daarna komt niet terug, en een kapot bestand verandert niets tot het weer klopt), `SettingsFileWatcherTests` (de echte watcher: met de hand, via een tijdelijk bestand en rename, een ander bestand in de map), `EffectOptionsViewModelTests` (vloeiendheid en pauzeren bij vergrendelen in de app, en wat de apparaten tijdens die pauze doen), `SwitchOptionViewModelTests` (de schakelaars voor gemiste tijden inhalen en de sneltoetsen), `EnumOptionTests` (de Nederlandse naam van een keuze in een lijst, of de Engelse zonder vertaling), `customColors` in `JsonSettingsStoreTests` (bewaren en teruglezen, zonder eigen kleuren niet in het bestand, een kleur die niet te lezen is of twee keer staat valt weg, van 14 de eerste 12), `EngineHostTests` (bij het starten de bewaarde eigen kleuren, een wijziging bewaard), `EngineHostReloadTests` (met de hand gewijzigd: toegepast, en de app hoort het) en `SettingsViewTests` (de echte pagina zonder de kaart "Opslaan": of opslaan lukte, staat in de statusregel) |
| OpenRGB | `OpenRgbDeviceMapperTests`, `OpenRgbDeviceProviderTests`, `OpenRgbNetConnectionTests`, `OpenRgbDeviceProviderStatusTests`, `OpenRgbDeviceProviderServerTests`, `OpenRgbServerWatcherTests`, `OpenRgbPacketsTests` (de kop van een pakket, de naam van de client en pakket 140 om opnieuw te zoeken), `OpenRgbDeviceProviderCpuTests` (sluit de server de verbinding, dan laat de provider hem los) |
| Gesimuleerde apparaten | `SimulatedDeviceProviderTests` (ook de Nederlandse naam van elke zone met zijn vroegere Engelse naam als id), `EngineHostTests` (`ZoneLengthsUnderTheEnglishNames_StillFitTheDutchZones`: een `settings.json` van vóór de Nederlandse namen), `SimulatedDevicesSwitchTests`, `SwitchableDeviceProviderTests`; de regel uitleg op Apparaten in `MainViewModelLampTests` (alleen gesimuleerd, gemengd, alleen echt en geen apparaten bij "Automatisch", en "Altijd" en "Nooit"; weg met een echt apparaat dat erbij komt of met "Altijd", terug als het weer alleen gesimuleerde zijn), `LampsViewModelTests` (`HasOnlySimulatedLamps`), `DeviceItemTests` (`IsSimulated`) en `LampsPageViewTests` (op de echte `LampsPage`: de regel zichtbaar en in de UI Automation-boom, zonder eigen link, zodat "Hoe komt een apparaat erbij?" de enige link naar Instellingen is, weg met een echt apparaat, "Altijd" of "Nooit"; en "Hoe komt een apparaat erbij?" met zijn tooltip over OpenRGB en Verversen, dat naar Instellingen gaat, waar de uitleg staat). OpenRGB weg na echte apparaten (`openrgb-weg`): `SimulatedDevicesSwitchTests` (echte apparaten komen en gaan en de gesimuleerde blijven weg, een nieuwe switch met `HadRealDevices` en OpenRGB niet bereikbaar toont er geen, vastgelegd in elke stand en één keer gemeld, "Altijd" houdt ze, met de hand terug op `false` tot er weer een echt apparaat is), `EngineHostTests` (`hadRealDevices` bij het starten toegepast, bewaard als een echt apparaat komt, ook uit de eerste lijst, en niet opnieuw geschreven), `EngineHostReloadTests` (met de hand; `false` met de hand terwijl er een echt apparaat is, wordt als `true` teruggeschreven), `JsonSettingsStoreTests` (lezen, alleen geschreven als `true`), `EngineApiTests` en `EngineRpcTests` (`GetHadRealDevicesAsync`, `OptionsChanged`), `MainViewModelLampTests` (welke lege staat bij welke combinatie, de staat volgt `OptionsChanged` en `DevicesChanged`, en wacht op de engine), `DeviceRescanViewModelTests` (`ReconnectButtonText`) en `LampsPageViewTests` (de kaart als lege staat met de regel en de verwijzing naar Herstarten in de UI Automation-boom, zonder eigen knop of live region; "Opnieuw verbinden" staat alleen in de statusregel en zegt daar met Verversen "Zoeken…"; de kaart komt terwijl de pagina open staat zonder zelf voorgelezen te worden, de statusregel wel; weg met een apparaat of zonder `hadRealDevices`) |
| Verversen | `OpenRgbServerWatcherTests` (de watcher stuurt pakket 140 en krijgt `DeviceListUpdated` terug), `OpenRgbDeviceProviderRescanTests` (met `FakeOpenRgbConnector` en een nepklok: een apparaat dat terugkomt staat in de lijst en krijgt zijn kleuren, geen update binnen de 5 s of een mislukte verzending geeft een nieuwe verbinding terwijl de apparaten in de lijst blijven, een verbinding die sluit, zonder verbinding meteen verbinden, OpenRGB niet bereikbaar, een verbinding die nog onderweg was krijgt de vraag zelf, opnieuw verbinden dat mislukt terwijl de oude verbinding werkt telt als bereikt, een tweede vraag die meeloopt), `OpenRgbDeviceProviderServerTests` (hetzelfde over de socket met `OpenRgbTestServer`: `DevicesAfterRescan` voor een gewijzigde lijst, `AnswersRescan` uit voor een OpenRGB van vóór 1.0; met `ControllerDataAnswered` en kleine time-outs een zoekronde die langer duurt dan `LoadTimeout`: dezelfde verbinding, alle apparaten, en daarna nog steeds de goede lijst; en een server die wegvalt terwijl de provider wacht: meteen "Lost the connection" en weer verbonden), `OpenRgbDeviceProviderSlowReloadTests` (met `TimerCountingTimeProvider`, een nepklok die pas verder gaat als de provider wacht: geen lijst binnen `LoadTimeout` bij het verbinden gooit de verbinding weg en probeert het na `RetryDelay` opnieuw, herladen dat 10 s duurt houdt de verbinding, een verbinding die sluit valt meteen weg, geen lijst binnen precies `ReloadTimeout` geeft meteen een nieuwe verbinding zonder de klok verder te zetten en zonder een tweede zoekvraag, en `ListNotLoaded` als ook dat mislukt, met de volgende poging pas na `RetryDelay`), `OpenRgbNetConnectionTests` (een leesactie waar niemand op wacht loopt door en de volgende leest de lijst van daarna), `SwitchableDeviceProviderTests` en `SimulatedDeviceProviderTests` (de gesimuleerde zoeken opnieuw, uitgezet telt als klaar), `LightingControllerRescanTests` (`Unreachable` telt vóór `ListNotLoaded`) en `LightingControllerOpenRgbRescanTests` (de koptelefoon uit en weer aan met `InMemoryOpenRgb`: na het verversen in de lijst met zijn eigen kleur; OpenRGB niet bereikbaar geeft `Unreachable`), `EngineApiTests` (de oude `RescanDevicesAsync` geeft `true` bij `ListNotLoaded`), `EngineIpcServerTests` en `EngineRpcTests` (`RescanDevicesAsync` en `RescanDevicesWithOutcomeAsync` over de pipe, de app hoort `DevicesChanged`; een oudere engine zonder de nieuwe methode geeft `IsUnknownToEngine`), `DeviceRescanViewModelTests` (de melding bij `ListNotLoaded`, met en zonder andere RGB-software), `MainViewModelRescanTests` (met `FakeEngineApi.RescanGate`; de melding "niet bereikbaar" of "niet op tijd door" gaat weg als OpenRGB weer verbonden is; `KnowsRescanOutcome` uit voor een oudere engine), `UiTextNamesTests` en `RescanViewTests` (de knop houdt de focus, "Zoeken…", de melding als live region) |
| Scherm | `ScreenMapperTests` (elke zijde, beginhoek, richting, gat, ongelijke aantallen, te veel of te weinig LED's), `ScreenSyncEffectTests` (vloeiing met een nepklok, bijna-zwart, een monitor die weg is, 0 bytes per beeld), `ColorStrengthTests` (wit eruit, het hoogste kanaal en grijs blijven gelijk), `LightingControllerScreenTests` (elke WLED zijn monitor, één opname voor twee apparaten op één monitor, geen opname bij uit, pauze en afsluiten), `EngineApiScreenTests` (alleen op een WLED, de indeling en de monitoren over de pipe, een scène brengt effect en indeling terug), `CaptureProcessFrameSourceTests` en `CaptureProcessStarterTests` (starten, stoppen, opnieuw starten met een oplopende wachttijd, weg als de engine weg is), `BuurmansRgb.Screen.Tests` (de berichten, `CaptureLoopTests`, `CaptureSessionTests` en `DesktopDuplicationTests`: een verloren opname, zonder toegang, een opname die hangt, de oudere aanroep), `MainViewModelScreenTests` en `ScreenCardViewTests` (de tegel alleen bij een WLED, de keuze van de monitor en de melding). De indeling (`schermsync-indeling`): `ScreenLayoutPlacesTests` (de plek van elke LED), `ScreenLayoutEditorViewModelTests` (de knoppen, te veel of te weinig LED's, een ander LED-aantal), `ScreenLayoutEditorViewTests` (elke knop met Tab, namen voor een schermlezer, wat voorgelezen wordt), `ScreenLayoutViewTests` (de tekening), `MainViewModelScreenTests` (snel achter elkaar wijzigen stuurt de laatste stand, een WLED die wegvalt, een geweigerde wijziging), `EngineHostWledTests` (een wijziging binnen 100 ms bij de nep-WLED, en één keer bewaard), `LightingControllerFirstLedTests` (LED 1 en de lopende LED, die vanzelf stopt en niets bewaart) en `MonitorNumberPlaceTests`, `MonitorNumberWindowTests` en `MonitorNumbersTests` (de nummers op de goede monitor en schaal, zonder focus, vanzelf weg; de vensters blijven verborgen of buiten beeld) |
| WLED | Met `FakeWled` en `TestWledProviders`, zonder echte WLED. `WledAddressTests` (IP, hostnaam, poort en een geplakte URL; een adres met een spatie, een gebruiker, een poort die geen getal is of een IPv4-adres met minder dan vier delen, zoals `192.168.140`, is ongeldig; een hostnaam liefst via IPv4), `WledInfoTests` (naam, MAC zonder dubbele punten, LED-aantal en UDP-poort uit `/json/info`; zonder `mac` of `leds`, met 0 LED's of HTML is het geen WLED), `WledPacketTests` (de kop van DNRGB, de startindex in twee bytes, de rest zwart), `WledFrameTests` (een pakket per 489 LED's met de juiste startindex, een frame alloceert niets), `WledDeviceProviderTests` (een WLED die antwoordt staat erbij, een die zwijgt alleen in de statussen; hetzelfde apparaat op IP en hostnaam blijft één WLED; dezelfde lijst opnieuw laden vraagt niets; kleuren als DNRGB, een verkeerd LED-aantal stuurt niets en een frame alloceert niets; de keepalive stuurt het laatste frame elke seconde opnieuw, ook zwart na "Alles uit"; na `Dispose` gaat er niets meer uit; een WLED die antwoordt krijgt elke 2 min een vraag en een die weg is elke 30 s, ook als hij van het een naar het ander gaat, en een die weg is laat de andere niet vaker vragen; die vraag ziet een WLED wegvallen en terugkomen en neemt een nieuwe naam of LED-aantal over; na slaapstand (`RestoreDevices`) komt de vraag binnen 30 s, niet meteen en niet later door een tweede herstel; een WLED die niet op tijd antwoordt (`FakeWled.IsHanging`) is niet bereikbaar en de ronde gaat door, en een WLED die antwoordt staat erbij zonder op een andere te wachten; toevoegen met een ongeldig adres, onbereikbaar, geen WLED of al toegevoegd op een ander adres (één WLED op het nieuwe adres); weghalen op id en op adres), `EngineHostWledTests` (de WLED uit `settings.json` licht op, blijft zwart na "Alles uit", een toegevoegde WLED wordt bewaard, een WLED die terugkomt krijgt zijn eigen kleur en de keepalive weer, en wat een WLED vertelde vóór de engine luisterde, wordt toch bewaard), `EngineApiWledTests`, `JsonSettingsStoreTests` (`wledDevices`), `SimulatedDevicesSwitchTests` (een WLED alleen verbergt de gesimuleerde apparaten, maar telt niet als `hadRealDevices`), `EngineRpcTests` en `DeviceInfoTests` voor het contract, en in de app `MainViewModelWledTests` (grijze kaart, toevoegen met de meldingen, weghalen op id of adres, de link weg bij een oudere engine), `LampsPageWledViewTests` (de groep tussen OpenRGB en de gesimuleerde apparaten, Weghalen op de kaart en de grijze kaart), `WledAddDialogViewTests` (de focus in het adres, de melding met waarschuwingsteken, Esc sluit; Zoeken toont de lijst, sluiten breekt het zoeken af, en de focus blijft in het venster als een rij verdwijnt) en `DeviceItemTests`. Zoeken: `MdnsWledMessageTests` (antwoorden zoals een ESP32 en een ESP8266 ze volgens hun broncode sturen; een antwoord van het netwerk is niet te vertrouwen: afgekapt, te lang, verwijzingen in een kring en vreemde namen vallen weg zonder fout, en van de adressen blijven alleen privé- en link-local-adressen (IPv4) over), `MdnsWledFinderTests` (dubbele antwoorden worden één WLED, meerdere adapters, geen adapter is een fout, afbreken, niets gevonden, hooguit 64), `FoundWledTests` (dezelfde WLED op naam, IP-adres of MAC) en `MainViewModelWledSearchTests` (de lijst zonder wat er al staat, bewaren met naam of IP-adres, de meldingen, ook die naar het IP-adres wijst als de naam niet antwoordt, annuleren) |
| Richting | `LedPlacesTests` (de plekken van een rij, een fan-ring en een matrix-map met brede toetsen en LED's die de map mist; een strip op 0° telt als zijn index, op 180° andersom en op 90° in het midden; een toetsenbord en een ring schuin; elke zone zijn deel van het apparaat), `WideKeysTests`, `DirectedEffectTests` (Regenboog, Golf en Kleurenloop over plekken van i / n geven precies het beeld per index, andersom gespiegeld), `LightingControllerDirectionTests` (zonder richting op elk gesimuleerd apparaat bit voor bit het beeld van vóór de richting, ook na het weer uitzetten; met richting de plekken van `LedPlaces.Along`, een strip op 180° gespiegeld, de andere effecten ongemoeid, één apparaat apart, "Zones gelijk" over de plekken van de langste zone, buiten 0–359 geweigerd, 0 bytes per frame), `EffectCatalogTests` en `EffectDirectionTests` (welke effecten een richting kennen), `EngineApiTests` en `EngineRpcTests` (`SetDirectionAsync` en `Direction` in de verlichting), `JsonSettingsStoreTests` en `JsonProfileStoreTests` (`direction` bewaren en lezen, zonder niet in het bestand, met de hand buiten één slag, een breuk of een woord), `MainViewModelDirectionTests` en `DirectionViewTests` (de schuif alleen bij Regenboog, Golf en een verspreide Kleurenloop, naast de snelheid, met naam, uitleg en "Volgorde" of de graden voor een schermlezer; Home of een klik op het schuifje kiest 0°; "Volgorde van de LED's" met de focus daarna op de schuif) |
| Eigen effecten | `StepEffectTests` (blijven staan, overlopen, na de laatste stap de eerste, een patroon uitgerekt over meer of minder LED's, een stap zonder tijd overgeslagen, één stap staat stil, 0 bytes per frame), `CustomEffectsTests` (de `id`, de naam, de eerste vrije naam, de grenzen van stappen, kleuren en tijden, over JSON en terug), `LightingControllerCustomEffectTests` (de stappen op het apparaat, helderheid en snelheid, een effect dat er niet is wordt Statisch, ook in een scène, nieuwe stappen meteen zonder `LightingChanged`, dezelfde stappen houden hun `StepEffect`, verwijderen geeft Statisch als wijziging, 0 bytes per frame over alle gesimuleerde apparaten), `CustomEffectLibraryTests` (nieuw met een `id`, vervangen, op alfabet, dezelfde naam, de naam van een ingebouwd effect (ook in andere hoofdletters) of een onbekende `id` geweigerd, een ingebouwde naam uit het bestand wordt "Regenboog (eigen)", hooguit 32, een bestand dat even niet te lezen is en elke 5 s opnieuw geprobeerd wordt, het bestand een seconde na de laatste wijziging en bij afsluiten, ook na een schrijffout en een seconde daarna opnieuw, alleen de eerste fout met de hele stacktrace in het logboek, een stilgelegde timer na afsluiten met rust gelaten), `EffectNamesTests` (de ingebouwde namen van de engine gelijk aan die van de app, ook in elke vertaling), `JsonCustomEffectStoreTests` (bewaren en lezen, soepel lezen met de hand, kapotte JSON opzij), `EngineHostTests` (de effecten vóór de verlichting gelezen, een bestand dat bij het starten even niet te lezen is houdt het effect), `EngineApiTests` en `EngineRpcTests` (bewaren, kiezen en verwijderen over de pipe), `CustomEffectEditorViewModelTests` (een naam die niet bewaard is maakt plaats voor de echte met een melding die beide noemt, ook zonder Enter, en die weggaat als de engine het effect een andere naam geeft, Escape zet de naam terug zonder melding), `MainViewModelCustomEffectTests` (de effecten met de eigen effecten, maken, mengen kleurt de gekozen stap, hernoemen, een lege naam of die van een ingebouwd effect met een melding geweigerd, verwijderen, Annuleren in de vraag houdt het effect, LED-kleuren overnemen, een lijst van de engine die een wijziging inhaalt, een wijziging die de engine weigert toont zijn lijst, verbinden terwijl de engine `effects.json` niet kan lezen) en `CustomEffectViewTests` (het paneel op de echte pagina: namen voor een schermlezer, Delete op een stap, de focus na − en na Verwijderen of Annuleren in de vraag, Enter in de naam, een naam die telt als het vak de focus verliest, een naam die het effect verschuift, een lege of bezette naam met een melding die een schermlezer hoort en de echte naam terug als het vak de focus verliest, Escape in de naam; "LED-kleuren van dit apparaat overnemen" bij "Hele huis" grijs en vaag, de stijl van elke uitgeschakelde link) |
| Uitleg bij het effect | `EffectOptionTests` (elke id in `EffectIds` heeft een zin, zodat een nieuw effect zonder zin faalt; een onbekend effect en een eigen effect zonder stappen geen; een eigen effect telt zijn stappen, "1 stap" enkelvoud, en een andere `Steps` geeft een nieuwe `Description`), `MainViewModelFollowLightingTests` (een ander effect van buiten de app, zoals een scène uit het tray-menu, geeft zijn zin), `MainViewModelCustomEffectTests` (een stap erbij in de editor, of een stap minder uit een andere instellingen-app, telt mee) en `EffectDescriptionViewTests` (op de echte `ColorPage`: de zin onder de effecttegels en als `HelpText` van elke tegel, verandert mee; in het kleinste venster (960 px breed) en bij 1000 px staan de laatste tegel, "Importeren…" en "Code plakken" voor elk effect op dezelfde plek en houdt de kaart Effect zijn hoogte) |
| Effecttegels en kaart 4 (Kleur in de volgorde van het effect) | `EffectTilesViewModelTests` (een tegel per effect van de engine en "Eigen effect" als laatste met hun plek "3 van 11"; de tegels blijven als er een eigen effect bij komt; een eigen effect kiest de tegel Eigen effect; die kiest het laatst gebruikte eigen effect, of zonder eigen effecten niets en vraagt alleen om "Jouw effect"; de keuzelijst van kaart 4), `MainViewModelColorCardTests` (per effect de inhoud en de kop van kaart 4 en of het mengpaneel er staat; een tegel kiest en stuurt het effect; gekozen LED's maken kaart 4 "Kleur voor de LED's" bij elk effect; Eigen effect zonder eigen effecten laat het licht staan en de tegel ervoor gekozen, en een klik op die tegel haalt de kaart terug zonder iets te sturen; "+ Eigen effect maken" vanuit "Jouw effect" kiest het nieuwe effect) en `EffectTilesViewTests` (in een venster buiten beeld: een groep "Effect" van keuzerondjes, geen lijst, met naam, "3 van 11", hulptekst en geselecteerd; één Tab-stop op de gekozen tegel, de pijltjes kiezen meteen en gaan rond, Home en End, Tab naar "Importeren…" en Shift+Tab terug naar de gekozen tegel; Eigen effect zonder eigen effecten kiest niets met een klik, Spatie of `Select()` en de pijltjes gaan erlangs; met eigen effecten kiest het met de pijltjes; "Importeren…" en "Code plakken" bij elk effect onder de tegels; kaart 4 per effect, met de lijst boven het mengpaneel en geen mengpaneel bij Regenboog; Selectie opheffen geeft de focus aan de gekozen tegel; "Naar de apparaten" zet "Per apparaat" bovenaan met de focus op Alles openklappen; de hints die naar een plek wijzen; het contrastthema; alle tegels even groot en bij 200 % breder en over meer rijen). De Tab-test van § 9.8 (Tab vanaf Bewaar als scène naar Knipperen van de ene kaart) staat in `DeviceCardsViewTests.OneDevice_ShowsTheCardThatIsAlwaysOpen`; `PageViews.ReachedWithTab` kijkt of de focus bewoog, niet wat `MoveFocus` meldt, want de effecttegels geven de focus door aan de gekozen tegel. `RovingFocusTests` dekt de pijltjes die de chiprij en de effecttegels delen (`RovingFocus`: waar ←→↑↓, Home en End heen gaan, welke knop de focus heeft, en naar welke knop een toets gaat: geen bij Ctrl, een bron buiten de rij, een andere of een al afgehandelde toets) |
| Vragen voor het verwijderen | `ConfirmDialogViewTests` (de dialoog zelf als echt venster, met het venster van de test als eigenaar; zelf buiten beeld gezet (`WindowStartupLocation.Manual`), want WPF zet een dialoog die midden op een eigenaar buiten beeld hoort op het bureaublad, en elke test controleert dat hij daar blijft; alleen de test van het centreren toont hem even op het scherm, midden op een eigenaar op het scherm: "Annuleren" en "Verwijderen" uit `Strings.resx`, ook als naam voor UI Automation, de focus begint op Annuleren, Tab blijft in de dialoog, de vraag als naam van het venster en de uitleg als `HelpText`, zonder uitleg alleen de vraag, een lange uitleg loopt om binnen de breedte van de dialoog, het icoon met woordmerk van de titelbalk, Enter doet de knop met de focus, Escape, het kruisje en Annuleren zeggen nee; het venster is precies de inhoud plus de rand, zonder lege ruimte van de Windows-rand die `WindowChrome` weghaalt, en staat midden op de eigenaar; `ForScene` en `ForCustomEffect` vragen met de naam, alleen het eigen effect met de uitleg over Statisch), `ProfilesViewModelTests` en `CustomEffectEditorViewModelTests` (met een nep-bevestiging: ja verwijdert, nee niet, met de naam in de vraag; komt er tijdens de vraag een ander effect, dan verwijdert ja toch het effect waar het om ging), `MainViewModelCustomEffectTests` en `CustomEffectViewTests` (Annuleren: niets naar de engine, het paneel blijft en de focus op Verwijderen) |
| Zones en lengtes | `RgbZoneTests` (ook `Id` en `Key`: de id van een zone, anders zijn naam), `LedMatrixTests`, `LightingControllerZoneTests`, `LedColorStoreTests`, `ZoneLengthKeeperTests` (ook een zone met een id, die zijn lengte onder die id krijgt en bewaart), `ZoneLengthKeeperOpenRgbTests`, `ZoneLengthViewModelTests` (ook "Kies 0 tot 60 LED's." met het bereik van de zone bij een getypte lengte die geen getal is of die de zone niet kan hebben, niet bij een leeg vak, en alleen opnieuw gemeld als de melding verandert) en `LedPreviewPanelViewTests` (die melding onder het vak, als live region) |
| Zones gelijk | `RgbZoneTests` (`PartsOf`), `DeviceOutputTests` (het beeld van de langste zone uitgerekt over elke zone, even lange zones, "Overige LED's", een zone zonder LED's, één zone, helderheid en een flits over het beeld), `LightingControllerZonesAlikeTests` (twee zones van één LED in een regenboog één kleur, en bij Fonkelen, Komeet, Scanner en Vuur samen één kleur die beweegt, per LED niet, onbekend apparaat, geen `LightingChanged`, een scène laat het staan, een apparaat dat later komt, een zone die langer wordt of zijn eerste LED's krijgt, een zone knipperen, 0 bytes per frame), `JsonSettingsStoreTests`, `EngineHostTests` en `EngineHostReloadTests` (`zonesAlike` lezen, bewaren, met de hand en niet terugschrijven), `EngineApiTests`, `EngineRpcTests` en `DeviceInfoTests` (`SetZonesAlikeAsync` en `DeviceInfo.ZonesAlike`), `DevicePreviewViewModelTests` en `MainViewModelTests` (de schakelaar alleen bij twee of meer zones met LED's, sturen en volgen, een kleur die je mengt blijft bij het omzetten, zoals bij elke nieuwe lijst apparaten: zie "Pagina's") |
| Knipperen en plek | `LightingControllerFlashTests` (ook een apparaat zonder LED's, dat de flits van een ander stopt), `LightingControllerZoneFlashTests` (alleen de LED's van één zone, een zone zonder LED's of die er niet meer is, een nieuwe lengte tijdens het knipperen, 0 bytes per frame), `RgbZoneTests` (`RangesOf`), `DevicePreviewViewModelTests` en `MainViewModelTests` (de knop per zone, eerst een lengte die nog wacht, een knop annuleert de flits die bij de apparaatkeuze wacht), `LedPreviewPanelViewTests` (de knoppen van het apparaat en van elke zone heten allemaal "Knipperen", met elk een eigen naam voor een schermlezer), `DeviceInfoTests`, `DeviceLocationLabelsTests`, `DeviceItemTests` (de plek op de kaart; de tooltip van de kaart met de hele naam, die een smalle kaart afkapt, en de hele locatie) |
| LED's tellen | `LightingControllerZoneCountTests` (met `ManualClock`, een klok waarvan de timers niet afgaan: LED 1 groen en de rest van de zone uit, één LED per tik in het tempo, voorbij de LED's die de zone nu heeft, stoppen bij de laatste, pauze, doorgaan, −/+ binnen het bereik, ander tempo, een andere zone, pauze van de effecten, een nieuwe lijst met de zone langer of een andere zone op die plek, 0 bytes per frame met `CountChanged`, een `Sequence` die bij elke wijziging groeit), `ZoneCounterTests` (de grootste lengte erheen en de oude terug bij stoppen, de eigenaar die gaat, een andere zone, pauze, `StopAll` en `Dispose`; "Dit is de laatste" houdt de lengte, ook een lengte die de zone niet kan hebben; een lengte van elders of een apparaat dat weg is stopt zonder terugzetten; de grootste lengte wordt niet bewaard en een apparaat dat terugkomt krijgt zijn oude lengte; een lijst met de oude lengte vóór de grootste laat hem doortellen; een zone met 0 LED's bewaart niets), `ZoneLengthKeeperTests` (`ResizeForAWhile` en `GiveLengthBack`: niet onthouden, 0 niet bewaren, de laatst gevraagde lengte wint), `ZoneLengthKeeperOpenRgbTests` (tellen en stoppen tegen de nep-OpenRGB; het afsluiten wacht op de teruggezette lengte, ook als de app de telling al stopte), `OpenRgbDeviceProviderTests` (`WaitUntilIdle` bij het afsluiten), `EngineIpcServerTests` en `EngineRpcTests` (over de pipe, de app die weggaat, Verversen), `ZoneCountViewModelTests`, `PreviewViewModelTests` (een eigen telling na "Dit is de laatste" of een `None` van de engine, een stap na een stop in de app, een stap van vóór de start bevestigt de eigen telling niet, een pauze of geweigerde start vóór de bevestiging maakt hem niet meer eigen), `ZoneCountTrackerTests` (dezelfde boekhouding zonder voorbeeld: een oudere stand valt weg, de eigen telling, een stop in de app, een stap van vóór de start), `PreviewActionsCoordinatorTests` (een start, wijziging en stop gaan naar de engine, een start annuleert een flits die wacht, een geweigerde start is geen eigen telling meer), `MainViewModelZoneCountTests` (met `FakeEngineApi.RaiseZoneCount`: een oudere stand valt weg, alleen een eigen telling stopt vanzelf, een geweigerde start is geen eigen telling, de stand bij het verbinden) en `ZoneCountViewTests` (namen voor een schermlezer, de status als live region, de focus naar "Tellen" na "Stoppen") |
| Aan en uit | `LightingControllerOnTests`, `LampsViewModelTests`, `MainViewModelLampTests` (ook een kleur op een apparaat dat uit staat zet het aan, na de kleur in de wachtrij, één keer, ook als je een schuif sleept terwijl de engine bezig is (weinig aanroepen, de laatste kleur wint, bij "Hele huis" alle apparaten aan); bij de kleurenloop in `MainViewModelColorLoopTests`) |
| Scènes | `StartScenesTests` (de vijf startscènes: hun namen in het Nederlands uit de `Strings.resx` van de engine, elk voor alle apparaten zonder eigen apparaat, welke effecten en kleuren uit `ToolboxColors`, heen en terug door `profiles.json`; `ProfileLibrary.AddStartScenes` alleen zonder `profiles.json`, ook niet bij een lege lijst of na een onleesbaar bestand dat al naar `profiles.json.broken` ging, en een bestand dat niet te schrijven is beslist niets; `EngineHost` maakt ze één keer op een nieuwe pc, niet opnieuw na verwijderen (ook niet zonder `profiles.json`), niet op een bestaande installatie met een `profiles.json`, en `startScenesCreated` wordt na het schrijven meteen opgeslagen, op een bestaande installatie pas met de volgende opslag; met de echte bestanden, ook alle scènes verwijderen zonder andere wijziging en dan `profiles.json` weghalen), `EngineHostTransferTests` (`Restore_OfABackupFromBeforeTheStartScenes_DoesNotMakeThemAgain`: een zip van vóór de startscènes, met en zonder `profiles.json`, levert ze ook na een herstart niet nog eens op), `JsonSettingsStoreTests` (`startScenesCreated` lezen, en alleen geschreven als `true`; `LoadDidNotRead` alleen voor een bestand dat er is maar niet te lezen), `EngineHostAutoStartTests` (`FileLockedAtTheStart_WithoutProfilesJson_NoStartScenesAndNotOverwritten`: een vergrendelde `settings.json` zonder `profiles.json` levert geen scènes op en blijft zoals hij was), `ProfileLibraryTests`, `EngineHostTests` en `MainViewModelSceneTests` (ook welke scène aan staat, ook na een herstart), `SceneAutomationTests` (meer tijden: volgorde, dubbele, hooguit 8), `LoadTimeTests` (een getypte tijd op één plek voor de app en de engine: `23:00`, `7:30`, `21.30`, en zonder iets ertussen `2130`, `0930` en `930`; `2400`, `960` en `9u` niet), `JsonProfileStoreTests` (ook `loadTimes` naast het oude `loadAt` en `loadOn`, `effectColors` en een scène van vóór de kleuren per effect, een tijd met de hand zoals de app hem leest, en waarden die niet te lezen zijn), `DailyTimeTests` (ook op gekozen dagen), `ProfileTimerTests` (ook meer tijden per scène, elk op eigen dagen, en gemiste tijden inhalen na het ontwaken en bij het starten, met de echte `ResumeRestorer` op een nepklok; bij het starten terwijl een spel draait ook in `EngineHostTests`, met de echte `ProgramWatcher`), `WholeHouseTimesTests` ("Uit om" en "Aan om" van Hele huis op een nepklok: de tijden op de scène met `role` `allOff`, ook hernoemd, en met een programma; zonder die scène een interne scène die alles uitzet met de eigen kleur en niet bij de scènes staat; "Alles uit" verwijderen houdt Uit om; Aan om zet na Alles uit de verlichting van daarvoor terug, na een andere manier van uitzetten alles aan, en doet niets als er iets brandt; inhalen bij het starten en na het ontwaken; tijdens een spel wacht Uit om; zonder tijden geen timer), `JsonProfileStoreTests` (`role` en `internal`, en wat er niet bij hoort), `WholeHouseTimesViewModelTests`, `MainViewModelWholeHouseTimesTests` (ook dat Apparaten en Scènes elkaars tijden volgen) en `LampsPageViewTests` (`WholeHouseTimes_HaveNamesAndSwitches_AndEnterSendsTheTime`: schakelaars met het Toggle-patroon, namen, Tab en Enter), `ProfileTriggersTests` (ook een tijd terwijl Windows vergrendeld is, met `FakeAwayState`, en terwijl een programma op de voorgrond staat), `ProgramWatcherTests`, `ProgramWatcherForegroundTests` (alleen op de voorgrond: met `FakeForegroundWindow` en `FakeRunningPrograms`, wisselen tussen twee voorgrond-scènes, samen met "zolang het draait", vergrendeld, gesloten en opnieuw vooraan, het vinkje aan en uit), `SystemForegroundWindowTests` (welke vensters meetellen, ook dat een schermbeveiliging niet telt, het eigen proces en het bureaublad, ook twee keer na elkaar, en naar de gedeelde hook luisteren alleen zolang er gevolgd wordt), `ForegroundHookTests` (één echte `SetWinEventHook` zolang iemand luistert, elk venster naar elke luisteraar, ook als er een gooit of tussendoor stopt, en met een verzonnen `SetWinEventHook` die eerst weigert: wie luisterde krijgt de vensters van een latere hook; ook in `SystemForegroundWindowTests` en `SystemScreenSaverEventsTests`), `RunningProgramsTests` (van de engine, naast die van de app), `ProfilesViewModelSceneTests`, `SceneCardTests` (ook de warme bolletjes van Vuur, de kleuren van een effect met een lijst, en de eerste vijf van twaalf kleuren), `ProfileAutomationViewModelTests` (ook tijden toevoegen en weghalen, `2130` en `930` als tijd, het vinkje voor de voorgrond, en uit "Kies uit wat nu draait" de exe-naam in het veld; de lijst wacht op het lezen en toont de nieuwste, en dezelfde programma's laten de lijst staan, zonder `PropertyChanged`), `MainViewModelProfileTests` (ook `930` na "Toepassen" als 09:30 in het veld), `RunningProgramsTests` (de lijst van "Kies uit wat nu draait" uit een verzonnen lijst van processen met verzonnen beschrijvingen: de beschrijving uit het exe-bestand met de exe-naam erachter, anders (ook als de beschrijving alleen de exe-naam herhaalt) de venstertitel, anders de exe-naam; een beschrijving die niet te lezen is (andere gebruiker, beveiligd, beëindigd, bestand weg) valt terug; op alfabet van de leesbare naam, elke exe één keer, een lange titel afgekapt (zonder een emoji doormidden te knippen), onderdelen van Windows zoals `TextInputHost.exe` en `ApplicationFrameHost.exe` weg zonder hun bestand te lezen, en elk van `ProgramNames.ShellParts`; alleen het eigen testproces wordt echt gelezen, voor `SystemProcesses.Description`), `ProcessImageNameTests` (de exe-naam en het pad van het eigen proces; het idle-proces heeft geen naam), `RunningProgramsViewTests` (de echte pagina met verzonnen programma's: elk item heet "Outlook (olk.exe)" voor een schermlezer, de lijst is al gelezen zodra de scène opengaat, en een keuze zet alleen de exe-naam in het veld), `SceneNameCardViewTests` (de naamkaart van een nieuwe scène op de echte pagina's: na "+ Nieuwe scène" en Enter de focus terug op die knop en de scène aan; "Bewaar als scène" op Kleur met zijn naam en hulptekst voor een schermlezer en in de Tab-volgorde, de focus in het naamveld, "Overschrijven" bij een bestaande naam (een schermlezer hoort het via een live region onder het naamveld), daarna die scène aan, ook als "Staat aan" op zijn kaart op Scènes, de melding en de focus terug; Escape bewaart niets; een naam die je op Kleur begon, staat op Scènes nog in de kaart in plaats van "+ Nieuwe scène", en Escape sluit hem daar), `TextScaleViewTests` (ook Kleur en Scènes met de naamkaart open), `SettingsViewTests` (de lege staat van Scènes noemt "Nieuwe scène" en "Bewaar als scène"), `SystemClockEventsTests` (ontwaken meldt een verandering van de klok), en voor de apparaten van een scène (`scene-bewerken`) `LightingControllerTests` (`Replace` met een wijziging over de verlichting van nu, onder één lock), `ProfileLibraryTests` (een scène van een paar apparaten laat de andere zoals ze zijn, ook een die de globale verlichting volgt; per-LED-kleuren; een tijd tijdens een spel over wat terugkomt; opslaan houdt de apparaten; `SetDevices` zonder apparaat of bij "Alles uit" weigert; `GetLook`), `JsonProfileStoreTests` (`onlyDevices` heen en terug, een bestand zonder, en wat niet telt), `EngineRpcTests` (`null` blijft `null` over de pipe), `SceneDevicesViewModelTests`, `MainViewModelProfileTests` (de vinkjes, een apparaat dat er nu niet is, geen enkel apparaat, "Alles uit", en "Bijwerken" na de vraag), `ProfilesViewModelSceneTests` (de vraag voor "Bijwerken"), `ConfirmDialogViewTests` (`ForSceneUpdate`), `AccessibleNamesViewTests` en `HeadingStructureViewTests` (de vinkjes bij hun naam, de kop "Apparaten die meedoen"), en voor meer programma's bij één scène (`scene-programmas`) `SceneAutomationTests` (`Programs`: de volgorde, lege en dubbele namen in elke hoofdletter, hooguit 20, een foute naam), `JsonProfileStoreTests` (één programma als `program`, meer als `programs`; `program` en `programs` samen, dubbele en onleesbare namen, een `programs` die geen lijst is, na 20 de rest weg), `ProgramWatcherTests` (elk programma van een scène zet hem aan, twee ervan stapelen, een naam bij twee scènes gaat met de eerste op alfabet, een naam van de lijst gehaald, en één blik in de proceslijst voor alle namen; op de voorgrond van de ene naam naar de andere zonder de verlichting van daarvoor ertussen, een tijd die wacht tot beide gestopt zijn, en een scène van een paar apparaten waarna alle apparaten weer zijn zoals daarvoor), `ProfileAutomationViewModelTests` (namen met een komma ertussen, één vinkje, de melding noemt de foute naam, te veel namen, kiezen zet de naam achter de andere; een exe met een komma in de naam kiezen weigert, en een opgeslagen naam met een komma geeft een melding in plaats van twee namen), `RunningProgramsViewTests` (twee keuzes met een komma ertussen in het veld) en `SceneCardTests` ("Bij valorant.exe en nog 2", ook ", op de voorgrond") |
| Pauzeren en slaapstand | `LightingControllerPauseTests`, `LightingControllerPausedLightsTests` (wat de apparaten bij elke stand en elke reden krijgen, en na het hervatten; de handmatige pauze stuurt niets), `JsonSettingsStoreTests` (`pausedLights`: een nieuw bestand krijgt `"off"` en schrijft het, een bestaand bestand met `pausedLights` houdt zijn keuze, zonder of onleesbaar wordt het `Keep`, een onleesbaar bestand ook bij de volgende start, zonder `autoStartChosen`), `EngineHostTransferTests` (een teruggezette zip met en zonder `pausedLights` op een nieuwe installatie), `EffectOptionsViewModelTests` en `SettingsViewTests` (het blok "Als de pc slaapt of vergrendeld is" bovenaan: kop voor een schermlezer, de keuze met de kop als naam, "Uitzetten", "Dimmen" en "Laten branden", grijs met een regel uitleg zolang het pauzeren uit staat, die een schermlezer ook in de `HelpText` van de keuze hoort, en de schakelaar boven de keuze; het blok "Na een herstart" eronder, met een kop, de scène, de helderheid en de keuze bij slaapstand met opsommingstekens die een schermlezer overslaat (`DecorativeText`), de knop die de autostart aanzet en de focus naar de schakelaar, en het blok dat meeloopt als de scène stopt; de zinnen die de naam van een schakelaar of kop elders op de pagina citeren, bevatten die naam nog letterlijk, zodat een hernoemde schakelaar geen oud citaat achterlaat (`Texts_QuoteTheLabelsTheyNameAsTheyAre`); `PausedLightsHelpText`), `LightingControllerRestoreTests`, `AutoPauseTests` (ook `Away` met het pauzeren uit, het scherm uit met `FakeDisplayEvents` en de schermbeveiliging met `FakeScreenSaverEvents`, samen met vergrendelen en slaap, een sessie waarvan het scherm aan staat (Extern bureaublad) pauzeert niet, elke pauze en hervatting met de reden in het logboek via `TraceCapture`, en reeksen van gebeurtenissen met `pausedLights` op "off", ook zwart vóór het slapen en na het ontwaken met `ResumeRestorer`), `ResumeRestorerTests`, `SystemSessionEventsTests`, `SystemDisplayEventsTests` (het lezen van `POWERBROADCAST_SETTING` voor `GUID_SESSION_DISPLAY_STATUS` en niet voor de console-GUID, een `WM_POWERBROADCAST` via `SendMessage` op de eigen thread, de echte registratie zonder waarschuwing, en met `FakeSessionEvents`: alleen `ConsoleConnect` en `RemoteConnect` registreren opnieuw, met een regel in het logboek, en met Windows zelf stuurt hij de toestand dan nog een keer, gepompt op de thread van de test; een sessie waarin Windows na het registreren niets stuurt, slaat die test over), `PauseLogTests` (de regels van elke reden en van meer redenen tegelijk), `WindowsProgramsTests` (welke exe-namen een schermbeveiliging of het vergrendelscherm zijn), `SystemScreenSaverEventsTests` (elk venster ervan melden en het einde één keer, een ander venster vooraan beëindigt hem, met de echte `ForegroundHook` en samen met `AutoPause` opnieuw pauzeren na ontgrendelen; met verzonnen vensters, een verzonnen `SPI_GETSCREENSAVERRUNNING` en `FakeTimeProvider`: "Voorbeeld" telt niet en komt in het logboek, wat Windows bevestigt telt, ook een seconde later, maar niet na een ander venster, en er wordt maar één keer opnieuw gevraagd; het vergrendelscherm beëindigt hem niet, zodat de pauze met `AutoPause` zonder gat doorloopt tot het ontgrendelen; geen test start een echte schermbeveiliging, en de echte vlag wordt alleen gelezen), `PauseReasonsExtensionsTests` (welke reden het meest telt bij meer redenen; de melding en de regel boven het voorbeeld noemen die ene via `MostTelling`), `EffectsPauseViewModelTests`, `MainViewModelPauseTests` (de melding volgt de pauze van de engine, "Hervatten" na de wijzigingen die nog wachten; de regel boven het voorbeeld volgt dezelfde pauze en "Hervatten" daar stuurt hetzelfde `resume`), `PreviewActionsHintViewModelTests` (de zin per reden, bij meer redenen die van `MostTelling`, "Hervatten" alleen bij de pauze uit het tray-menu, geen regel zonder apparaat in het voorbeeld), `PreviewActionsHintViewTests` (op het echte `LedPreviewPanel`: bij de pauze uit het tray-menu één regel boven de kaarten van beide apparaten met "Hervatten", dat Tab bereikt en een schermlezer bij naam kent, de regel zelf geen focusstop; bij een pauze van Windows de reden zonder knop; een pauze die komt terwijl de pagina open is wordt voorgelezen, "Hervatten" laat de regel weggaan en de knoppen weer werken; zonder apparaat geen regel), `ProgramWatcherTests` (niet in de proceslijst kijken zolang Windows vergrendeld is, slaapt of op geen scherm staat, ook via een extern bureaublad en een slaap die met ontgrendelen eindigt, met `pauseOnLockAndSleep` aan en uit; met `FakeSessionEvents`, `FakePowerEvents` en `FakeRunningPrograms`; andere tests van `ProgramWatcher` krijgen `FakeAwayState`, waarbij niemand weg is) |
| Overgang naar een scène | `LightingControllerSceneFadeTests` (met `ManualClock`: een overgang begint bij de kleuren van nu, een kwart van de tijd is een kwart van de weg, hoeveel frames er ook kwamen, aan het eind de nieuwe kleuren en een statisch effect zonder render-loop, 0 s is direct, een nieuwe wissel halverwege begint bij de kleuren van dat moment, een eigen kleur, uitzetten, per-LED-kleuren of verlichting zonder overgang beëindigt de overgang van het apparaat dat ze raakt (globaal van elk) en zet de render-loop weer stil, een geweigerde wijziging laat de overgang lopen, Knipperen en Tellen tijdens een overgang tekenen erover terwijl de overgang op tijd doorloopt en de render-loop daarna stopt, een apparaat dat tijdens een overgang terugkomt met een ander aantal LED's krijgt zonder fout meteen de eindkleuren, "Alles uit" midden in een scènewissel begint bij de mengkleur en eindigt zwart, alles uit en weer aan, alleen apparaten die veranderen gaan over (een scène van één apparaat laat een bewegend effect op een ander apparaat lopen alsof er niets gebeurde, "Alles aan" terwijl alles aan staat start geen render-loop, een apparaat dat al overgaat en niet verandert loopt op tijd door, andere per-LED-kleuren tellen als verandering), slaapstand, vergrendelen, scherm uit, schermbeveiliging en de pauze uit het tray-menu, afsluiten en apparaten die wegvallen wachten er niet op, 0 bytes per frame tijdens een overgang), `ProfileLibraryTests`, `TrayPresenterTests` en `EngineApiTests` (een scène, "Uit om", "Alles aan of uit" en `SetOnAsync` voor alle apparaten met de overgang, één apparaat zonder), `SceneFadeSettingsTests` (`sceneFade` optioneel met 0,5 s als standaard, begrensd op 0–2 s, iets anders dan een getal weggelaten, bewaard en met de hand aangepast), `EngineHostTransferTests` (`sceneFade` in de zip en terug, een zip zonder geeft 0,5 s), `SceneSharingTests` (een gedeelde scène zonder `sceneFade`), `EffectOptionsViewModelTests` en `MainViewModelTests` (de vijf keuzes, een andere waarde uit `settings.json` als zesde, tonen zonder terugsturen) |
| Laag boven het effect | `LightingControllerOverlayTests` (met `ManualClock`: de laag over Statisch en over een bewegend effect in elk frame, het effect blijft, geen render-loop bij Statisch, gedimd met het apparaat, `null` haalt de laag weg en een laag zonder kleur valt uit de staat, `LightingChanged`, buiten het apparaat of een onbekend apparaat gooit, uit is zwart zonder laag en de laag komt terug met het apparaat, Knipperen en Tellen over de laag, tijdens een handmatige pauze pas na de pauze naar het apparaat, een strip die korter werd slaat de LED's erachter over en toont ze weer als hij langer wordt, een scène met een andere laag gaat over (alleen dat apparaat), vanaf de laag van ervoor, dezelfde laag niet, `WithDevicesFrom` neemt alleen de laag van die apparaten, en 0 bytes per frame met een laag op elk gesimuleerd apparaat over Regenboog), `LedOverlayStoreTests`, `OverlaySettingsTests` (`settings.json` zonder `overlay` laadt zonder laag, heen en terug, standaard niet in het bestand, een kleur die niet te lezen is toont het effect, een laag die geen lijst of zonder kleur is en een `overlay` die geen object is vallen weg, na 4096 LED's de rest weg, `profiles.json` heen en terug en met de hand, `SameLighting` vergelijkt de laag), `ProfileLibraryTests` (Bewaar als scène en weer aanzetten houdt de laag, een scène van een paar apparaten neemt alleen hun laag), `EngineHostTransferTests` (de laag in de zip, in `settings.json` en in een scène, en terug; een zip zonder laag geeft geen laag), `EngineApiTests`, `EngineRpcTests` (met de `null`s door de pipe), `LedEditorViewModelLayerTests`, `MainViewModelLayerTests` (de laag gaat met `SetOverlayAsync` en het effect blijft, een LED met een laagkleur opent op de laag, een andere keuze toont de kleur daar, Laag weghalen, Verloop vullen in de laag, een apparaat dat uit staat gaat aan) en `LedLayerViewTests` (twee keuzerondjes met hulptekst in de groep "Waar komt de kleur?" voor UI Automation, Laag weghalen grijs met tooltip, kiezen via UI Automation, de Tab-volgorde) |
| Sneltoetsen | `TrayPresenterTests` (een toets doet wat "Alles aan" of "Alles uit" doet, aan en uit zetten, een bezette toets; met `FakeGlobalHotkeys`), `AllOnOffHotkeysTests`, `WindowsGlobalHotkeysTests` (de echte `RegisterHotKey` op Ctrl+Alt+Shift+F24, die op geen toetsenbord zit: twee keer registreren faalt en wordt gelogd; een `WM_HOTKEY` via `SendMessage` op de eigen thread draait de actie van de toets met dat vaste id en na `Unregister` niets meer, en `IsRegistered` volgt dat; is de toets bezet door een andere testrun of is er geen bureaublad, dan slaat de test zich over), `EngineHostTests` en `JsonSettingsStoreTests` (`hotkeys`), `EngineApiTests`, `SwitchOptionViewModelTests` |
| Tray en opstarten | `TrayPresenterTests` (ook dat het tray-menu en de app gelijk lopen: een klik in het menu bereikt de app via `OptionsChanged`, en wat de app zet, toont het menu als het opengaat), `SettingsAppLauncherTests` (de instellingen-app ontbreekt of is geen programma), `SingleInstanceTests` en `CommandMailboxTests` (`CommandMailbox.Send` en `ListenForCommand`: antwoord bij het eigen willekeurige id, opdrachten om de beurt, geen luisteraar of te laat; de namen van mutex, events en gedeeld geheugen en de indeling van de mailbox liggen vast, want een engine van een andere versie vindt deze alleen zo), `EngineOptionsTests`, `EngineCommandTests` en de `Run`-tests in `TrayPresenterTests` (`--scene`, `--all-on`, `--all-off`: ontleden, de exitcodes, een onbekende scène met een regel in het log, vóór het starten), `AutoStartExtensionsTests` (nooit tegen de echte Run-sleutel), `EngineHostAutoStartTests` (`--first-run` na een installatie of update: een eerste installatie zet hem aan, uitgezet en daarna `--first-run` laat hem uit, een keuze voor dezelfde waarde telt ook en een weigering niet, een `settings.json` zonder `autoStartChosen` met de Run-sleutel uit telt als keuze en aan niet, en gaat pas mee met de volgende opslag, een Run-sleutel die niet leest geeft geen keuze, een `settings.json` die bij het starten vergrendeld is wordt niet overschreven, gekozen in het tray-menu terwijl de apparaten nog gezocht worden telt ook, met de hand gewijzigd blijft zoals het bestand het heeft), `JsonSettingsStoreTests` (`autoStartChosen` lezen, `null` voor een bestand van vroeger of een bestand dat niet leest), `RegistryAutoStartTests` (ook een verplaatste engine; met een eigen sleutel onder `HKCU\Software\BuurmansRgb.Tests`), `AutoStartSwitchTests` ("Starten met Windows" van tray en app samen: `Changed` alleen bij een andere waarde, `Chosen` bij elke keer schrijven maar niet bij een weigering of `EnableOnFirstRun`, `EnableOnFirstRun` dat niet opnieuw schrijft als het al aan staat, een register dat niet te schrijven of te lezen is, `TryReadEnabled` dat dan `null` geeft), `EngineApiTests` en `EngineRpcTests` (`GetAutoStartAsync` en `SetAutoStartAsync` met zijn antwoord), `MainViewModelAutoStartTests` en `SettingsViewTests` (de schakelaar bij Instellingen, die het tray-menu volgt en bij een weigering terugspringt met de melding, en de knop "Starten met Windows aanzetten" in "Na een herstart", die hetzelfde stuurt), `AfterRestartViewModelTests` (het blok "Na een herstart" volgt de scène die aan staat, de keuze bij slaapstand, "Starten met Windows", "Gemiste tijden inhalen" met een scène die een tijd heeft, en Uit om en Aan om van Hele huis; ook in `SettingsViewTests`); alles met `FakeAutoStart` |
| Herstarten | `ServiceRestarterTests` (de volgorde OpenRGB stoppen, PawnIO stoppen, PawnIO starten, OpenRGB starten; PawnIO dat niet stopt, niet bestaat of onder een andere naam als driver staat; OpenRGB dat niet stopt of niet start), `ServicesRestartReportTests` (de exitcode heen en terug, ook met de oorzaak van de eerste fout, een crash leest als mislukt, elke waarde van de enums past in zijn bits), `ElevatedServicesRestartTests` (`runas` met `--restart-services`, een geweigerde UAC, een stap die faalt of te lang duurt, "Afsluiten" tijdens de UAC-vraag of het wachten, de oorzaak uit de exitcode in het log, zonder OpenRGB en PawnIO geen UAC), `ServiceControlTests` (starten van een service die nog stopt, stoppen van een service die nog start, "draait al" alleen als hij echt draait, time-outs en foutcodes), `EngineRestarterTests` (de nieuwe engine krijgt `--restarted` met de uitkomst en `--open-settings` als de app open was, een nieuwe engine die niet start, de echte `SettingsAppWindow` via een eigen mutex), `EngineLauncherTests` (de engine-exe, ook hernoemd, en de exe naast de engine als hij via `dotnet BuurmansRgb.Engine.dll` draait), `TrayPresenterTests` (de tooltip en het grijze menu-item tijdens het herstarten, één herstart tegelijk, de melding na afloop en de app weer open), `SingleInstanceTests` (`AcquireWhenFree`, `SignalExitIfRunning`), `PreviousEngineTests` (een oude engine die laat afsluit en niet meer naar het exit-signaal luistert: de nieuwe wacht nog eens en laat geen exit-signaal achter; blijft hij, dan stopt de nieuwe, met de waarschuwingen in een eigen `engine.restart.log`) en `WindowsServiceManagerTests` (alleen opzoeken). Alles met fakes (`FakeServiceManager`): geen test stopt of start een echte service of driver, of vraagt UAC |
| IPC | `EngineApiTests` (ook `SetEffectColorsAsync`: een kopie per effect, voor één apparaat of alle, een effect zonder kleuren of een lijst van 0 of 13 kleuren geweigerd, en een kleurenloop van 12 kleuren bewaard; en `ClearEffectColorsAsync`: weer de standaard, de andere lijsten blijven, bij "Hele huis" op elk apparaat), `EngineIpcServerTests`, `EngineRpcTests` (over een echte named pipe, ook `EffectColors` in de verlichting en `ClearEffectColorsAsync`), `EffectColorsTests` (welke effecten een lijst hebben, de standaard, `With` en `Without`, gelijkheid per lijst), `LightingTableTests` (de verlichting van "Hele huis" en per apparaat: een apparaat gelijk aan "Hele huis" volgt dat weer, een snelheid, kleurenloop of lijst kleuren die niet past wordt geweigerd), `EngineApiTests` en `EngineRpcTests` voor `GetCustomColorsAsync` en `SetCustomColorsAsync` (een kleur twee keer wordt één, 13 kleuren geweigerd, `OptionsChanged` alleen bij een andere lijst), `CustomColorsTests` (`Normalize`) |
| Logbestand, versie en handleiding | `FileLogTests` (regels, herhalingen tellen, een nieuw bestand na 1 MB, lezen terwijl het open is, `PathOf`), `AppInfoViewModelTests` ("Logbestand openen" en "Handleiding" met een nep-`open`, ook als Windows ze niet kan openen; geen link zonder adres; het versienummer zonder de commit), `SettingsViewTests` (de knop, en onderaan de versie, zonder link zolang er geen adres is en met een adres een link die het opent); `ConnectedViewModel.CreateAsync` geeft elke paginatest een nep-`open`, zodat geen test een bestand of browser opent |
| Bewaren, terugzetten en het gebruik van de engine | `SettingsArchiveTests` (een zip maken en lezen, alleen de bestanden die er zijn, bovenaan de zip; geweigerd: geen zip, leeg, een ander bestand, een map, een pad met `..`, `\`, een schijf of `/` ervoor (zip slip), een bestand twee keer, een zip boven 4 MB, een bestand dat uitgepakt groter wordt (zip bomb, ook met een header die liegt over de grootte), geen JSON, geen object, `null`, een naam twee keer; een verkeerde waarde of een BOM wel; `WithThisPc` houdt `autoStartChosen` en `hadRealDevices` van deze pc en de onbekende sleutels), `EngineHostTransferTests` (met de echte bestanden in een testmap: de zip heeft de laatste wijziging die nog wachtte, ook als hij komt terwijl een wijziging met de hand gelezen wordt; terugzetten zet scènes, eigen effecten, verlichting en opties meteen op de engine en de saver schrijft er niet overheen; eerst een kopie in `backups`, de nieuwste vijf blijven, twee keer kort na elkaar geeft twee kopieën, de naam in UTC met milliseconden; een bestand dat de zip niet heeft blijft; deze pc houdt zijn autostart-keuze en `hadRealDevices`; een ongeldige zip verandert niets en maakt geen kopie; een bestand dat niet te schrijven is zet de eerdere terug en haalt een bestand weg dat er vooraf niet was; via `EngineApi`), `ProfileLibraryTests` en `CustomEffectLibraryTests` (`Replace` en `Reset`: de scène die aan staat blijft alleen als hij er nog is; een wijziging die wachtte wordt niet over de zip geschreven; `Flush`), `EngineRpcTests` (een zip van 3 MB beide kanten op, de uitkomst terug, het proces-id), `MainViewModelSettingsBackupTests` (nep-dialogen en bestanden in een testmap: de zip van de engine in het gekozen bestand met de datum als voorgestelde naam, een bestand dat er al is in zijn geheel vervangen of bij een fout ongemoeid en zonder `.tmp`, annuleren vraagt niets, een map die er niet is, eerst de vraag met de bestandsnaam en alleen bij Terugzetten naar de engine, een te groot bestand niet naar de engine, elke weigering van de engine in gewone taal, een engine die de vraag weigert ("Er is niets veranderd") en een die wegvalt of een kapotte pipe (waar de kopie staat)), `ConfirmDialogViewTests` (`ForRestore` met "Terugzetten"), `AppInfoViewModelTests` en `SettingsViewTests` ("Map met instellingen en logs openen" met een nep-`open`, de knoppen van bewaren en terugzetten, de regel van het gebruik met een naam maar zonder live region), `EngineUsageViewModelTests` (met een `FakeTimeProvider` en een nep-`IProcessMeter`: niets lezen zonder pagina of engine, het geheugen meteen en de CPU bij de volgende meting, elke 2 s, stoppen bij een andere pagina, zonder engine en bij afsluiten, met de handle dicht, opnieuw beginnen bij terugkomen), `MainViewModelEngineUsageTests` (alleen op Instellingen, niet geminimaliseerd en verbonden) en `SystemProcessMeterTests` (alleen het eigen testproces, ook weer na `Release`) |
| Scènes en eigen effecten delen | `SharedFileReaderTests` (een scène en een effect met alles erin; een BOM; geweigerd: groter dan 2 MB, geen JSON, geen object, zonder `version` of `kind`, een nieuwere versie apart (`NewerVersion`), en als `Invalid` een ander `kind`, een naam twee keer in één object, een naam leeg, te lang, met een regeleinde of als een pad (`..`, `C:`, `/`), een kleur als woord, getal of met een verkeerd cijfer, helderheid, snelheid of richting buiten bereik, een onbekend effect, een eigen effect dat het bestand niet heeft of dat de scène niet toont, een kleurenloop van één kleur, eigen kleuren bij Statisch, apparaten met een lege, te lange of dubbele id, een onbekend type, te veel apparaten, effecten of per-LED-kleuren, een negatieve zonelengte, `onlyDevices` leeg of met een onbekend apparaat, een stap zonder kleuren of te lang, een apparaat met U+202E of U+200B in id of naam, een laag met een kleur als woord of getal, geen lijst, leeg, zonder kleur of langer dan 4096; het log zonder de geweigerde naam; een veld dat het niet kent (van een nieuwere versie, ook `loadTimes`, `program` en `role`) slaat het over en de scène komt binnen, en het log noemt het (een naam met een regeleinde alleen met zijn lengte); een scène met een laag als `version` 1 en 2, `version` 2 zonder laag, `version` 3 als `NewerVersion` en 0 als `Invalid`), `SharedDeviceMatcherTests` (eerst de id, dan type en naam, twee gelijke op volgorde, een ander type of zonder naam niet), `SceneSharingTests` (via `EngineApi` met de gesimuleerde apparaten: exporteren en weer importeren geeft "Gamen (2)" met dezelfde verlichting en apparaten en hetzelfde eigen effect; zonder tijden, programma's en rol; van een andere pc op type en naam met "Wat niet paste"; geen van de apparaten hier voegt niets toe; een ongeldig bestand geen event; een eigen effect dat meekomt als "Disco (2)"; hetzelfde effect nog eens `AlreadyThere`; de naam van een ingebouwd effect krijgt een nummer; 32 effecten vol; een verdwenen effect als Statisch; `/` in de naam als `-`; elk veld van de verlichting en de per-LED-kleuren met zones heen en terug; de laag boven het effect heen en terug op zijn apparaat, en zonder laag geen `overlay` in het bestand; met een laag `version` 2 en zonder 1, ook in de code, een eigen effect 1, een code van `version` 3 `NewerVersion`; een eigen effect van alleen een apparaat dat er niet is komt niet mee; een `profiles.json` die niet te schrijven of te lezen is voegt ook geen effect toe en geeft geen event; een scène met 65 apparaten gaat niet uit), `ShareCodeTests` en `SharedFilesTests` (heen en terug, spaties en regeleinden, geen code, kapot, te lang vóór het uitpakken, een code die uitpakt tot 64 MB (zip bomb), net onder de grens; de vrije naam, een lange naam en een emoji die niet doormidden gaat), `EngineRpcTests` (beide kanten op, met de uitkomst), `MainViewModelSharingTests` (nep-dialogen, een klembord van de test (`AppClipboard`) en bestanden in een testmap: het bestand van de engine met de naam van de scène, annuleren vraagt niets, een map die er niet is, een bestandsnaam zonder tekens die Windows niet neemt, de code op het klembord, een klembord dat weigert, importeren kiest de scène, een te groot bestand niet naar de engine, de code of de JSON van het klembord naar de engine, geen code of een zip bomb niets naar de engine, elke uitkomst in gewone taal) en `SharingViewTests` (de knoppen op Scènes en Kleur met hun namen voor de schermlezer) en `UserFilesTests` (een bestand vervangen, zonder `.tmp` na een fout; lezen tot de grens, ook over meer stukken, één byte te veel geeft niets, ook via een link (overgeslagen zonder ontwikkelaarsmodus)) |
| Voorbeeld | `PreviewFramesTests` en `MainViewModelFramesTests` (hooguit 20 beelden per seconde, geen beelden als de app ze niet wil, op Kleur alleen het gekozen apparaat), `DevicePreviewViewModelTests`, `PreviewViewModelTests`, `LedLayoutTests` (`NearestLed`: op een LED, ernaast tot 12 px van zijn midden, ertussen de dichtstbijzijnde en bij gelijk de eerste, verder weg geen; de LED onder de muis wint ook van een midden dat dichterbij ligt; een brede toets telt langs de lijn door zijn midden en een verkleinde toets van 7 px ook tot 12 px; zonder allocaties), `LedArrangementTests` (ook de klik tot 12 px van een LED in een strip, een ring en een toetsenbord met een spatiebalk, ook verkleind; een lege cel of het midden van een ring ver van elke LED is geen LED), `RingLayoutTests`, `WideKeysTests`, `LedPreviewViewTests` (UI Automation; WPF vindt de view tot 12 px van een LED, ook net buiten de view, en verder weg niet (`HitTestCore` en het onzichtbare raakvlak van `OnRender`); wat vóór de view in zijn paneel staat, zoals een knop erboven, houdt zijn plek; een klik naast of tussen LED's kiest de dichtstbijzijnde, met Shift (`ClickModifiers`) een reeks, en ver weg niets, in een strip, een ring en een toetsenbord; de tooltip noemt de LED die een klik kiest; een zwarte LED als bolletje, in een ring en als toets met de ring binnen zijn rand en een LED in een kleur met de vage omtrek, zonder ringbrush ook zwart met die omtrek, en elk beeld dezelfde bevroren pen), `LedBulbTests` (de gloed uit de cache; aan met gloed en zonder ring, uit met `OffBrush`, de ring binnen de rand en geen gloed, zwart en bijna zwart (elk kanaal onder 8) met de ring en zonder gloed, en één bevroren pen voor alle bolletjes en beelden tot de brush verandert, ook als twee ringen in een andere brush om de beurt tekenen), `LedRingStyleTests` (met het thema van de app: een bolletje dat uit staat of zwart is en een zwarte LED in het voorbeeld hebben de ring in `LedOffRingBrush`, in een contrastthema in `WindowText` en daarna weer de kleur van het ontwerp; op de echte `ColorPage` houden de zwarte bolletjes op de strip de ring van het ontwerp, ook met een contrastthema aan, want de strip blijft donker; op de echte `LampsPage` hebben de bolletjes op een kaartknop in een contrastthema `ControlText` en die op Hele huis `WindowText`), `LedPreviewPanelViewTests` (op het echte voorbeeld vindt de muis de LED's van een zone ook tussen de naam van de zone en de eerste LED, en blijft de naam een link), `FocusKeeperTests` en `SliderDragTests` (met een echt venster buiten beeld) |
| Per apparaat (Kleur in lagen) | `PreviewViewModelCardsTests` ("Hele huis" met twee of meer apparaten begint met alle kaarten dicht, één apparaat altijd open; open of dicht blijft na één apparaat en terug en bij een nieuwe apparatenlijst, een nieuw apparaat komt dicht; Alles openklappen en dichtklappen; dichtklappen stopt de eigen telling maar niet die van een ander venster, laat de gekozen LED's van die kaart los en stuurt een lengte die nog wacht, ook als een kaart die altijd open was dicht binnenkomt; een dichte kaart geeft zijn zones geen kleuren, wel zijn kleine strip; de plek van een chip ("1 van 3") en de regel met het aantal LED's zonder type), `DeviceCardsViewTests` (in een echt venster buiten beeld: na Tab naar de kop is de `DeviceCard` het element met de focus voor UI Automation (`EventsSource` van `HeaderSite`), een groep met ExpandCollapse die meegaat met Enter, → en ←, kop niveau 3 met naam en hulptekst "92 LED's in 2 zones", en Knipperen een eigen Tab-stop; een dichte kaart heeft twee Tab-stops; de chiprij een werkbalk met één Tab-stop, ← en → rond, Home en End, ↑ en ↓ niets, en de focus blijft op dezelfde chip als de apparaten opnieuw komen; een chip klapt de kaart open, zet hem bovenaan (`LedPreviewPanel.JumpMargin`) en de focus op zijn kop, en Tab terug in de rij landt op die chip; dichtklappen tijdens een telling stopt hem en zet de focus op de kop; open blijft open na Scènes en na één apparaat; één apparaat zonder ExpandCollapse; een apparaat dat verdwijnt geeft de focus aan de volgende kop; de markering van Knipperen ook op een dichte kaart; bij grote tekst de kleine strip en Knipperen onder de naam, rechts; de kleine strip (`SmallLedStrip`, één element voor twaalf bolletjes) volgt het apparaat ook dicht en een schermlezer slaat hem over), `HeaderPanelTests` (`StackedAsideAlignment`). Tests die meer apparaten in het voorbeeld nodig hebben, klappen eerst alles open (`viewModel.Preview.ExpandAll()`) |
| Minder beweging | `PreviewMotionViewModelTests` (met `FakeAnimationEffects`: met animaties aan beweegt het voorbeeld zonder balk, uit staat het stil en zegt het waarom, "Laten lopen" en "Stilzetten" wisselen met elk één `StillChanged`, uit en weer aan terwijl de app open is volgt meteen, "Laten lopen" blijft voor de sessie, na `Dispose` volgt hij niet meer), `MainViewModelStillPreviewTests` (stil: geen beelden van de engine en één beeld via `GetFrameAsync`, ook een beeld dat nog onderweg was verandert niets; lopen en weer stil; live wisselen; na een wijziging van hier (de helderheid), een scène, een pauze, een apparaat dat verandert, opties of eigen effecten van een andere app, en bij elke stap van Tellen een nieuw beeld; na een scène met overgang nog een beeld als de overgang voorbij is, met de nieuwe kleuren, ook als het voorbeeld tijdens de overgang stil werd, zonder overgang niet; een stil beeld dat terugkomt na "Laten lopen" gaat weg; met animaties aan nooit `GetFrameAsync`; een pagina die de engine een ander apparaat voor de beelden geeft, geeft één beeld; op een pagina zonder voorbeeld of geminimaliseerd geen beeld, terug wel; Knipperen geeft een markering op de kaart, ook met de naam van een zone, en geen beeld tot de flits voorbij is, dus geen wit, ook niet als het voorbeeld tijdens de flits stil wordt of als er al een beeld achter de flits in de wachtrij stond; een flits tijdens een pauze of een flits die mislukt geeft geen markering en houdt geen beeld tegen; met animaties aan geen markering), `CoalescingCallQueueTests` (`onSucceeded` krijgt de sleutel van elke aanroep die lukte), `PreviewMotionViewTests` (het echte `LampsPage` en `LedPreviewPanel`: de statusregel zegt waarom, Tab bereikt "Laten lopen" met naam en hulptekst, de knop wordt "Stilzetten" en houdt de focus, een schermlezer leest de regel, ook als hij komt, de regel komt en gaat met de instelling, bij het voorbeeld op Kleur staat geen eigen balk meer, en Knipperen op Kleur toont de markering die een schermlezer leest terwijl de LED's hun beeld houden), `SystemParameterMessagesTests` (alleen `ClientAreaAnimation` telt, een reeks meldingen geeft één `Changed` op de dispatcher, een melding daarna weer een) |
| Statusregel | `StatusLineViewModelTests` (met nep-bronnen: één melding met zijn knop, de pauze vóór het voorbeeld dat stilstaat en de verbinding weg vóór alles, met de rest op volgorde onder Details en "Details: nog 1 melding"/"nog 2 meldingen"; de verbinding weg alleen bij `DevicesExpected` en alleen bij "niet bereikbaar" of "geen goed antwoord"; de volgende neemt de regel als de belangrijkste wegvalt, met de melding uit `Others` gehaald in plaats van de lijst opnieuw gemaakt en de weggevallen melding pas daarna leeg; "Effecten lopen weer." zonder knop en na 5 s weg; de knop volgt zijn bron ("Stilzetten", "Zoeken…"); Details sluit als er niets meer onder staat; na `Dispose` volgt hij niet meer), `StatusLineViewTests` (op het echte `LampsPage` en `ColorPage`: de pauze in de regel met "Hervatten" en het voorbeeld onder Details, dat Tab bereikt en een schermlezer bij naam kent, "Laten lopen" werkt daar en houdt de focus; de verbinding weg neemt de regel en wordt voorgelezen, "Opnieuw verbinden" zegt "Zoeken…", "Hervatten" onder Details stuurt `resume`, en de pauze krijgt de regel terug; "Hervatten" in de regel verplaatst de focus; de focus blijft op "Laten lopen" onder Details als de verbinding terugkomt, gaat van Details naar de knop in de regel als Details weggaat, en van "Opnieuw verbinden" naar de schakelaar van Hele huis als die knop of de hele kaart weggaat; een pauze die komt brengt de kaart en wordt voorgelezen; zonder echte apparaten geen regel bij OpenRGB weg), `OpenRgbStatusViewModelTests` (de gewone zin per stand, de technische zin met de SDK-server, de tooltip met de tip, `CanRestart` alleen zonder verbinding, `RestartRequested`), `OpenRgbStatusViewTests` (rechtsboven op Apparaten: de zin, de tooltip, de ⓘ, "Herstarten" dat Tab bereikt en `restart` stuurt met de melding onderaan, weg zodra OpenRGB terug is; bij Instellingen de technische zin uitgeschreven), `MainViewModelTests` (`Restart_…`), `EngineApiTests`, `EngineIpcServerTests` en `EngineRpcTests` (`RestartAsync` bereikt wat het tray-item doet, over de pipe, en doet niets zonder) |
| Andere RGB-software | `OtherRgbSoftwareListTests` (met een verzonnen proceslijst: elk programma op een van zijn exe-namen zonder `.exe`, in elke hoofdletter, ook als service in sessie 0; een programma één keer; de volgorde van de lijst; de service OpenRGB alleen of een OpenRGB alleen in de eigen sessie geen melding, een OpenRGB in een gebruikerssessie naast de service wel; de ids die `settings.json` bewaart en geen exe-naam twee keer; G HUB op `lghub_agent` en `lghub_system_tray` maar niet op `lghub_updater` of `logi_lamparray_service`, en `GCC` bij Gigabyte onder de oude id `rgbfusion`), `OtherRgbSoftwareCheckTests` (met `FakeProcessSnapshot` en `FakeResumeEvents`: niets lezen tot er gevraagd wordt, één keer melden, een gestopt programma weg, een lijst die niet leest houdt wat er was, na het ontwaken opnieuw kijken, wegklikken voorgoed ook als het programma terugkomt, een id met de hand in andere hoofdletters telt ook, een onbekende id geweigerd, met de hand terugzetten), `SystemProcessSnapshotTests` (de echte proceslijst: het eigen proces met zijn sessie, `services` in sessie 0, en `csrss` van de eigen sessie, een beschermd proces dat niemand mag openen), `EngineHostTests` en `EngineHostReloadTests` (één check bij het starten, wegklikken bewaard, met de hand weghalen toont de melding weer zonder het bestand te herschrijven), `EngineApiTests` (Verversen kijkt opnieuw), `JsonSettingsStoreTests` (`dismissedOtherRgbSoftware`), `EngineRpcTests`, `StatusLineOtherRgbSoftwareTests` (de zin, "Uitleg" met de uitleg in de app (afsluiten, Opstartapps, Handmatig), open tot de melding weggaat en daarna dicht, de link naar `#andere-rgb-software` alleen met een handleiding, de eigen zin en uitleg van een tweede OpenRGB, de plek na de verbinding en vóór de pauze, "Niet meer melden" in de regel en onder Details), `MainViewModelOtherRgbSoftwareTests`, `AppInfoViewModelTests` (`OpenGuideAt`) en `StatusLineViewTests` (voorgelezen, de naam "SignalRGB niet meer melden" en de focus daarna; "Uitleg over SignalRGB" als wisselknop vóór "Niet meer melden" in de Tab-volgorde, open en dicht met de toggle-status, de uitleg in de UI Automation-boom, zonder handleiding geen link; onder Details een eigen Uitleg met de link die de handleiding opent), `MainViewModelStillPreviewTests` ("Niet meer melden" haalt geen nieuw beeld) |
| Per-LED-editor | `LedEditorViewModelTests`, `MainViewModelLedEditorTests` (ook mengen kleurt de gekozen LED's meteen, en een slepende schuif terwijl de engine bezig is geeft weinig aanroepen met de laatste kleur, met `FakeEngineApi.SetGate`, ook als de engine tussendoor `LightingChanged` meldt; ook alleen met toetsen een reeks kiezen en kleuren, twee snelle Shift+→ voordat de engine de kleuren gaf, alles kiezen en Escape; een ander effect dan Per LED kiezen heft de selectie op, ook bij Kleurenloop, een effect van de engine niet), `DevicePreviewViewModelKeyboardTests` (de actieve LED: vorige en volgende ook over zones heen, Home en End, de grenzen, ↑ en ↓ naar de rij die de view vond of de zone ernaast, Shift voor een reeks vanaf de LED waar je vandaan kwam, Ctrl+A, Escape alleen met een selectie op dat apparaat, een klik maakt een LED actief, bij een kortere lengte blijft hij op een LED die de zone toont), `PreviewViewModelTests` (de actieve LED blijft op zijn plek in zijn zone als de apparaten opnieuw komen, ook als een zone ervoor langer werd), `LedPreviewKeyboardTests` (welke toets wat doet, los van de view in `LedPreviewKeyboard`; ↑ en ↓ naar de LED in de rij die de schikking geeft, in een ring geen rij, en de schikking alleen gevraagd voor ↑ en ↓), `LedArrangementCacheTests` (dezelfde schikking zolang aantal, kolommen, kaart, namen en tekstgrootte gelijk blijven, een nieuwe als er een verandert, een ring die krimpt tot hij past, grotere toetsen alleen op een toetsenkaart, en hoeveel kolommen een rij die omloopt krijgt), `LedPreviewViewKeyboardTests` (de rij erboven of eronder in een rij die omloopt en op een toetsenbord met een brede spatiebalk, Tab-stop en focus naar de zone met de actieve LED, een echte klik op een ander apparaat neemt de focus alleen mee als die al in de LED's stond, de tooltip terug naar de actieve LED als de muis weggaat, de focusring, UI Automation, ook dat het item van de actieve LED de focus meldt; met een echt venster buiten beeld) |
| Losse LED's en letters op de toetsen | `LedSetTests` (een verzameling losse LED's: erbij, eruit, een reeks erbij, eerste en laatste), `LedEditorViewModelTests` en `MainViewModelLedEditorTests` (Ctrl+klik en Ctrl+Spatie zetten een LED erbij of halen hem eruit, de laatste eruit heft de selectie op, een kleur, Verloop vullen en de laag gaan alleen naar de gekozen LED's en de LED's ertussen houden hun kleur of laag, ook na een scène uit het systeemvak terwijl ze gekozen zijn: per aaneengesloten stuk een eigen aanroep, en bij slepen één plek in de wachtrij), `LedPreviewViewKeyboardTests` en `LedPreviewViewTests` (Ctrl+pijltjes alleen de focus, Ctrl+klik, `SelectionItemPattern` met `AddToSelection` en `RemoveFromSelection`), `KeyCapTextTests` (de korte tekst op een toets uit de toetsnaam: letters, F-toetsen, het numerieke blok, de woorden uit `Strings.resx`, niets voor de spatiebalk en lange onbekende namen), `KeyCapDrawingsTests` (zwart of wit naar de kleur van de toets, voor elke kleur minstens 4,5:1, dezelfde bevroren tekening in elk beeld, in het midden van de toets, wegvallen als de tekst niet past ook bij 225 %, in het contrastthema de kleur met een rand), `LedPreviewViewKeyCapTests` (de toetsen 1,5 keer zo groot met letters, op een smalle pagina zo groot als past en nooit breder dan zonder letters, groter met grotere tekst, in een nieuw beeld dezelfde tekeningen, opnieuw gemaakt bij een andere tekstgrootte, bij grote tekst op kleine toetsen valt weg wat niet past), `TextScaleViewTests.KeyboardWithKeyText_FitsThePageAtTheTextSize` (het gesimuleerde toetsenbord met letters op Kleur in het kleinste venster bij 100, 200 en 225 %: niets afgekapt, geen breder toetsenbord dan de pagina, de letters in de tekstgrootte), `ContrastThemeStyleTests.KeyboardPreview_KeyTextHasTheTextOfWindowsWithAHalo` en `ContrastThemeTests` (`KeyCapBrush` en `KeyCapHaloBrush`). `TestKeyboards` is het volledige toetsenbord van de gesimuleerde apparaten voor de UI-tests, rechtstreeks uit `SimulatedDeviceProvider` (een `ProjectReference` van alleen het testproject), zodat ze niet uit elkaar lopen |
| Pagina's | `NavigationViewModelTests`, `ColorPickerViewModelTests` (elke gemengde kleur meteen op het apparaat, ook elke stap van een schuif, behalve bij `IsUnused`, en een hex-code die geen kleur is: niets tijdens het typen, bij het verlaten van het veld de code van de kleur terug met een melding die weggaat met een kleur die klopt, een andere kleur of `Show`; een leeg veld zonder melding), `HexCodeViewTests` (op de echte `ColorPage`: de melding onder de hex-code pas als het veld de focus verliest, als live region; de hex-code is een veld met de rand van invoer en de focusring, waarin een hele code past, ook in het kleinste venster; de naam van de kleur staat ervoor, loopt mee met de schuiven en is geen live region), `MainViewModelDeviceColorTests` (per ingebouwd effect en een eigen effect of de kiezer de kleur nergens kwijt kan: alleen bij Regenboog, met een regel die het effect noemt, ook bij "Hele huis" en na een scène; mengen stuurt dan niets, + bewaart de kleur wel, en na Statisch gaat een kleur weer meteen op het apparaat; een scène met Statisch daarna toont de kleur van het apparaat, een scène die Regenboog laat staan houdt de gemengde kleur), `MainViewModelTests` en de andere `MainViewModel*Tests`, waaronder `MainViewModelFollowLightingTests` (Kleur volgt een scène uit het tray-menu; een kleur die je bij Regenboog mengt blijft staan, behalve als de scène een effect met een kleur aanzet; in `MainViewModelTests` ook bij elke nieuwe lijst apparaten zolang hetzelfde apparaat gekozen blijft, en is dat weg, dan de kleur van "Hele huis") en `MainViewModelColorLoopTests` (een loopkleur verandert meteen mee met de schuiven, hex en vaste kleuren, ook slepend terwijl de engine bezig is en tussendoor `LightingChanged` meldt), `ColorLoopViewTests` (op de echte `ColorPage` gaat het vinkje "Kleuren over de LED's verdelen (…)" over meer regels in plaats van afgekapt te worden, ook naast de navigatiebalk in het kleinste venster van 960 px breed; `CheckBoxStyleTests`: het vakje staat naast de eerste regel en bij één regel in het midden), `MainViewModelEffectColorsTests` (de kleuren van Fonkelen, Komeet, Scanner en Vuur: de vakjes bij die effecten, zonder lijst de kleur van het apparaat of het warme vuur, verven, + en −, wisselen tussen effecten houdt elk zijn lijst, twee lijsten die wachten vervangen elkaar niet, gekozen LED's gaan voor, "Standaardkleuren" alleen met een eigen lijst en daarna weer de kleur van het apparaat of het warme vuur), `ColorLoopEditorViewModelTests` (de vakjes blijven dezelfde bij verven en kiezen) en `ColorListEditorViewModelTests` (de gedeelde editor van de kleurenloop en de effecten, binnen zijn minimum en maximum), `PresetTileTests` (de dikke rand van het gekozen vakje, met een echt venster buiten beeld), `ColorListEditorViewTests` (de vakjes, + en − in een echt venster buiten beeld, 12 kleuren in twee rijen van zes, en de kaart "Kleuren van het effect" met "Standaardkleuren" op de echte `ColorPage`; XAML van de app zoekt zijn stijlen al tijdens het laden, dus `AppTheme` zet het thema in de resources van een `Application`, alleen zolang zo'n test loopt, in een collectie die niet parallel loopt), `CustomColorsViewModelTests` (+ met de kleur van de kiezer, niet dubbel, hooguit 12, weghalen, `Show` zonder terugsturen) en `ToolboxViewTests` (op de echte `ColorPage`: de vakjes van 32 px in rijen van links naar rechts, de eerste negen op één rij in een breed venster, focus, namen voor een schermlezer, + en een eigen kleur met de focus naar het nieuwe vakje, de focus terug op dezelfde kleur als de engine andere kleuren stuurt, Delete met de focus naar het volgende vakje of +, "Weghalen" in het contextmenu, een vaste of eigen kleur gaat zonder knop meteen op alle apparaten bij "Hele huis" en op het gekozen apparaat, en bij Regenboog geen mengpaneel maar één zin in kaart 4) en `TileCornerTests` (de kleinere hoeken van de vakjes van 32 px en van +, de vakjes van 44 px en de knop "+ nieuw" houden die van het ontwerp) |
| Contrast en velden | `ColorContrastTests` (de formule van WCAG 2 in `ColorContrast`, die de app en de tests delen: de luminantie uit de tabel tegen een eigen uitwerking, de verhoudingen die WCAG geeft, de luminantie voor een contrast en het optillen van een kleur tot die luminantie), `TokenContrastTests` (de contrasten van de kleuren in `Tokens.xaml` met die formule (`Wcag`, dat `ColorContrast` gebruikt): tekst en subtekst op elk vlak, de primaire knop en de links minstens 4,5:1, de rand van invoer op `surface`, `bg` en `preview-bg`, de tekst van een knop die uit staat (`DisabledTextColor`) op `bg`, `surface`, `surface-raised` en `preview-bg` ook minstens 4,5:1, de ring van een LED die uit staat of zwart is op `preview-bg`, `bg`, `surface` en de strip, het spoor van een schakelaar die uit staat (`SwitchOffTrackColor`) op `surface`, `surface-raised`, `bg` en `preview-bg`, en de knop van die schakelaar op een kaart en op dat spoor minstens 3:1; een nieuw paar gaat in `TextPairs` of `NonTextPairs`; de rand van een veld in rust, onder de muis en met de focus steeds lichter; geen brush in `Tokens.xaml` met een losse hexcode in plaats van een `Color`-token, met `LooseBrushPattern` zelf ook getest), `InputBorderStyleTests` (een tekstvak, een keuzelijst en een vinkje van het thema hebben `InputBorderBrush` in rust en `ControlHoverBrush` onder de muis, een tekstvak met de focus de ring van 2 px in tekstkleur), `DisabledStyleTests` (een gewone en een ronde knop die uit staan houden hun doorzichtigheid en krijgen `DisabledTextBrush`, een vlak in `DisabledFaceBrush` en de rand `DisabledBorderBrush` met een pijl als muisaanwijzer, aan blijven de kleuren van een knop; een dag die aan staat maar uit is krijgt ook de grijze tekst; een schakelaar die uit staat het spoor `SwitchOffTrackBrush` met de knop `KnobOffBrush`, aan het spoor in zijn kleur met de knop in `OnAccentBrush`), `SwitchTrackBrushConverterTests` (de knop van een schakelaar die aan staat minstens 3:1 op het spoor in de kleur van het apparaat, ook bij `#0000FF`, donkerblauw, grijs en zwart; de tint blijft, en niet lichter dan nodig; een kleur die het al haalt, blijft) |
| Contrastthema | `ContrastThemeTests` (op de resources van `Theme.xaml`, met `FakeHighContrast`: met een contrastthema aan is elk token precies de brush van `SystemColors` die bij zijn rol hoort (`Assert.Same`: verschillende systeemkleuren kunnen gelijk zijn, zoals `HighlightText` en `Window`), elk token van `SystemBrushes` dat geen token van het ontwerp is (`DesignTokens`), heeft een regel in `RoleDesignColors` (een nieuw token zonder regel maakt de test rood) en zonder thema die kleur van het ontwerp: de kleur die het onderdeel eerst had, en wat alleen in een contrastthema te zien is, is zonder thema doorzichtig, uit blijven de kleuren van het ontwerp, aan en weer uit gaat erheen en terug, een ander contrastthema vervangt de kleuren in plaats van ze op te stapelen, de LED-kleuren, `LedOffBrush`, `StripBgBrush` en `StripLedOffRingBrush` veranderen niet, elke sleutel van `SystemBrushes` is een token, na `Dispose` volgt hij niet meer, en geen XAML van de app gebruikt een van die tokens als `StaticResource`, in geen van de vormen: `{StaticResource X}`, `{StaticResource ResourceKey=X}` of het element `<StaticResource ResourceKey="X" />`), `ContrastThemeViewTests` (de echte `SettingsPage`: een pagina die al open is, krijgt de systeemkleuren als het thema aangaat en de kleuren van het ontwerp terug als het uitgaat: subtekst, kaart, rand en de schakelaar met zijn bedekking, ring en knop), `ContrastThemeStyleTests` (de stijlen van `Controls.xaml` met een contrastthema aan: een gewone knop, een ronde knop en een kaartknop hebben `ButtonFace` en `ButtonText`, een gewone knop die uit staat `GrayText` voor tekst en rand op `ButtonFace` zonder doorzichtigheid, de primaire knop, een aangevinkt vakje en een dag die aan staat `Highlight` met `HighlightText`; onder de muis heeft de primaire knop `HighlightText` met tekst en ring in `Highlight`, een link `HotTrack` in rust en `Highlight` onder de muis, altijd onderstreept in de kleur van de tekst, de streepjesrand van "+ nieuw" en de schuifbalk `Highlight` in plaats van `WindowText`, een schakelaar (aan of uit) een ring in `Highlight`, en het kruisje van de titelbalk `Highlight` met `HighlightText` in plaats van rood), `HighContrastMessagesTests` (de meldingen van Windows die `SystemHighContrast` doorgeeft, door de test zelf gegeven: twee meldingen achter elkaar, ook van een andere thread, geven één `Changed` op de thread van de dispatcher, een melding daarna weer een, en alleen `HighContrast` van `SystemParameters` en de categorie `Color` van `UserPreferenceChanged` tellen), `DeviceChoiceViewTests` (de keuze van een apparaat op Kleur: de plek is gedempt, op het gekozen item van de open lijst `OnHighlightMutedTextBrush`, en het vak boven de lijst schrijft geen bindingsfout; de test luistert daarvoor naar `PresentationTraceSources.DataBindingSource`, wat na `PresentationTraceSources.Refresh()` ook zonder debugger werkt) |
| Tekstgrootte | `TextSizesTests` (op de resources van `Theme.xaml`, met `FakeTextScale`: bij 150, 200 en 225 % is elke lettermaat van `TextSizes.FontSizeKeys` die van het ontwerp maal de factor en terug bij 100 %, met evenveel woordenboeken als eerst; de factor van de start geldt meteen, een andere factor vervangt de maten in plaats van ze op te stapelen, na `Dispose` volgt hij niet meer; elke maat in de tokens is tekst of staat in de vaste lijst (`WordmarkSize`, `MinClickSize`, `SmallTileSize`) en `DesignSizes` zijn de maten van `Tokens.xaml`; geen XAML gebruikt een lettermaat als `StaticResource` of een getal als lettermaat, behalve in de stijlen van de iconen (`CaptionButton`, `AddTile` en `InfoMark`, per bestand en stijlsleutel, niet per getal; `LiteralFontSizePattern` vindt ook `Value` vóór `Property` in een setter, en `StyleAt` de stijl rond een getal, beide zelf ook getest);), `TextScaleMessagesTests` (de signalen die `SystemTextScale` doorgeeft, door de test zelf gegeven met een eigen waarde in plaats van het register: de factor van de start, een signaal van een thread van de pool geeft één `Changed` op de thread van de dispatcher met de nieuwe factor, een gelijke factor geen, een weggehaalde waarde is 100 %, na `Dispose` volgt niets meer, ook niet van een signaal dat al onderweg was; `FactorOf` leest 100–225 % en maakt van al het andere 100 %), `TextScaleViewTests` (het echte `MainWindow` op 960 × 640 bij 100, 125, 150, 200 en 225 %: op Apparaten, Kleur (alle apparaten, de melding onder de hex-code na een code die geen kleur is, Tellen bij de ARGB-header van een bord, en de strip met Kleurenloop, Komeet, Regenboog, Per LED en een eigen effect), Scènes (ook een scène aanpassen, met een tijd) en Instellingen is geen tekst afgekapt, door zijn eigen plek of die van iets eromheen (`LayoutInformation.GetLayoutClip`, op één pixel van het scherm na) of rechts buiten de pagina, past de tekst van elk veld, en ligt geen tekst over een andere of over een knop, veld, keuzelijst of schuif (`TextFit`, ook bij tekst uit losse `Run`s; een naam op een kaart mag op "…" eindigen); een open pagina volgt 200 % en weer 100 %: tekst, navigatiebalk en het veld van de hex-code, dat "#FFFFFF" heel toont en tijdens het typen even breed blijft; de vraag voor het verwijderen van een eigen effect heeft tot 225 % zijn knoppen naast elkaar en niets afgekapt; een naam van een apparaat die te lang is voor de pagina eindigt in de keuze op Kleur op "…", met de keuze en zijn schakelaar binnen de pagina), `HeaderPanelTests` (naast elkaar zolang de titel zijn breedte houdt, anders eronder, `Gap` lager en links), `ResourceOverlayTests` (een eigen woordenboek achteraan, een volgend op dezelfde plek, ook met een ander erachter, `null` haalt het weg; `ContrastTheme` en `TextSizes` samen op `Theme.xaml`, in beide volgordes van volgen en van uitzetten: elk houdt zijn eigen sleutels, en met beide uit zijn de resources als eerst), `CardGridTests` (het aantal kolommen per breedte; een ingeklapt kind neemt geen plek in, ook niet als laatste bij drie of één kolom, en tussen andere schuift het volgende op) |
| Schermlezer | `AccessibleNamesViewTests` (de UI Automation-boom van de echte pagina's Apparaten, Kleur met Statisch, Kleurenloop, Komeet, een eigen effect en Tellen, Scènes met een scène en "aanpassen" open, en Instellingen, in een echt venster buiten beeld: geen naam met `BuurmansRgb.` of `{ `; de kaarten, vaste kleuren, tempo's en tijden bij hun naam, de sierstrips en de verborgen zinnen onder de effecttegels zonder items, de bolletjes van een scènekaart één afbeelding; een kaart op Apparaten zonder plek heeft geen hulptekst, en de hele naam als tooltip op de inhoud in plaats van op de knop), en de `ToString` van de view models in `LampsViewModelTests`, `ColorPickerViewModelTests`, `ZoneCountViewModelTests`, `SceneCardTests` en `ProfileAutomationViewModelTests`; `ColorNamesTests` (de benaderende kleurnaam van `ColorNames.ToneOf` voor een reeks kleuren, met de grenzen: zwart tot een felste kanaal van 23, ook met een tint, grijs met een vleugje tint (verzadiging onder 20 % of kanalen minder dan 20 uit elkaar), wit vanaf 90 %, licht en donker, en tussen de tinten; donker oranje is bruin, donker geel olijfgroen, licht rood roze, donker roze paars en licht magenta lichtpaars; geel vanaf 40°, zodat het geel van Vuur (`#FFBE1E`) en goudgeel (`#DAA520`) geel heten en `#FFA500` oranje; blauw tot 250°, zodat `#A07BFF` naast de vaste kleur Paars paars heet, en rood weer vanaf 340° (`#FF0040`); de standaardkleuren van Vuur en de kleurenloop met hun namen (donkerrood, rood, oranje, geel en geel, groen, blauw); `WithHex` als "geel, #FFFF00", een vaste kleur met zijn eigen naam met een kleine beginletter ("fel blauw, #0000FF"), en elke tint een woord in kleine letters in `Strings.resx`; `StandaloneNameOf` met een hoofdletter, ook onder tr-TR; Roze, Lichtroze, Lila, Mint en Babyblauw met hun eigen naam), met de namen van de vakjes in `ColorLoopEditorViewModelTests`, `ColorListEditorViewTests`, `CustomColorsViewModelTests`, `ToolboxViewTests` en de stappen in `CustomEffectEditorViewModelTests`; de kleur in de naam van elke LED van het voorbeeld blijft staan bij nieuwe beelden en wordt pas vernieuwd als de LED de focus krijgt, bij elke LED één keer als de focus in het voorbeeld komt of het aantal LED's verandert, en bij een ander label (`LedPreviewViewTests`, `LedPreviewViewKeyboardTests`), de kleurnamen van de bolletjes van een scènekaart in `SceneCardTests`, en de kleur of het effect op een apparaatkaart in `LampsViewModelTests` (alleen een nieuwe verlichting verandert de kaart, een beeld niet); `HeadingStructureViewTests` (de koppen van elke pagina met hun niveau, in de volgorde van de boom: titel 1, blokken 2, apparaatkaarten 3, de status van OpenRGB geen kop, het woordmerk van de titelbalk ook niet), de namen van alle lijsten op Kleur in `AccessibleNamesViewTests` (`ColorPage_NamesEveryList`), `ToggleSwitchTests` (het Toggle-patroon met aan en uit, de klassenaam `ToggleSwitch` en "schakelaar", "Aan" of "Uit" naast het spoor in de tekstkleur en de grootte van gewone tekst maar niet in de controlweergave, dezelfde breedte aan en uit, elke schakelaar op de pagina's een `ToggleSwitch`) en de volledige naam van "Alles selecteren" (`LedPreviewPanelViewTests`); `UnderscoreNamesViewTests` (namen met een `_` uit OpenRGB of van de gebruiker houden hem, op de echte pagina's Kleur (een moederbord met de zones `ARGB_V2_1`, `LED_C` en `D_LED1`, ook met kaarten die open- en dichtklappen, tijdens Tellen en met een eigen effect `Mijn_effect`), Apparaten, Scènes (scène `Avond_licht` open, programma `my_game.exe`) en Instellingen: Knipperen, Tellen, − en + van de lengte en Toepassen van een zone, Knipperen van een apparaat, "Alles selecteren", de teller, de LED-namen en de effecttegel heten voor UI Automation precies hun `AutomationProperties.Name`; elk element met een eigen naam of een tekst met `_` als inhoud wordt zo gelezen, en er staat geen `AccessText` op de pagina; elke knopstijl en het vinkje van het thema toont een tekst `ARGB_V2_1` zoals hij is) |
| Gewone woorden | `PlainWordsTests` (geen tekst van de instellingen-app, de engine of de gesimuleerde apparaten met "knutsel", "in elkaar zetten", "gereedschapskist", "Echt rood/groen/blauw" of "Klus-wit": een knop zegt in gewone woorden wat hij doet, alleen een kop mag een knipoog hebben) |
| Links en acties | `LinkStyleTests` (de ene linkstijl `LinkButton`: voor een schermlezer een link met het Invoke-patroon, een `_` (zonenaam "D_LED1") blijft in de tekst en de naam staan, een eigen naam (`AutomationProperties.Name`) of een label (`LabeledBy`) gaat voor de tekst en een nieuwe tekst is meteen de naam, onderstreept zonder de muis erop, de streep zonder eigen pen dus in de kleur van de tekst, een link die uit staat grijs zonder streep (`DisabledLinkBrush`, in een contrastthema `GrayText` zonder doorzichtigheid in `ContrastThemeStyleTests`), een lange link loopt om; geen `Hyperlink` in de XAML van de app en `LinkBrush` alleen in `LinkButton`; geen trigger op de muis of de focus (`Trigger`, `DataTrigger`, `MultiTrigger`, `MultiDataTrigger` of `EventTrigger` op `MouseEnter` of de focus) die iets zichtbaar maakt of de doorzichtigheid verandert, behalve het oplichten van een schakelaar en de primaire knop, zodat geen actie pas onder de muis verschijnt), `LedPreviewPanelViewTests` (de naam van een zone en "Alles selecteren" zijn een link voor een schermlezer, een zone "D_LED1" houdt zijn `_`, net als "Hoe komt een apparaat erbij?" in `LampsPageViewTests` en "Meer in de handleiding" in `StatusLineViewTests`; op het echte voorbeeld staan Knipperen en Tellen in de kop van elke zone op een vaste plek: Knipperen rechts onder dat van het apparaat, Tellen ernaast, ook bij een zone zonder LED's en bij de enige zone van een apparaat, zichtbaar zonder muis), `DevicePreviewViewModelTests` (`KeepsFlashPlace`) |
| Geheugen van de app | `AppRuntimeTests` (de `runtimeconfig.json` van de app zet tiered compilation uit; en als bewaker tegen per ongeluk weghalen, op de tekst van het project, zonder te publiceren: ReadyToRun staat aan, alleen bij publiceren (`_IsPublishing`) en alleen voor de app en `CommunityToolkit.Mvvm`, met het target `KeepSharedAssembliesIL`. Of een publicatie de DLL's van de engine gelijk laat, controleer je met de hand, zie "Metingen") |

## Met de gesimuleerde apparaten bekijken

Start de engine en de instellingen-app zonder OpenRGB en loop de pagina's langs met muis en
toetsenbord. Bij "Hele huis" op Kleur beginnen de apparaatkaarten dicht: klik eerst "Alles
openklappen" (of klap de kaart van het apparaat open) als een stap hieronder naar de LED's van een
apparaat in het voorbeeld kijkt. Een paar dingen om te proberen:

- Kies de tegel "Regenboog": het voorbeeld en de strip bij "Hele huis" lopen mee, en het blok onder
  de tegels heet "Geen kleur nodig", zonder mengpaneel.
- Ga met Tab naar de effecttegels: de focus landt op de gekozen tegel. Loop met ← en → langs de
  tegels: elke tegel kiest meteen, het blok eronder wisselt mee zonder dat de tegels of
  "Importeren…" verschuiven; Home en End gaan naar de eerste en de laatste. Tab gaat naar
  "Importeren…", Shift+Tab terug naar de gekozen tegel. Met Verteller (Ctrl+Win+Enter) hoor je bijv.
  "Regenboog, keuzerondje, geselecteerd, 3 van 11" en de zin van het effect. Zonder eigen effecten
  (een lege `%AppData%` in een werkruimte, zie "Metingen") gaan de pijltjes over "Eigen effect"
  zonder iets te kiezen, en een klik erop toont "Jouw effect" met "+ Eigen effect maken" terwijl
  het licht zijn effect houdt. Kies "Per LED": "Naar de apparaten" zet "Per apparaat" bovenaan.
  Kies LED's in een kaart en daarna "Selectie opheffen": de focus staat op de gekozen tegel.
- Kies bij Kleur "Hele huis": onder "Per apparaat" staan de gesimuleerde apparaten als dichte
  kaarten, elk met een kleine strip in zijn kleuren. Klik een chip, bijv. "Gesimuleerde
  ARGB-controller": zijn kaart klapt open en staat bovenaan in beeld. Ga met Tab naar de kop van een
  kaart en klap hem met Enter, → en ← open en dicht; met Verteller hoor je "samengevouwen" of
  "uitgevouwen". Klap een kaart open, kies Tellen en klap hem dicht: het tellen stopt. Ga naar
  Scènes en terug, of kies even één apparaat en dan weer "Hele huis": de kaarten staan zoals je ze
  liet; na het opnieuw starten van de app zijn ze weer dicht.
- Kies "Fonkelen", "Komeet", "Scanner" en "Vuur" bij "Hele huis", klik "Alles openklappen" en
  kijk naar de ledstrip, de ventilator en de "Gesimuleerde headset" (twee oorschelpen van één LED): de komeet loopt de
  ring rond, de scanner gaat heen en terug en remt bij de uiteinden af, en bij de headset
  gaan de komeet en de scanner om de beurt naar de ene en de andere oorschelp. Bij Fonkelen en
  Vuur heeft elk apparaat zijn eigen toeval: geen twee apparaten fonkelen of flakkeren gelijk, ook
  niet het begin van de strip en de ventilator. Zet bij Instellingen "Zuinig" en bij Kleur de
  snelheid op 300 %: de punten springen dan verder, maar zijn nog te volgen.
- Kies bij Kleur "Gesimuleerde ARGB-controller" en klik bij "Kanaal 2" een paar keer op + of
  sleep de schuif. Sluit de engine af (tray, "Afsluiten") en start hem opnieuw: "Kanaal 2" heeft
  nog steeds die lengte.
- Klik bij "Gesimuleerde ARGB-controller" naast "Kanaal 1" op "Knipperen": in het voorbeeld
  knippert alleen die zone. "Kanaal 2" heeft pas een knop als het LED's heeft.
- Klik bij "Gesimuleerde ARGB-controller" naast "Kanaal 1" op "Tellen": de zone springt naar 60
  LED's en in het voorbeeld gaat elke seconde één LED meer aan, de nieuwste groen. Kies Pauze,
  ga met − terug naar LED 20 en kies "Dit is de laatste": Kanaal 1 houdt 20 LED's. Tel nog eens en
  kies "Stoppen", kies een ander apparaat of ga naar Scènes: Kanaal 1 krijgt zijn lengte terug. Sluit
  je de app tijdens het tellen, dan zet de engine de lengte ook terug. "Kanaal 2" (0 LED's) telt ook.
- Kies bij Kleur "Gesimuleerd toetsenbord" en "Regenboog", en sleep "Richting" naar 45°: in het
  voorbeeld loopt de regenboog schuin over de toetsen, van linksboven naar rechtsonder, en het
  pijltje wijst die kant op. Kies de ventilator en zet 90°: de kleuren lopen van boven naar
  beneden over de ring. Bij de ledstrip draait 180° hem om en geeft 90° de hele strip één kleur.
  "Volgorde van de LED's" zet het beeld terug zoals het was. Bij Statisch, Komeet, Scanner,
  Fonkelen, Vuur en Per LED is de schuif weg, en bij de Kleurenloop als "Kleuren over de LED's
  verdelen" uit staat. Bewaar het als scène, kies een andere en weer deze: de richting komt mee.
- Kies bij "Hele huis" "Regenboog", klik "Alles openklappen" en zet bij "Gesimuleerde headset"
  (twee oorschelpen van één LED) "Zones gelijk" aan: in het voorbeeld hebben beide LED's nu dezelfde kleur, en bij de ventilator met
  twee ringen lopen de ringen gelijk op. Bij Komeet en Scanner pulseren de oorschelpen dan
  tegelijk, en Vuur flakkert als een kaars. Herstart de engine: de schakelaar staat nog aan.
  Kies "Per LED": elke LED houdt zijn eigen kleur.
- Kies "Gesimuleerde ventilator met twee ringen" en klik op "Buitenring"; kies "Gesimuleerd
  toetsenbord", wijs een toets aan voor zijn naam en klik op het brede deel van de spatiebalk.
  Klik net naast een LED, een paar px erboven of tussen twee toetsen: de dichtstbijzijnde wordt
  gekozen en de tooltip noemt hem al; een klik in het midden van een ring kiest niets.
- Doe de per-LED-editor alleen met het toetsenbord: ga bij "Gesimuleerd toetsenbord" met Tab
  naar de toetsen (de actieve krijgt een ring en een tooltip), loop met de pijltjes, ↑ en ↓,
  Home en End, kies met Spatie, breid uit met Shift+→, zet een losse toets erbij of eruit met
  Ctrl+Spatie (Ctrl+pijltjes gaan alleen met de focus), kies alles met Ctrl+A en hef op met
  Escape. Op het gesimuleerde toetsenbord staan de letters op de toetsen; met Ctrl+klik kies je
  losse toetsen, zoals W, A, S en D. Kies een reeks, ga met Shift+Tab terug naar de schuif Rood en druk een paar keer →:
  de reeks kleurt bij elke stap mee. Bij de ventilator met twee ringen gaat → van de binnenste
  ring door naar de buitenste, en de focus gaat mee. Kies "Hele huis", klik "Alles openklappen"
  en klik met de focus in de toetsen op een LED van een ander apparaat: de ring gaat mee. Zet daarna Verteller aan
  (Ctrl+Win+Enter): bij elke stap hoort hij de naam van de LED te zeggen ("Escape (LED 1)") en
  of hij geselecteerd is.
- Kies bij Kleur "Hele huis", de tegel "Eigen effect" en **+ Eigen effect maken** in "Jouw
  effect": alle apparaten knipperen rustig tussen hun kleur en zwart, en in "Jouw effect" staat de
  editor met eronder het mengpaneel voor de gekozen stap.
  Klik op de tweede stap en kies "Fel blauw", voeg met + een stap toe en zet "Blijven staan" op
  0,3 s en "Overlopen" op 0: in de kleine strips van de dichte kaarten onderaan loopt het meteen
  mee, en na "Alles openklappen" ook in het voorbeeld. Kies daarna
  "Gesimuleerd toetsenbord", kies Per LED en kleur een paar toetsen, kies je effect weer, klik een
  stap en "LED-kleuren van dit apparaat overnemen": het vakje wordt een verloop, en bij "Hele
  huis" tonen de ventilator en de strip het patroon uitgerekt (klap hun kaarten open). Hernoem het (Enter), bewaar het als
  scène, en verwijder het met Verwijderen: de app vraagt het eerst (kies eerst Annuleren: het
  effect blijft, met de focus op Verwijderen), en daarna staan de apparaten op Statisch, staat de
  focus op de tegel Statisch en toont
  de scène bij het laden ook Statisch. Doe het ook alleen met het toetsenbord: Tab door de
  stappen, Delete op een stap, de pijltjes op de schuiven, en in de vraag Escape of Tab en Enter.
  Kijk in `%AppData%\BuurmansRgb\effects.json`.
- Maak twee scènes en kies er een in het tray-menu; geef een scène een tijd een minuut
  verder en met "+ Nog een tijd" een tweede een minuut daarna (zet er tussendoor een kleur), of
  `notepad.exe`, en start en sluit Kladblok. Een tijd weghalen gaat met "−"; de kaart zegt dan
  bijv. "Elke dag om 21:00 en nog 1", of weer alleen de ene tijd. Verwijder een scène met de
  moersleutel en "Verwijderen": de vraag is donker zoals de app, met "Annuleren" en
  "Verwijderen", ook op een Engelse Windows; met Verteller aan hoor je de vraag.
- Zet op Apparaten een apparaat uit, kies het bij Kleur en sleep een schuif: het gaat aan bij de
  eerste kleur, één keer, en zijn schakelaar gaat mee; de andere apparaten blijven zoals ze waren.
  Het apparaat loopt mee met de schuif, ook met de pijltjes, en rechtsonder komt "Opgeslagen ✓".
  Zet een scène aan en kies daarna een vaste kleur: de scène staat niet meer aan (geen witte rand
  op Scènes), en bij Instellingen zegt "Na een herstart" weer "de kleur en het effect van elk
  apparaat".
- Open Instellingen: onder "Als de pc slaapt of vergrendeld is" staat "Na een herstart" met wat
  terugkomt. Zet een scène aan of kies een andere keuze bij slaapstand: het blok loopt mee. Geef
  een scène een tijd en zet "Gemiste tijden inhalen" aan: onder de opsomming staat dat die scène
  bij het starten aankomt; zet het inhalen uit en de regel gaat weg. Zet "Starten met Windows" uit
  (in het tray-menu of bij "Opstarten"): het blok zegt dat de verlichting na een herstart niet
  vanzelf terugkomt, met de knop "Starten met Windows aanzetten"; na de knop staat de schakelaar
  aan en de focus erop. Let op: dit zet echt de autostart van deze pc om
  (`HKCU...Run`); de tests doen dat met `FakeAutoStart` en de nep-engine.
- Zet op Apparaten onder "Uit en aan op tijd" de schakelaar van "Uit om" aan: er staat 23:00 op
  elke dag, en bij Scènes heeft "Alles uit" nu "Elke dag om 23:00". Geef "Alles uit" daar een
  andere tijd: Apparaten loopt mee. Zet "Uit om" een paar minuten verder (typ de tijd en Enter)
  en "Aan om" een paar minuten daarna, kies een regenboog en wacht: alles gaat uit en daarna komt
  de regenboog terug. Verwijder "Alles uit": "Uit om" blijft staan en zet om die tijd alles uit
  met de eigen kleur. "Na een herstart" bij Instellingen noemt de tijden. Doe dit met `USERPROFILE` en
  `APPDATA` naar een testmap (zie "Metingen"), en niet naast een engine die al draait: de mutex
  en de events van de engine gelden voor de hele Windows-sessie.
- Kies bij Kleur het effect "Kleurenloop", klik op de tweede kleur (dikke witte rand) en sleep
  de schuif Blauw: het vakje en het voorbeeld lopen mee.
  Klik op de derde kleur: de tweede houdt zijn nieuwe kleur, ook na het opnieuw starten van de
  engine. Hetzelfde met een paar gekozen LED's in het voorbeeld. Voeg met + kleuren toe tot
  twaalf: de vakjes staan in twee rijen van zes, + staat rechts naast de eerste rij en wordt
  grijs. Maak het venster smaller: de rijen blijven zes breed, en waar + en − er niet meer naast
  passen, staan ze eronder.
- Zet Verteller aan (Ctrl+Win+Enter), kies bij Kleur "Kleurenloop" en ga met Tab naar een vakje
  van de kleurenloop: Verteller zegt het nummer, een kleurnaam en de hex-code, bijv. "Kleur 1:
  geel, #FFFF00", en een vaste kleur bij zijn naam met een kleine letter ("Kleur 3: fel blauw,
  #0000FF"). Wijs een vakje aan: de tooltip zegt hetzelfde. Een eigen kleur ("Eigen kleur: oranje,
  #FF8800") en een stap van een eigen effect noemen de kleur net zo.
- Kies bij "Hele huis" het effect "Komeet": boven het mengpaneel staat één vakje in de kleur
  van het apparaat. Voeg met + twee kleuren toe en geef ze een andere kleur: de ventilator krijgt elke
  ronde de volgende kleur (klap zijn kaart open). Kies "Vuur" (de warme kleuren staan klaar), maak er donkerblauw, blauw,
  lichtblauw en wit van, en kies weer "Komeet": die heeft zijn eigen kleuren nog. Bewaar het als
  scène: de kaart toont de kleuren. Kies ook "Scanner" en "Fonkelen" met een paar kleuren.
- Kies bij Kleur het effect "Regenboog", bij "Hele huis" en bij één apparaat: het blok onder de
  tegels zegt "Regenboog maakt zijn eigen kleuren. …" en heeft geen mengpaneel. Kies Statisch: het
  mengpaneel is terug en een nieuwe kleur gaat meteen op het apparaat.
- Kies bij Kleur "Fel blauw" onder "Kleuren" en klik + onder "Eigen kleuren": het vakje
  komt erbij en + wordt grijs. Meng een andere kleur en zet die er ook bij. Sluit de app en open
  hem weer: de eigen kleuren staan er nog (`customColors` in `settings.json`). Ga met Tab naar
  een eigen kleur en druk Delete: hij is weg en de focus staat op het volgende vakje of op +.
  Rechts klikken en "Weghalen" doet hetzelfde. Met een tweede instellingen-app open zie je het
  daar meteen.
- Klik bij Apparaten op "Verversen": de knop zegt even "Zoeken…" en de lijst blijft staan. Zonder
  OpenRGB verschijnt onder de kop de melding dat OpenRGB niet bereikbaar is; met Tab naar de knop
  en Spatie gaat hetzelfde, en de focus blijft op de knop.
- Vink in het tray-menu "Effecten pauzeren" aan: de statusregel bovenaan Apparaten en Kleur
  toont de pauze met "Hervatten". Op Kleur staat boven de kaarten van het voorbeeld ook de regel
  "Knipperen en Tellen kunnen niet zolang de effecten gepauzeerd zijn." met een tweede
  "Hervatten", en Knipperen en Tellen zijn grijs met leesbare tekst; met Tab kom je op dat
  "Hervatten", niet op de regel. Klik het: de regel gaat weg en de knoppen doen het weer. Zo zie
  je de regel zonder hardware, met de gesimuleerde apparaten.
- De statusregel met meer meldingen tegelijk: zet "Animatie-effecten" van Windows uit (zie
  "Minder beweging"; in Windows Sandbox of een virtuele machine) en pauzeer via het tray-menu:
  de pauze staat in de regel, rechts staat "Details" (met Tab te bereiken, een schermlezer hoort
  "Details: nog 1 melding"); klap het uit en kies daar "Laten lopen". Start de engine daarnaast
  zonder OpenRGB met `"hadRealDevices": true` in `settings.json` (in een profiel in een
  werkruimte, zie "Metingen"): de regel zegt dat de verbinding weg is, met "Opnieuw verbinden",
  de pauze staat onder Details, en rechtsboven staat "Geen verbinding met je apparaten" met
  "Herstarten". Die knop herstart echt (UAC, de app gaat dicht en komt terug): alleen klikken als
  je dat wilt zien; de tests doen het met een nep-engine.
- De startscènes: start de engine in een leeg profiel (in een werkruimte, zie "Metingen"; niet
  naast een engine die al draait, want de mutex en de events gelden voor de hele sessie). Op
  Scènes staan Alles uit, Gamen, Pastel, Regenboog en Rustig wit, en in `engine.log` staat "A
  new installation: made the start scenes …". Verwijder ze alle vijf en herstart: de pagina zegt
  "Nog geen scènes. Een scène bewaart …" en ze komen niet terug, ook niet als je ook
  `profiles.json` weghaalt (`startScenesCreated` in `settings.json`). Een profiel met al een
  `profiles.json` en zonder die regel, zoals na een update, krijgt ze niet.
- Start zonder OpenRGB: onder "Apparaten in huis" staat dat dit nep-apparaten zijn, zonder link
  ernaast. Ga met Tab naar "Hoe komt een apparaat erbij?" en druk Spatie: je bent bij
  Instellingen, met bij OpenRGB de uitleg dat OpenRGB de apparaten toevoegt. Zet daar
  "Altijd": terug bij Apparaten is de regel weg; met "Automatisch" is hij er weer. Wijs "Hoe komt
  een apparaat erbij?" aan: de tooltip zegt dat OpenRGB de apparaten toevoegt. Open een
  gesimuleerd apparaat bij Kleur: de zones heten in het Nederlands ("Binnenring", "Kanaal 2").
  Een `settings.json` met `"zoneLengths": { "simulated-argb": { "ARGB 2": 15 } }` geeft "Kanaal 2"
  nog steeds 15 LED's.
- Zet bij Instellingen "Nooit": de gesimuleerde apparaten verdwijnen meteen.
- Druk Ctrl+Alt+Shift+U en Ctrl+Alt+Shift+A terwijl een ander venster de focus heeft: de
  gesimuleerde apparaten gaan uit en aan. Zet bij Instellingen "Sneltoetsen voor alles aan en uit"
  uit: de toetsen doen niets meer en staan niet meer naast de items in het tray-menu.
- Ga naar Instellingen: bij "Licht op de achtergrond" staat wat de engine gebruikt
  (eerst alleen het geheugen, na 2 s ook de CPU), elke 2 s bijgewerkt. Kies "Instellingen
  bewaren…" en bewaar de zip in een testmap; open hem in Verkenner: `settings.json` en, als je
  scènes of eigen effecten hebt, `profiles.json` en `effects.json`. Verander iets (een kleur,
  een scène verwijderen) en kies "Instellingen terugzetten…" met die zip: na "Terugzetten" staat
  alles meteen terug, en "Map met instellingen en logs openen" toont in `backups` een kopie van
  hoe het was. Een willekeurige andere zip geeft "Dit bestand bevat geen bewaarde instellingen
  van buurmansRgb." en verandert niets. Doe dit met een engine met `APPDATA` naar een testmap
  (zie "Metingen"), zodat je eigen instellingen blijven staan.
- Ga naar Instellingen en scrol naar onderen: daar staat het versienummer, zonder "Handleiding"
  (die link verschijnt pas als `AppInfoViewModel.GuideAddress` een adres heeft). "Logbestand
  openen" opent `engine.log` in Kladblok, ook als je de engine eerst afsluit. "Starten met
  Windows" volgt het tray-menu: vink het daar aan of uit en kijk naar de schakelaar. Let op: die
  schakelaar (en het tray-item) schrijft echt in
  `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`, ook van een engine met `APPDATA` naar een
  testmap; zet hem daarna terug zoals hij stond.
- Open `%AppData%\BuurmansRgb\settings.json` in Kladblok of VS Code terwijl de engine en de app
  draaien, zet `framesPerSecond` op 10 en `color` op `"#FF0000"` en sla op: binnen een seconde
  staan "Vloeiendheid" bij Instellingen en de kleur bij Kleur mee. Sla daarna een komma te veel
  op: er verandert niets en `engine.log` noemt het; haal de komma weg en sla weer op.
- De melding over andere RGB-software zonder die software: de engine kijkt alleen naar de naam
  van het proces, dus een kopie van een onschuldig programma onder een naam uit
  `OtherRgbSoftwareList` is genoeg. Kopieer bijvoorbeeld `C:\Windows\System32\PING.EXE` naar een
  map buiten de repo als `SignalRgb.exe` en start `SignalRgb.exe -n 600 127.0.0.1` (dat draait
  tien minuten zonder iets te doen). Klik bij Apparaten op "Verversen": de statusregel zegt
  "SignalRGB draait ook en kan je kleuren overschrijven." met "Uitleg" en "Niet meer melden";
  Uitleg klapt eronder uit hoe je het afsluit (de link "Meer in de handleiding" pas met een
  `GuideAddress`), en in `engine.log` staat "Other RGB software checked in … ms: SignalRGB.". Een tweede naam (`iCUE.exe`) geeft een tweede melding onder Details. "Niet meer
  melden" zet `"dismissedOtherRgbSoftware": ["signalrgb"]` in `settings.json`; haal het daar weg
  en de melding is binnen een seconde terug. Stop de kopie op zijn PID en kies weer "Verversen":
  de melding is weg. Een tweede OpenRGB naast de service kun je zo niet nadoen: daarvoor moet er
  ook een `OpenRGB.exe` in sessie 0 draaien (zie "Zelf testen op echte hardware").

## Hoe de engine werkt

- **Opbouw van `LightingController`** (`lichtcontroller-opsplitsen`): één klasse in
  partial-bestanden: `LightingController.cs` (de toestand, de verlichting en de render),
  `.Devices` (apparaten zoeken, verversen en zones), `.Pause`, `.Options` (fps, apparaten
  tijdens de pauze, overgang, zones gelijk), `.Flash`, `.Count` (LED's tellen) en `.Fade`. Ze
  staan in `Lighting/Rendering/`, behalve `.Devices` (`Lighting/Devices/`) en `.Count`
  (`Lighting/Zones/`); zie ook "Mappen en namespaces". Ze delen één lock (`_gate`); een
  methode met `Locked` aan het eind loopt onder die lock, en events gaan altijd buiten de lock.
  Een wijziging van de verlichting loopt via `Mutate` (lock, wijzigen, renderen als er iets
  veranderde, `Rendered` en `LightingChanged` buiten de lock), een optie via
  `SetOption` (hetzelfde, met het eigen event van de optie). Alleen `PausedLights` gaat buiten
  `SetOption` om: dat meldt zijn wijziging met try/finally ook als een apparaat faalt. Hulpklassen
  zonder eigen lock, zoals `CustomEffectPlayers` (de `StepEffect` per eigen effect),
  `LedColorStore`, `LedOverlayStore` en `DeviceOutputs`, zeggen in hun commentaar "Not
  thread-safe: LightingController uses it under its lock". Een nieuw deel krijgt een eigen
  partial-bestand of hulpklasse, geen tweede lock.
- **Smalle interfaces** (`smalle-controller-interfaces`): een klasse die de controller gebruikt,
  vraagt alleen wat ze nodig heeft, naar het voorbeeld van `ILightingStateSource`:
  `IDeviceSource` (apparaten, `DevicesChanged`, `ResizeZone`; `SimulatedDevicesSwitch` en
  `ZoneLengthKeeper`), `IZoneCountTarget` (`ZoneCounter`) en `ICustomEffectSink`
  (`CustomEffectLibrary`). Een test van zo'n klasse mag een kleine fake gebruiken. De twee
  LED-stores schrijven een stuk kleuren met `LedRuns.Write`.
- **Render-loop:** alleen als minstens één apparaat een bewegend effect toont, draait een
  `PeriodicTimer` op `framesPerSecond`; ook tijdens het knipperen. Een frame stuurt alleen de
  apparaten waarvan de kleuren veranderden, en alloceert niets zolang de instellingen-app dicht
  is. Gaat een frame mis, dan probeert het volgende het opnieuw.
- **Overgang naar een scène:** `LightingController.Replace` en `SetLighting` met `fade: true` (een
  scène via `ProfileLibrary.Show`, "Uit om", "Alles aan" en "Alles uit" in het tray-menu, de
  sneltoetsen en `SetOnAsync` voor alle apparaten) nemen onder de lock de verlichting van vóór
  de wijziging (`StateLocked`), zetten de nieuwe erin en roepen dan, vóór `RenderLocked`,
  `FadeLocked` aan: alleen een apparaat waarvan de `DeviceLighting` of, bij het effect Per LED,
  de per-LED-kleuren (`LedColorStore.SameAs`, een `null` aan het eind telt als geen kleur) of,
  bij een apparaat dat aan staat, de laag boven het effect (`LedOverlayStore.SameAs`, over de
  LED's die het nu heeft) verschillen, gaat over; een apparaat dat gelijk blijft, loopt door
  zoals het was, ook midden in een eigen overgang (die begint niet opnieuw). Dat
  `DeviceOutput` rendert met `BeginFade` de kleuren van dat moment (ook halverwege een overgang)
  in een eigen buffer die het één keer maakt en daarna hergebruikt, en mengt elk frame daarna
  `RgbColor.Lerp` van die buffer naar het nieuwe effect, op de enginetijd (`SceneFade`, 0–2 s,
  `sceneFade` in `settings.json`). Zolang een apparaat overgaat, telt het als bewegend, dus loopt
  de render-loop ook bij een statisch effect, en het frame dat de overgang afmaakt zet hem weer
  stil. Tijdens een pauze, met 0 s en zonder verlichting gaat een wissel direct. Het begin van een
  pauze (ook slaapstand, scherm uit en vergrendelen) en `Dispose` maken een lopende overgang meteen
  af met `StopFadesLocked` en sturen de eindkleuren, zoals een flits; een nieuwe apparatenlijst
  maakt nieuwe `DeviceOutput`s zonder overgang. Niets wacht dus op een overgang. Een eigen
  wijziging zonder `fade` (`SetLighting`, `SetLedColors`, `SetOverlay`, `Replace`) roept
  `EndFadesLocked` aan: de overgang van het apparaat dat ze raakt eindigt (bij een globale
  wijziging van elk apparaat), en de `RenderLocked` daarna stuurt de nieuwe kleuren en zet de
  render-loop stil als niets meer beweegt. Een `SetOverlay` die de laag laat zoals hij was
  (`LedOverlayStore.Set` geeft `false`) verandert niets: geen render, geen `LightingChanged`, en
  een overgang loopt door.
- **Laag boven het effect** (`toetsenbord-laag`, "Als laag boven het effect" in de
  Per-LED-editor): `LedOverlayStore` bewaart per apparaat een `RgbColor?` per LED (`null` toont
  het effect), zonder `null`s aan het eind en hooguit 4096 LED's; een lijst zonder kleur valt weg.
  Hij hoort bij de verlichting: `LightingState.Overlays` (standaard leeg), `overlay` in
  `settings.json` en `profiles.json` (`LightingStateSettings`), per apparaat in een gedeelde
  scène (`SharedDevice.Overlay`, alleen als het apparaat er een heeft) en mee met
  `WithDevicesFrom` bij een scène van een paar apparaten. `RenderLocked` geeft elk
  `DeviceOutput` met `ShowOverlay` de lijst van de store (bij een apparaat dat uit staat een lege:
  uit is uit). `ShowOverlay` maakt alleen bij een andere lijst (de store houdt dezelfde instantie
  tot hij verandert) twee arrays: de LED's met een laagkleur binnen het aantal LED's van nu en hun
  kleuren. `RenderLighting` kopieert die na het effect en vóór de helderheid (een gedimd apparaat
  dimt zijn laag mee) en vóór de overgang (een scène met een andere laag gaat over); Tellen en
  een flits gaan erover. Een frame alloceert dus niets, en een statisch effect met een laag heeft
  geen render-loop. Een LED voorbij het eind (een zone die nu korter is) slaat hij over en blijft
  bewaard. IPC: `GetOverlayAsync` (een per LED van nu) en `SetOverlayAsync` (een `null` haalt de
  laag weg); het effect blijft, `LightingChanged` volgt. De app: `LedEditorViewModel.PaintsLayer`
  kiest waar een kleur heen gaat (`PaintLayer`, `FillLayerGradient`, `RemoveLayer` geven een
  lijst `LayerEdit`s, één per aaneengesloten stuk gekozen LED's), `LedEditCoordinator.SendLayer`
  stuurt ze met `PostRuns` als één plek in de wachtrij (sleutel: soort, apparaat en de gekozen
  LED's).
- **Effecten:** `EffectCatalog` maakt per apparaat een effect met de kleur, de per-LED-kleuren,
  de kleurenloop, `EffectColors` (de eigen kleuren van Fonkelen, Komeet, Scanner en Vuur; zonder
  lijst de kleur van het apparaat of `DefaultFire`) en een seed (`SeedOf`, FNV-1a over het id), zodat
  Fonkelen en Vuur per apparaat anders lopen en na een herstart hetzelfde.
  Wat de app en de engine per effect weten, staat op één plek: de tabel `EffectTraits` in
  `Contracts`, één rij per effect-id (beweegt het, toont het de kleur van het apparaat, neemt het
  een eigen kleurenlijst, welke kleuren zonder lijst, kan het een richting hebben), plus
  `EffectTraits.Custom` voor een eigen effect en `EffectTraits.Unknown` voor een onbekende id.
  `EffectIds.IsAnimated`, `EffectIds.UsesDeviceColor`, `EffectColors.Takes`, `EffectColors.Default`
  en `EffectDirection.Applies` zoeken daarin op en houden hun naam, zodat een oudere app met een
  nieuwere engine blijft werken. Een nieuw effect krijgt dus een constante in `EffectIds`, een rij in
  `EffectTraits` en een in `EffectCatalog`: `EffectTraitsTests` faalt als een id van `EffectIds`
  geen rij heeft, `EffectCatalogTests` als de catalogus en de tabel niet dezelfde id's hebben, en
  rendert elk effect in twee kleuren van het apparaat en faalt als de rij niet klopt met wat het
  effect doet (beweging, kleur van het apparaat, richting). De app leidt er alleen uit af wat de kiezer met de kleur doet
  (`MainViewModel.SetPickerMode`): heeft het effect geen lijst, loop of stappen die de
  kleur krijgen en gebruikt het de kleur van het apparaat niet, dan is `ColorPicker.IsUnused`
  waar: een gemengde kleur gaat dan nergens heen. Kaart 4 is dan `ColorCardContent.NoColor`
  (`MainViewModel.ColorCard`): de kop "Geen kleur nodig" (`NoColorHeader`) en één zin met de naam
  van het effect (`NoColorText`; de richting alleen als het effect er een heeft,
  `IsDirectionVisible`), zonder mengpaneel. Zo krijgt een later effect zonder kleur die
  kaart vanzelf.
- **Schermopname (`schermsync`):** de engine praat alleen met `IScreenFrameSource`:
  `Follow(monitoren, fps)` zegt welke monitoren nodig zijn, `Read` kopieert het laatste beeld in een
  `ScreenFrame` dat het effect hergebruikt. `LightingController.Screen` roept `Follow` aan als de
  verlichting of de pauze verandert, met elke monitor één keer, en met een lege lijst als geen
  apparaat dat aan staat Scherm heeft of als er gepauzeerd is.
  - **Eigen proces:** `CaptureProcessFrameSource` start `BuurmansRgb.Capture.exe` naast de engine
    bij de eerste monitor en stopt hem bij de laatste. Zo komt er geen Direct3D in de engine (zie
    "Metingen"). Een andere bron, bijvoorbeeld in de engine, vervangt alleen deze klasse.
  - **Het kanaal** is stdin en stdout van dat proces: anonieme pipes zonder naam, die geen ander
    programma kan openen. Naar het proces gaat een `FollowCommand`, terug komt per nieuw beeld een
    `FrameMessage` (een vaste kop en de beeldpunten, hooguit 80 aan de lange kant), in buffers die
    blijven bestaan. Een beeld komt nooit in een log, een bestand of het voorbeeld.
  - **Nooit achterblijven:** het proces zit in een jobobject dat het afsluit als de engine weg is, en
    het stopt ook zelf als stdin dichtgaat. Valt het proces uit, dan start de engine het opnieuw na
    1 s, telkens dubbel zo lang tot 1 minuut; na een minuut goed draaien begint dat weer bij 1 s.
  - **Opnemen** (`src/BuurmansRgb.Capture`): per monitor een `MonitorCapture` met
    `DuplicateOutput1` in BGRA8, met een terugval op `DuplicateOutput`. De videokaart verkleint het
    beeld met mipmaps, dus alleen het kleine beeld komt naar de processor. Een beeld met
    `LastPresentTime` 0 (alleen de muis) telt niet. Het manifest staat op Per-Monitor-V2: zonder
    weigert `DuplicateOutput1`.
  - **Herstel:** `RecoveryPolicy` begint na een verloren opname meteen opnieuw en wacht bij herhaling
    100, 200, 400, 800 en dan 1000 ms; zonder toegang (UAC, het vergrendelscherm) 2 s. De teller
    gaat pas terug naar 0 bij een echt beeld. Na elk verlies zoekt het proces de monitor opnieuw op
    aan zijn apparaatpad en maakt het een nieuw Direct3D-apparaat, want het nummer en de videokaart
    kunnen intussen anders zijn. Een onverwachte fout stopt het proces, en dan geldt de herstart
    hierboven.
  - **In `engine.log`:** `CaptureProcessLog` schrijft de start (met proces-id), welke monitoren het
    proces volgt, de foutcode bij het stoppen en elke herstart. `MonitorLog` in het proces meldt per
    monitor het eerste beeld, waarom de opname niet lukt of wegvalt (de aanroep met de naam en de
    waarde van de HRESULT) en wanneer hij terug is, alleen als er iets verandert. Dat gaat via stderr
    naar de engine. Staat er geen "the first image came in", dan kwam er geen beeld. Grens per uur:
    200 foutregels per monitor, 2000 regels van het proces (start, stop en alle monitoren samen) en
    2000 van de bron; daarna één regel tot wanneer ze wegblijven. De regel dat een monitor terug is,
    valt niet onder de grens van `MonitorLog`: er is er hooguit één per geschreven fout, dus het log
    eindigt niet op een fout terwijl de opname werkt. Nooit beeld of kleuren.
  - **Een stil scherm** geeft geen nieuwe beelden: het laatste blijft gelden, ook voor een WLED die
    er later bij komt.
  - **Monitoren** herkent de engine aan het apparaatpad van DisplayConfig, niet aan het nummer. Een
    leeg pad is de hoofdmonitor. `ScreenMonitorsChanged` meldt de app een andere lijst.
  - **Rekenen:** `ScreenMapper` zoekt per LED zijn stuk rand één keer per beeldmaat op en neemt het
    gemiddelde in lineair licht. `ScreenSyncEffect` vloeit daarheen op de tijd (dus gelijk bij 30 en
    60 fps) en maakt bijna-zwart zwart. `ColorStrength` verlaagt daarvoor de twee laagste
    kanalen ten opzichte van het hoogste (de curve van een monitor bij de standaard van 60 %), want
    WLED zet live kleuren standaard zonder gamma op de LED's.
  - **Indeling:** `ScreenLayout` heeft alles voor de editor (monitor, LED's per zijde,
    beginhoek, richting, gat, diepte, vloeiing, kleurkracht). `IEngineApi.SetScreenLayoutAsync` zet hem,
    `LightingInfo.Screen` geeft hem terug, en `settings.json` en `profiles.json` bewaren hem onder
    `screen`. `ScreenLayout.PlaceLeds` zegt waar elke LED zit; `ScreenMapper` en de tekening in de
    app gebruiken dezelfde plekken.
  - **Editor:** `ScreenLayoutEditorViewModel` met `ScreenLayoutEditor` (XAML) en `ScreenLayoutView`
    (de tekening). Elke klik of stap van de schuif gaat meteen weg; wacht er al een wijziging op de
    engine, dan vervangt de nieuwe die. De engine bewaart pas een seconde na de laatste
    (`EngineSettingsSaver`). Een WLED die weg is, weigert de engine, en dan toont de app de melding.
  - **Monitoren herkennen** doet de app zelf: `MonitorNumbers` leest bij elke klik de plek van de
    monitoren, `MonitorNumberPlace` rekent het vak uit in echte beeldpunten en
    `MonitorNumberWindow` toont het 4 s zonder focus en zonder knop in de taakbalk. Het nummer is de
    plek in de lijst van de engine (hoofdmonitor eerst), hetzelfde als voor de naam in de keuze.
- **WLED's zoeken** doet de instellingen-app, alleen na een klik op Zoeken; de engine doet er niet aan
  mee.
  - `MdnsWledFinder` stuurt per netwerkadapter een mDNS-vraag naar `_wled._tcp.local` (na 0, 1 en 2 s)
    en stopt na 3 s. De vraag gaat vanaf een tijdelijke poort, niet vanaf 5353, zodat een WLED
    rechtstreeks naar die poort antwoordt en de app geen poort 5353 hoeft te openen.
  - `MdnsWledMessage` leest het antwoord en vertrouwt niets: hooguit 9000 bytes, verwijzingen alleen
    terug, een naam van één gewoon label met `.local`, en alleen een privé of link-local IPv4-adres.
    Alleen wat daardoorheen komt, bereikt de lijst en `wledDevices`. Het SRV-record moet in het
    antwoord zitten; WLED stuurt SRV, TXT en A in één pakket.
  - **Firewall:** Windows laat een antwoord op een eigen multicastvraag 3 s door
    ([Microsoft](https://learn.microsoft.com/en-us/windows/win32/api/netfw/nf-netfw-inetfwpolicy2-get_unicastresponsestomulticastbroadcastdisabled)),
    tenzij een beheerder dat uitzet. Daarom duurt het zoeken niet langer. Dat Windows niets vraagt,
    staat daar niet; dat is een verwachting tot stap 9 van "WLED" is gedaan.
  - **Bronnen:** WLED meldt `_wled._tcp` op poort 80 met `mac` in het TXT-record, zolang er een
    mDNS-naam is ingesteld
    ([wled.cpp](https://raw.githubusercontent.com/wled/WLED/main/wled00/wled.cpp)). Dat een vraag van
    een andere poort dan 5353 een rechtstreeks antwoord krijgt, staat voor de ESP32 in
    [mdns.c](https://raw.githubusercontent.com/espressif/esp-protocols/mdns-v1.2.5/components/mdns/mdns.c)
    en voor de ESP8266 in
    [LEAmDNS_Control.cpp](https://raw.githubusercontent.com/esp8266/Arduino/master/libraries/ESP8266mDNS/src/LEAmDNS_Control.cpp).
- **Richting:** zonder `Direction` (null) rendert een effect over de buffer van het apparaat zoals
  altijd, met `i / n` per LED. Met een richting rekent `DeviceOutput` bij de eerste `Show` met een
  andere hoek (en voor elke nieuwe apparatenlijst, die nieuwe outputs maakt) per LED zijn plek uit
  (`LedPlaces.Along`: per zone de plekken van `LedPlaces.Of`, geprojecteerd op `x·cos θ + y·sin θ`,
  per zone geschaald naar zijn deel van `0` tot `1` in de volgorde van de zones) en geeft die aan
  een `IDirectedEffect` (Regenboog, Golf, Kleurenloop) in plaats van de index; een frame
  alloceert zo niets. Met "Zones gelijk" krijgt de langste zone de plekken van zichzelf alleen.
  De instellingen-app rekent `LedPlaces.Of` niet zelf uit, maar tekent met dezelfde bouwstenen:
  een fan-ring met `LedPlaces.IsRing` en `LedPlaces.OnRing`, toetsen met `LedPlaces.Place` en
  `WideKeys.Widen`. Een brede toets beslaat in het voorbeeld al zijn vakjes; alleen de engine
  neemt het midden ervan als plek. Een zone zonder vorm tekent het voorbeeld in regels
  (`LedPlaces.Wrap`), terwijl de engine er één lijn van links naar rechts van maakt.
- **Eigen effecten:** `CustomEffectLibrary` houdt de eigen effecten (`CustomEffect` in
  `Contracts`: een `id` als `custom:1a2b3c4d`, een naam en 1–32 `CustomEffectStep`s) in het
  geheugen en schrijft `effects.json` (`JsonCustomEffectStore`, naast `profiles.json`) een seconde
  na de laatste wijziging, zoals `EngineSettingsSaver`, en bij `Dispose` (na de host); een
  bestand dat niet te schrijven is, probeert dezelfde timer een seconde later opnieuw (en een
  volgende wijziging of het afsluiten ook).
  De verlichting en de apps krijgen een wijziging meteen. `EngineHost` leest het bij het starten,
  vóór `Apply` van de verlichting. Elke nieuwe lijst gaat naar
  `LightingController.SetCustomEffects`, die per effect één `StepEffect` maakt (in `Effects`, voor
  alle apparaten samen: het houdt niets bij tussen frames; een effect met dezelfde stappen, zoals
  na een nieuwe naam of een wijziging van een ander effect, houdt het zijne), de apparaten die
  het tonen meteen opnieuw rendert en een verlichting met een effect dat weg is op Statisch zet
  (als wijziging, zodat het bewaard wordt). `Apply` en `Replace` doen dat ook voor een scène of
  `settings.json` met zo'n effect; `SetLighting` weigert een `custom:`-id die er niet is. Dat
  alles pas na de eerste `SetCustomEffects`: is `effects.json` bij het starten niet te lezen
  (`IOException`), dan krijgt de controller niets, houdt de verlichting de `custom:`-id en toont
  het apparaat zijn kleur tot de library het bestand wel leest: een tweede timer van dezelfde
  `TimeProvider` probeert het elke `LoadRetryDelay` (5 s) tot het lukt en stopt bij `Dispose`, en
  een vraag (`Effects`, `Save`, `Delete`) leest het ook. De eerste lezing die lukt geeft
  `Changed`, dus `CustomEffectsChanged` naar de apps. Een app die bij het verbinden een
  geweigerde `GetCustomEffectsAsync` krijgt, verbindt zonder eigen effecten
  (`CustomEffectsCoordinator.GetCustomEffectsOrNoneAsync`) en haalt ze bij die
  `CustomEffectsChanged` op. `LightingSettings` laat een `custom:`-id staan
  (`EffectCatalog.IsValidId`), zodat een effect
  dat even niet te lezen is de verlichting niet meteen kwijtraakt. `StepEffect` zoekt per frame
  zijn stap in een array van begintijden (hooguit 32) en rekt een patroon uit met dezelfde
  formule als "Zones gelijk"; de snelheid komt, zoals bij elk effect, van `EffectClock`.
  `IEngineApi`: `GetCustomEffectsAsync`, `SaveCustomEffectAsync` (een lege `Id` is een nieuw
  effect), `DeleteCustomEffectAsync` en `CustomEffectsChanged`; `GetEffectsAsync` geeft alleen de
  effecten van de engine. In de app maakt `CustomEffectsCoordinator` de effecten (`Options`) uit
  beide;
  `EffectTilesViewModel` maakt daar de effecttegels van (een per effect van de engine en één
  "Eigen effect") en de keuzelijst van de eigen effecten in kaart 4 ("Jouw effect"), en
  `CustomEffectEditorViewModel` is de editor; elke wijziging gaat als het hele effect, in de
  wachtrij met de `id` als sleutel, zodat een slepende schuif weinig aanroepen geeft. Weigert de
  engine een wijziging, een nieuw effect of verwijderen (een naam die een andere app net nam, een
  effect dat weg is), dan haalt de app de lijst opnieuw op en toont die, ook als hij een lijst
  na `CustomEffectsChanged` om een wachtende wijziging liet liggen.
  De zin onder de effecttegels is `EffectOption.Description`: voor een ingebouwd effect
  `EffectDescription_<id>` uit de `Strings.resx` van de app, voor een eigen effect
  `CustomEffectDescription` met het aantal stappen, dat `ShowEffects` op de `EffectOption` bijwerkt.
  Een nieuw ingebouwd effect heeft dus `Effect_<id>` en `EffectDescription_<id>` nodig, anders
  faalt `EffectOptionTests`.
  Een eigen effect mag niet heten als een ingebouwd effect, want dan staat die naam twee keer in
  de effecten van de app. De namen zijn UI-teksten van de app (`Effect_<id>` in zijn `Strings.resx`); de
  engine toont geen effectnamen, maar heeft dezelfde in zijn eigen `Strings.resx`, zodat hij
  zonder de app kan weigeren (`EffectNames.IsBuiltIn`, net als een dubbele naam in
  `CustomEffectLibrary.Save`) en ook `effects.json` kan nakijken. `EffectNamesTests` leest de
  `Strings*.resx` van de app (gekoppeld in het testproject) en houdt beide gelijk, ook voor elke
  vertaling: een vertaling van de app vraagt er een van de engine. Staat in `effects.json` een
  effect dat al zo heet (van vóór deze controle), dan gooit de library het niet weg; hij noemt
  het "Regenboog (eigen)" (of met een nummer als die naam ook bezet is), en het bestand krijgt de
  nieuwe naam bij de volgende wijziging. De app kijkt vóór hij iets stuurt
  (`CustomEffectsCoordinator.IsNameTaken`, met de namen van `GetEffectsAsync`) en zet de melding
  (`NameError`) onder het vak, een live region. Het vak schrijft de naam alleen bij Enter en als
  het de focus verliest (`UpdateSourceTrigger=Explicit`, met `CommitOnEnter` voor Enter en Escape en
  `CustomEffectEditor.xaml.cs` voor de focus): dan bewaart
  `CustomEffectEditorViewModel.EndNameEdit` een goede naam, of zet de echte naam terug met een
  melding die de geweigerde en de echte naam noemt (`CustomEffectNameTakenKept`,
  `CustomEffectNameEmptyKept`), zodat een schermlezer één melding hoort. Die melding gaat weg bij
  een goede naam, een ander effect of een nieuwe naam van de engine; dezelfde melding voor een
  volgende naam leest een schermlezer opnieuw voor. Escape zet met
  `CustomEffectEditorViewModel.CancelNameEditCommand` (`CommitOnEnter.CancelCommand`) de echte
  naam terug, zonder melding. `CommitOnEnter` (in `Views`) is er voor elk tekstvak dat pas telt
  bij Enter of als het de focus verliest: `IsEnabled` voor alleen Enter, zoals het tijdveld van "Uit om" en
  "Aan om" op Apparaten, een `CancelCommand` voor ook Escape (`CommitOnEnterTests`).
  `effects.json` met de hand aanpassen terwijl de engine draait, pikt hij niet op, net als
  `profiles.json` (zie `docs/ideas.md`).
- **Beelden voor het voorbeeld:** een render zegt `PreviewFrames` (één per verbonden app) alleen
  dat er iets nieuws is; een timer op de thread pool kopieert dan het nieuwste beeld en stuurt
  het, hooguit 20 keer per seconde, zodat de animatie nooit op de app wacht. De app zegt met
  `IEngineApi.SetFramesWantedAsync` dat ze geen beelden wil zolang ze geminimaliseerd is of een
  pagina zonder voorbeeld toont (Scènes, Instellingen); dan kopieert de engine niets. Met
  `SetFrameDevicesAsync` vraagt Kleur met één apparaat alleen de beelden van dat apparaat;
  Apparaten en "Hele huis" krijgen ze allemaal. Een beeld met maar een deel van de apparaten laat
  de strip op Apparaten ongemoeid.
- **Logging:** elke `Trace`-melding (`Trace.TraceError`, `TraceWarning`, `TraceInformation`) gaat
  naar `FileLog` in `BuurmansRgb.Platform`, die de engine (`engine.log`) en de instellingen-app
  (`ui.log`) bij het starten aanzetten; ook een onafgevangen exception komt erin. Zo blijft het
  één regel code om iets te loggen, zonder extra pakketten in de engine. DebugView ziet de
  meldingen ook nog.
- **IPC:** named pipe `BuurmansRgb.Engine.<sessie-id>` (alleen voor de eigen Windows-gebruiker)
  met StreamJsonRpc; de interface is `IEngineApi` in `BuurmansRgb.Contracts`. De engine meldt
  wijzigingen met events (`LightingChanged`, `DevicesChanged`, `PauseChanged`,
  `OpenRgbStatusChanged`, `SettingsSaved`, `FrameRendered`, `ProfilesChanged`, `OptionsChanged`;
  de app leest bij die laatste twee de scènes of de opties opnieuw). App en engine moeten van
  dezelfde versie zijn: de berichten hebben geen versienummer en veranderen soms van vorm (zo
  kreeg `SceneAutomation` een lijst `Times` in plaats van één tijd met zijn dagen). Daarom
  stopt de installer bij een update allebei (`PrepareToInstall`). Na het opstarten en na het
  sluiten van de laatste instellingen-app geeft de engine zijn ongebruikte geheugen terug aan
  Windows (`MemoryTrimmer`), en ook nadat het tray-menu dicht ging.
- **Opbouw van de instellingen-app** (`engine-sessie-in-de-ui`): `MainViewModel` houdt de
  verbinding met de engine niet zelf vast, maar in één `EngineSession` (intern). Die heeft de
  verbinding van nu (`Current`, `Api`, `HasConnection`, `Attach`, `Detach`) en de wachtrij
  (`CoalescingCallQueue`): `Post(sleutel, api => …)` zet een aanroep erin en doet niets zonder
  verbinding; `Read(sleutel, aanroep, tonen)` leest iets en toont het alleen als de verbinding
  nog dezelfde is; `TryCallAsync` roept direct aan en geeft een fout aan `OnCallFailed`; en
  `IsCurrent(verbinding)` en `WhenCurrent` zijn de controle of een antwoord niet van een oude
  verbinding komt. Die controle (`ReferenceEquals` met `Current`) staat alleen in `EngineSession`;
  ze vergelijkt verbindingen en niet `Api`'s, want de nep-connector van de tests geeft soms
  dezelfde `FakeEngineApi` opnieuw. `UiThread` (intern) onthoudt de `SynchronizationContext` van
  de UI: `Run` voert iets meteen uit als je al op de UI-thread bent en zet het er anders op,
  `Post` zet het er altijd op. Een view model dat iets van de engine toont, doet dat in
  `ReentrancyGuard.Run` (`IsActive`), zodat dat tonen niet als wijziging van de gebruiker terug
  naar de engine gaat.
  Een kind-view model van `MainViewModel` volgt een van twee patronen. **Puur:** het kent
  de engine niet en vraagt alles met events (zoals `AppInfoViewModel.Message`,
  `ProfilesViewModel` en `LampsViewModel`); `MainViewModel` luistert en zet het in de wachtrij.
  **Coördinator:** het krijgt de `EngineSession` en roept de engine zelf aan, met zijn eigen
  meldingen als het die heeft, via een event `Message` dat `MainViewModel` in de statusregel zet
  (`SettingsBackupViewModel`, `SharingViewModel`, `EngineOptionsCoordinator`, `SceneCoordinator`,
  `CustomEffectsCoordinator`); `LampSync`, `StillPreviewCoordinator`, `LedEditCoordinator` en
  `PreviewActionsCoordinator` hebben er geen en melden een fout via `EngineSession.OnCallFailed`.
  Sinds `mainviewmodel-opsplitsen`, `mainviewmodel-effecten-en-leds` en
  `voorbeeld-zonetelling-apart` hebben zes delen van `MainViewModel` zo'n eigen coördinator
  (intern): `StillPreviewCoordinator` (de frames, het stilstaande beeld van het voorbeeld en de
  flits), `EngineOptionsCoordinator` (de opties van Instellingen en de werkbalk op Kleur),
  `SceneCoordinator` (de scènes op Scènes, hun kaarten en de tijden van "Alles uit"),
  `CustomEffectsCoordinator` (de effecten van de engine en de eigen effecten in de effectkeuze,
  met de editor van kaart 4, die hij zelf maakt omdat die namen bij hem controleert),
  `LedEditCoordinator` (LED's kiezen in het voorbeeld en ze kleuren, per LED of in de laag) en
  `PreviewActionsCoordinator` (wat de gebruiker in het voorbeeld vraagt: een zonelengte, "Zones
  gelijk" en de telling naar de engine, een klik op LED's naar `LedEditCoordinator` en een flits
  naar `StillPreviewCoordinator`). Ze abonneren zich zelf op de events van de pure view models die
  ze krijgen; wat ze van `MainViewModel` nodig hebben (zoals het gekozen apparaat) krijgen ze als
  `Func<>`, en wat `MainViewModel` moet doen als event (zoals `SceneCoordinator.Loaded` of
  `LedEditCoordinator.LedsSent`, waarop het effect naar per LED gaat). Een view model kan zijn
  verzoeken ook als interface krijgen in plaats van als events: `PreviewViewModel` krijgt in zijn
  constructor een `IPreviewRequests` (in de app `PreviewActionsCoordinator`, in de tests
  `RecordingPreviewActions`). Omdat de coördinator dan bestaat vóór het voorbeeld, de stills en de
  LED-bewerking, krijgt hij die als `Func<>`. De commando's van de
  XAML (zoals `FillGradientCommand` en `NewCustomEffectCommand`) blijven op `MainViewModel` en
  sturen door. De publieke eigenschappen van `MainViewModel` bleven gelijk; waar nodig sturen
  ze door (zoals `WantsFrames`). De sleutels van een coördinator in de wachtrij die
  `OnCallSucceeded` moet kennen
  zijn `internal const` (zoals `SceneCoordinator.ProfilesReloadCall`). Elke coördinator heeft
  eigen tests (`<Naam>Tests`) op een `EngineSession` met een `FakeEngineConnection`, zonder
  `MainViewModel`; de `MainViewModel*Tests` testen het geheel.
  `MainViewModel` maakt zijn kinderen in de constructor, in een vaste volgorde: eerst de
  sessie, dan de kinderen die niets nodig hebben, dan die er een paar krijgen. Scènes tonen gaat
  binnen `SceneCoordinator` via `ShowProfiles` (de lijst, de kaarten en zo nodig welke scène aan
  staat), behalve bij het verbinden: `LoadAsync` leest eerst de namen, dan de tijden en dan pas de
  kaarten.
- **Verversen:** `IEngineApi.RescanDevicesAsync` laat elke `IRescannableDeviceProvider` tegelijk
  opnieuw zoeken (`LightingController.RescanDevicesAsync`) en neemt daarna hun lijsten over, zodat
  `DevicesChanged` vóór het antwoord over de pipe gaat. OpenRGB.NET kent geen rescan, dus
  `OpenRgbServerWatcher` schrijft `REQUEST_RESCAN_DEVICES` (140, zonder data en zonder antwoord)
  zelf op zijn verbinding; `OpenRgbDeviceProvider` wacht tot `RescanTimeout` (5 s) op de eerste
  `DeviceListUpdated` en zijn herlaadactie. Komt die niet, of is er geen verbinding, dan maakt hij
  een nieuwe verbinding die de oude pas vervangt als de apparaten geladen zijn. Een tweede vraag
  terwijl er een loopt, krijgt het antwoord van die eerste. De gesimuleerde provider meldt zijn
  lijst opnieuw; `SwitchableDeviceProvider` geeft het door zolang hij aan staat.
  De time-outs voor de lijst houdt `OpenRgbDeviceProvider` zelf bij, op zijn `TimeProvider`
  (`OpenRgbNetConnection.GetDevicesAsync` heeft er geen): bij verbinden `LoadTimeout` (5 s), bij
  herladen na een `DeviceListUpdated` (of na een lengte wijzigen) `ReloadTimeout` (30 s) zolang
  de verbinding openstaat. OpenRGB stuurt die melding als het begint te zoeken en geeft de lijst
  soms pas later (thuis met G HUB en Gigabyte Control Center open langer dan 5 s); daarom
  verbreekt een trage lijst de verbinding niet. `Closed` van de watcher stopt het wachten
  meteen: dat is wel "Lost the connection" en een nieuwe poging na `RetryDelay`. Geeft OpenRGB
  in 30 s niets terwijl de verbinding openstaat, dan haalt de provider die weg zonder "Lost the
  connection" en verbindt hij meteen opnieuw (pas als dat mislukt na `RetryDelay`). OpenRGB.NET
  wacht zonder time-out op een antwoord en koppelt het aan de oudste vraag met hetzelfde
  commando; een leesactie waar niemand meer op wacht, loopt dus door en neemt zijn eigen late
  antwoord. De volgende leesactie start daarna (een vervolgtaak, geen wachtende thread), zodat
  vragen en antwoorden niet uit de pas raken. Het antwoord van Verversen is een `RescanOutcome`
  (`Rescanned`, `Unreachable`, `ListNotLoaded`; bij meer providers telt `Unreachable` vóór
  `ListNotLoaded`), via `IEngineApi.RescanDevicesWithOutcomeAsync`. `RescanDevicesAsync` blijft
  voor een oudere app (`ListNotLoaded` is daar `true`, bereikt); een nieuwe app die een oudere
  engine treft, krijgt `RemoteMethodNotFoundException` (`EngineRpc.IsUnknownToEngine`) en vraagt
  het dan op de oude manier. `DeviceRescanViewModel.Finish` noemt bij `ListNotLoaded` de andere
  RGB-software die de app op dat moment kent.
- **Pauzeren:** via `SystemEvents.SessionSwitch` en `SystemEvents.PowerModeChanged` op de thread
  van het tray-icoon (`AutoPause`, `SystemSessionEvents`, `SystemPowerEvents`). Bij het starten
  vraagt de engine één keer of Windows al vergrendeld is (`WTSQuerySessionInformation`). Het
  scherm volgt hij met `RegisterPowerSettingNotification` voor `GUID_SESSION_DISPLAY_STATUS`
  (het scherm van de sessie van de engine) op een verborgen message-only venster op dezelfde
  thread (`SystemDisplayEvents` achter `IDisplayEvents`; `UnregisterPowerSettingNotification`
  bij afsluiten). Niet `GUID_CONSOLE_DISPLAY_STATE`, het scherm van de console: via Extern
  bureaublad is dat uit terwijl de gebruiker naar de sessie kijkt, en dan pauzeerde de engine
  meteen bij het starten. Windows stuurt de toestand meteen na het registreren, via de
  berichtenwachtrij; alleen 0 (uit) telt, 2 (gedimd) niet. Komt de sessie op een ander scherm
  (`ConsoleConnect` of `RemoteConnect` via `ISessionEvents`), dan registreert
  `SystemDisplayEvents` opnieuw (unregister en register), waarna Windows de toestand van dat
  scherm nog een keer stuurt: geen polling of timer, en er is geen API die de toestand van de
  sessie op aanvraag geeft. Dat geeft de eigen reden `PauseReasons.DisplayOff`, onder dezelfde
  `pauseOnLockAndSleep`. Ontgrendelen of verbinden beëindigt die reden ook, voor het geval
  Windows het aangaan van het scherm niet meldt. `Away` doet bij alleen een scherm dat uit is
  niet mee: dan kan er nog iemand achter de pc zitten. Elke reden die begint of eindigt komt
  met de redenen die dan nog gelden in `engine.log` (`PauseLog` in `LightingController.SetPaused`,
  het enige punt waar ook de pauze uit het tray-menu langskomt): "Effects paused (screen off).",
  "Pause ended (screen off); still paused: locked.". Een toestand die Windows opnieuw meldt
  zonder verandering schrijft niets.
- **Schermbeveiliging:** `SystemScreenSaverEvents` (achter `IScreenSaverEvents`) luistert naar
  dezelfde voorgrond-hook als de scènes (`ForegroundHook`, hieronder), zonder pollen. Komt een
  venster van een programma met de extensie `.scr` vooraan, dan vraagt hij
  `SystemParametersInfo(SPI_GETSCREENSAVERRUNNING)`; alleen als Windows zegt dat er een
  schermbeveiliging loopt, telt het. Die vlag zet Windows alleen voor een schermbeveiliging die
  het zelf start, dus "Voorbeeld" in de instellingen van de schermbeveiliging telt niet (het
  kleine voorbeeld is een kindvenster en komt nooit vooraan). Staat er een `.scr` vooraan terwijl
  de vlag uit is, dan schrijft hij dat met de exe-naam in het logboek en vraagt hij het één keer
  opnieuw, een seconde later met een eenmalige timer (`TimeProvider`, geen pollen): staat dat
  venster dan nog vooraan en zegt Windows nu ja, dan telt het alsnog, voor het geval Windows de
  vlag pas na het venster zet. Elk ander venster dat daarna vooraan komt (het programma van
  daarvoor) beëindigt hem, zonder de vlag te vragen: die kan nog even aan staan terwijl de
  schermbeveiliging sluit. Behalve het vergrendelscherm (`LockApp.exe`, zoals bij
  `SystemForegroundWindow.Counts`): bij een wachtwoord na hervatten komt dat vooraan vóórdat
  Windows het vergrendelen meldt, en dan zouden gedimde of zwarte apparaten even fel worden;
  ontgrendelen beëindigt de reden toch. Hij meldt elk venster van een lopende
  schermbeveiliging, ook als hij al liep, zodat een volgende schermbeveiliging na een pauze die
  `AutoPause` zelf beëindigde weer pauzeert. Dat geeft de eigen reden `PauseReasons.ScreenSaver`,
  onder `pauseOnLockAndSleep` en met `pausedLights`, zoals `DisplayOff`; ontgrendelen of
  verbinden beëindigt ook die reden, voor het geval er na de schermbeveiliging geen ander venster
  vooraan komt. `Away` doet niet mee: de schermbeveiliging zegt alleen dat niemand de pc een tijd
  aanraakte, en verdwijnt bij de eerste muisbeweging; vergrendelt Windows erbij, dan maakt
  `Locked` de gebruiker weg. Bij het starten kijkt hij één keer naar het venster dat vooraan
  staat, alleen als `ForegroundHook` dan de hook heeft. Weigert Windows die, dan krijgt hij pas
  na een latere geslaagde `Listen` (van een scène op de voorgrond) de volgende wisselingen, niet
  het venster dat op dat moment vooraan staat; een schermbeveiliging die dan al loopt, pauzeert
  niet, pas de volgende. Voor de scènes op de voorgrond telt een schermbeveiliging niet als
  wegwisselen, net als het vergrendelscherm.
- **Apparaten tijdens de pauze:** `LightingController.PausedLights` (`PausedLightsMode` in
  `Contracts`, `pausedLights` in `settings.json` via `PausedLightsModeJsonConverter`). Zolang de
  pauze een andere reden heeft dan `Manual`, schaalt `DeviceOutput.Send` wat naar de apparaten
  gaat: 1 bij `Keep`, `DimmedBrightness` (0,2) bij `Dim`, 0 bij `Off`. De buffers houden de
  echte kleuren, dus het voorbeeld en het eerste `RenderLocked` na de pauze geven die terug.
  Verandert de schaal door een reden die begint of eindigt, of door een andere stand, dan stuurt
  `SendAllLocked` de buffers opnieuw; dimmen kost dus geen frames. `Manual` stuurt nooit iets, ook
  niet het zwart. `AutoPause` zet de slaapreden synchroon in `Suspending`, dus het zwart gaat de
  deur uit voordat de handler van `PowerModeChanged` terugkeert.
  De standaard (`slaapstand-vooraan`): alleen `JsonSettingsStore.LoadOrCreate` zonder bestand
  begint met `EngineSettings.CreateNew()`, dat is `CreateDefault()` met `Off`, en schrijft dat
  meteen weg. Het veld zelf houdt `Keep` als standaard: `pausedLights` is een gewone enum en de
  serializer laat alleen `null` weg, dus de engine schrijft het altijd en een bestand zonder is
  van vóór #56, toen de apparaten het laatste beeld hielden. Een bestand dat niet leest gaat
  opzij als `.broken`, en `LoadOrCreateLocked` schrijft dan meteen `UnknownChoices()` (`Keep`,
  zonder `autoStartChosen`) in zijn plaats, zodat een engine die stopt vóór de volgende wijziging
  bij de volgende start geen nieuwe installatie ziet; lukt het opzij zetten niet, dan blijft het
  bestand ongemoeid. Zo'n bestand, een bestand dat `null` is, een teruggezette zip en
  `InMemorySettingsStore` gaan ook uit van `Keep`. In de app staan de keuzes in
  `EffectOptionsViewModel.PausedLightsOptions` in de volgorde `Off`, `Dim`, `Keep`, in het blok
  "Als de pc slaapt of vergrendeld is" bovenaan `SettingsPage`, onder de schakelaar van
  `pauseOnLockAndSleep` waar ze van afhangen. De `HelpText` van de keuze is
  `EffectOptionsViewModel.PausedLightsHelpText`: met het pauzeren uit begint die met de reden
  (`PausedLightsNeedsPause`), zodat een schermlezer hem ook bij de keuze hoort.
- **Programma's zien:** zonder adminrechten meldt Windows niet dat een programma start. Daarom
  kijkt de engine elke 2 seconden in de proceslijst (`EnumProcesses`, de naam één keer per
  nieuw proces), alleen zolang een scène een programma heeft (zonder vinkje voor de voorgrond,
  zie hieronder). Dat kost minder dan 0,1 ms per ronde, waar `Process.GetProcessesByName` of
  een Toolhelp-snapshot 5 tot 7 ms kosten en WMI `System.Management` in de engine haalt.
  Programma's die als administrator draaien, ziet hij ook. Zolang Windows vergrendeld is of
  slaapt staat de timer stil, ook als `pauseOnLockAndSleep` uit staat: `ProgramWatcher` volgt
  het verplichte `IAwayState` (`Away`, `AwayChanged`) van `AutoPause`, dat vergrendelen en
  slaapstand bijhoudt los van `AutoPause.Enabled`. Daarna kijkt hij meteen, zodat een
  programma dat intussen startte of stopte dan telt. Komt intussen een scène op tijd en
  toont een programma zijn scène, dan kijkt `HoldUntilProgramsStop` eerst één keer, zodat een
  spel dat op het vergrendelscherm stopte de tijd niet tot na het ontgrendelen tegenhoudt.
- **Meer programma's bij één scène:** `SceneAutomation.Programs` is een lijst (hooguit
  `MaxPrograms`, 20; `Normalize` geeft elke naam als `ProgramNames.Normalize`, in de gegeven
  volgorde, zonder lege en dubbele namen). `ProgramWatcher.UpdateRules` maakt per naam een regel
  (`TryAdd`, dus bij twee scènes met dezelfde naam wint de eerste op alfabet, zoals eerst), met
  het `ForegroundOnly` van de scène; elke naam telt daarna als een programma op zich, ook voor de
  stapel en `HoldUntilProgramsStop`. De proceslijst krijgt alle namen in één `HashSet`, dus
  meer namen geven geen extra ronde. In `profiles.json` schrijft `ProfileSettings` één naam als
  `program` (een oudere engine leest hem) en meer als `programs`, zonder `program`; lezen telt
  allebei. Het tekstveld in de app splitst op komma's (`ProfileAutomationViewModel.SplitPrograms`).
- **Programma op de voorgrond:** met `SceneAutomation.ForegroundOnly` (`foregroundOnly` in
  `profiles.json`) telt een programma alleen zolang een venster ervan op de voorgrond staat.
  `SystemForegroundWindow` (achter `IForegroundWindow`) luistert daarvoor naar `ForegroundHook`,
  de ene `SetWinEventHook(EVENT_SYSTEM_FOREGROUND, …, WINEVENT_OUTOFCONTEXT |
  WINEVENT_SKIPOWNPROCESS)` van de engine op de thread van het tray-icoon, die al een message
  loop heeft: Windows post elk nieuw voorgrondvenster daarheen, één keer hoeveel er ook luisteren,
  zonder DLL in andere programma's en zonder pollen. De hook is er zolang iemand luistert; omdat
  de schermbeveiliging (hierboven) altijd luistert, is dat zolang de engine draait. Weigert
  Windows de hook bij het starten, dan blijft de schermbeveiliging luisteren en krijgt hij de
  vensters zodra een latere `Listen` (van een scène met de keuze) de hook wel krijgt; de scènes
  zelf stoppen dan met luisteren en proberen het bij de volgende `Follow(true)` opnieuw. De naam
  komt van `GetWindowThreadProcessId` en `ProcessImageName` (`QueryFullProcessImageName`,
  dezelfde als in `RunningPrograms` van de engine; in `BuurmansRgb.Platform`, omdat ook de
  instellingen-app er het pad van een exe mee leest voor "Kies uit wat nu draait"), en
  `ProgramNames.Comparer` vergelijkt hem. `ProgramWatcher` vraagt met `Follow` alleen om de vensters
  zolang minstens één scène de keuze aan heeft; dat
  komt van elke thread, dus `Follow` post naar een verborgen message-only venster, dat op de
  tray-thread gaat luisteren of ermee stopt (ook bij afsluiten). Zonder scène met de keuze leest
  hij dus geen namen. Na het luisteren meldt hij één keer wat er nu vooraan staat. Hij meldt elk
  venster dat telt, ook van het programma dat al vooraan stond: dat kan intussen gesloten en
  opnieuw gestart zijn, met alleen de taakbalk of het startmenu ertussen. `ProgramWatcher` houdt
  zelf bij wat nieuw is. Vensters die niet tellen (`SystemForegroundWindow.Counts`): de taakbalk
  (`Shell_TrayWnd`, `Shell_SecondaryTrayWnd`), het overloopvak van het systeemvak
  (`TopLevelWindowForOverflowXamlIsland` op Windows 11, `NotifyIconOverflowWindow` op Windows
  10), Alt+Tab en Win+Tab (`XamlExplorerHostIslandWindow`, `MultitaskingViewFrame`,
  `TaskSwitcherWnd`, `ForegroundStaging`), `LockApp.exe`, het startmenu en zoeken, meldingen en
  snelle instellingen (`StartMenuExperienceHost.exe`, `SearchHost.exe`, `SearchApp.exe`,
  `ShellExperienceHost.exe`, `ShellHost.exe`; samen `ProgramNames.ShellParts`, die "Kies uit wat
  nu draait" ook weglaat), een schermbeveiliging (elke `.scr`), de engine
  zelf en een venster waarvan de naam niet te lezen is: dan blijft de stand zoals hij was. In
  `ProgramWatcher` is op de voorgrond komen een start en wegwisselen een stop, op dezelfde stapel
  als de programma's die tellen zolang ze draaien. Bij het wisselen tussen twee voorgrond-scènes
  laadt hij eerst de nieuwe en haalt hij daarna de oude eronder weg (die geeft zijn verlichting
  van daarvoor door), dus er gaat maar één wijziging naar de apparaten.
  Zolang er een voorgrond-scène aan staat, kijkt hij die naam ook in de proceslijst na, zodat
  een programma dat sluit zonder dat er een ander venster vooraan komt toch stopt; pas als hij
  het daar één keer zag, zodat een naam die nog niet te lezen is niet als gestopt telt. Tijdens
  `Away` onthoudt hij alleen wat Windows vooraan meldt; na terugkomen telt dat op de timer (niet
  onder de lock van `AutoPause`) één keer, behalve als de proceslijst het intussen zag stoppen.
- **Andere RGB-software (`conflict-melding`):** `OtherRgbSoftwareCheck` kijkt of er software
  draait die dezelfde LED's aanstuurt, met de lijst op één plek: `OtherRgbSoftwareList` (id, naam
  en de exe-namen per programma, met per regel hoe zeker die namen zijn; de bronnen staan in
  `installatie.md`, "Andere RGB-software afsluiten"). Hij kijkt alleen op drie momenten: één keer
  in `EngineHost.StartAsync` voordat de IPC-server start, na het ontwaken (`IResumeEvents.Restored`
  van `ResumeRestorer`, op diens timer-thread, dus als de apparaten terug zijn) en bij
  `RescanDevicesAsync` ("Verversen" en "Opnieuw verbinden"). Geen timer en geen polling: wat
  daartussen start of stopt, ziet hij bij het volgende moment. Hij leest de lijst met één
  `Process.GetProcesses()` (`SystemProcessSnapshot` achter `IProcessSnapshot`), niet met de
  `RunningPrograms` van de scènes: die opent elk proces om de naam te lezen, en een engine zonder
  adminrechten mag de processen van services (LocalSystem, sessie 0) niet openen, terwijl de
  meeste RGB-software juist daar draait (`Corsair.Service.exe`, `LightingService.exe`,
  `SignalRgbService`) en de service OpenRGB ook. Omdat `SystemProcessSnapshot` geen proces opent,
  vindt hij ook verhoogde en beschermde processen, zoals Gigabyte Control Center (`GCC.exe`), dat
  als administrator in de eigen sessie draait. Hij leest daarom alleen `ProcessName` en
  `SessionId`, nooit iets dat het proces opent (`MainModule`, `StartTime`, `Handle`).
  `GetProcesses` haalt namen en sessie-id van alle processen in één aanroep
  (`NtQuerySystemInformation`) zonder ze te openen; dat kost een paar ms (zie "Metingen"), wat op
  die drie momenten niets uitmaakt. Een tweede OpenRGB: het
  `OpenRGB.exe` in sessie 0 is de service; een `OpenRGB.exe` in een andere sessie telt alleen
  zolang dat van sessie 0 er ook is (`Entry.BesideService`), zodat een OpenRGB die je zonder
  service zelf start (zoals hierboven bij "Bouwen, starten en testen") geen melding geeft. Elke
  check zet één regel in `engine.log` ("Other RGB software checked in 4.8 ms: SignalRGB."). Een
  lijst die niet te lezen is, houdt wat de vorige check vond. Wat de gebruiker wegklikt
  (`Dismiss`, via `IEngineApi.DismissOtherRgbSoftwareAsync`), staat als
  `dismissedOtherRgbSoftware` in `settings.json` en is voorgoed: `Shown` (wat
  `GetOtherRgbSoftwareAsync` geeft) laat die weg, ook als het programma later terugkomt; een id
  die de engine niet kent, gooit. Een wijziging met de hand van die lijst geldt meteen
  (`ApplyOptions`). De app krijgt `OtherRgbSoftwareChanged` en leest de lijst opnieuw;
  `OtherRgbSoftwareViewModel` geeft hem aan de statusregel, met "Uitleg" die de uitleg in de app
  uitklapt (`StatusMessage.Explanation` en `ShowsExplanation`, een `ToggleButton` zoals Details;
  de link eronder naar de handleiding via `ExplanationLinkCommand` en
  `AppInfoViewModel.OpenGuideAt`, alleen met een `GuideAddress`) en "Niet meer melden" als tweede
  knop van `StatusMessage` (`DismissCommand`). Het tray-icoon zegt er niets over.
- **Welke scène aan staat:** `ProfileLibrary.ActiveName`, gezet door `Load`, `Save` en `Show`
  (waarmee `ProgramWatcher` na een spel ook de scène van daarvoor terugzet) en gewist door elke
  andere `LightingChanged`; de app vraagt het met `IEngineApi.GetActiveProfileAsync`. De naam
  staat in `ActiveSceneTracker`, met een eigen lock omdat `LightingChanged` uit de lock van de
  controller komt terwijl een andere draad de lock van `ProfileLibrary` kan houden: de
  bibliotheek neemt, als ze beide locks houdt, eerst de hare en dan die van de tracker, nooit
  andersom. De tracker vuurt zijn event buiten de lock af vanuit één methode (`Change`). Bij elke
  wissel (`ActiveChanged`) bewaart `EngineHost` de naam als `activeScene` in `settings.json`, en
  na het starten zet `RestoreActive` hem terug als die scène nog bestaat.
- **Scènes op tijd:** een scène heeft een lijst tijden (`SceneAutomation.Times`, elk een
  `LoadTime` met eigen dagen, hooguit `MaxTimes` = 8; `Normalize` zet ze van vroeg naar laat en
  haalt dubbele weg). `ProfileTimer` zet één timer op de eerstvolgende van alle tijden van alle
  scènes; op hetzelfde moment wint de eerste op alfabet. Gaat die meer dan
  `LateLimit` (een minuut) te laat af of springt de klok erover (`IClockEvents`, ook bij het
  ontwaken), dan slaat hij die tijd over. Met `CatchUp` (`catchUpSceneTimes`, standaard uit)
  laadt hij de scène waarvan een tijd volgens `DailyTime.Previous` het laatst voorbij is (van
  alle tijden van alle scènes): bij het starten via
  `CatchUpAtStart`, dat `EngineHost` aanroept als alle triggers draaien (na de opgeslagen
  verlichting en `RestoreActive`, behalve als die scène al aan staat), en na het ontwaken op
  `IResumeEvents.Restored` van `ResumeRestorer` (na het eerste herstel, ~2 s). Dat event geeft
  het moment van de eerste `Suspending` sinds het vorige herstel mee; hij haalt alleen in als
  de laatste tijd daarna viel, dus een verzette klok of een klokevent na het herstel laat geen
  "gemiste" tijd achter. Een programma met een eigen scène houdt hem vast via
  `HoldUntilProgramsStop`, ook bij het starten.
- **Uit om en Aan om:** gewone scènetijden op dezelfde `ProfileTimer`. `ProfileLibrary.TryGetTimed`
  geeft de scènes met tijden en daarna de interne profielen (`Profile.IsInternal`, in `internal`
  van `profiles.json`), en `LoadTimed` doet per soort wat hoort: een scène laden (bij de rol
  `ProfileRole.AllOff`, de startscène "Alles uit", bewaart `Load` eerst de verlichting van
  daarvoor in het interne `BackOn`-profiel), een intern `AllOff` alles uit met de eigen kleur, en
  `BackOn` alleen als alles uit staat: met "Alles uit" als `ActiveName` de bewaarde verlichting
  ongewijzigd (alles aan alleen als daarin niets aan stond), anders alles aan. Interne profielen hebben geen naam van de gebruiker: `Names`,
  `Load(name)`, `Save`, `Delete`, `TryGetAutomated` en `EngineCommand.CheckBeforeStart` zien ze
  niet. Een programma met een eigen scène houdt een Uit om en een Aan om vast via
  `ProgramWatcher.HoldUntilProgramsStop(next)` (`ProgramHold`): `next` krijgt wat terugkomt als
  het programma stopt (`HeldLighting`, verlichting met scène) en geeft wat er dan terugkomt;
  `next` loopt onder het slot van de watcher, dus houd hem kort en laat hem geen verlichting tonen. Uit
  om zet dat uit (bij de scène "Alles uit" bewaart hij het eerst voor Aan om), Aan om zet het aan
  zoals hierboven als daarin alles uit staat. De app vraagt en zet ze met
  `GetWholeHouseTimesAsync` en `SetWholeHouseTimesAsync`; een wijziging geeft `ProfilesChanged`.
- **Scènes van een paar apparaten (`scene-bewerken`, panelvoorstel D):** `Profile.DeviceIds` (in
  `profiles.json` `onlyDevices`; `devices` was al de verlichting per apparaat) zijn de ids van de
  apparaten (`RgbDevice.Id`, ook de sleutels van `devices`), of `null` voor alle, ook een die
  later komt. Een scène bewaart altijd de hele verlichting; `Profile.LightingOver(now)` zet bij het
  aangaan alleen die apparaten over de verlichting van nu (`LightingState.WithDevicesFrom`: hun
  verlichting uit de scène, of anders zijn globale, als eigen verlichting, en hun per-LED-kleuren;
  de globale verlichting en de andere apparaten blijven, ook een die er nu niet is). Alles wat een
  scène aanzet, gaat via `ProfileLibrary.Load` of, als een programma hem vasthoudt, via
  `HeldScene` over de verlichting die dan terugkomt; het tray-menu, `--scene`, de tijden en de
  programma's hoeven er dus niets voor te doen. `Save` (ook "Bijwerken met wat nu brandt" en
  "Overschrijven" in de naamkaart) houdt de apparaten, zoals de tijden. `SetDevices` weigert een
  lijst zonder id (`SceneDevices.Normalize` in `Contracts`, ook voor de app) en elke lijst bij
  `ProfileRole.AllOff`, want Aan om kijkt of er nog iets brandt; bij het lezen telt zo'n lijst als
  alle apparaten. `GetLook` geeft de kaart de verlichting van het eerste apparaat. De app vraagt
  en zet ze met `GetProfileDevicesAsync` en `SetProfileDevicesAsync` (`SceneDevicesViewModel`,
  elke klik meteen, zonder geen enkel apparaat een melding en geen aanroep); een id die er nu niet
  is, stuurt hij mee terug. "Bijwerken met wat nu brandt" (`ProfilesViewModel.UpdateCommand`)
  vraagt eerst via `IConfirmDialogs.ConfirmUpdateScene` (`ConfirmDialog.ForSceneUpdate`).
- **Sneltoetsen:** `WindowsGlobalHotkeys` registreert Ctrl+Alt+Shift+A en Ctrl+Alt+Shift+U
  (`AllOnOffHotkeys`, met `MOD_NOREPEAT`) met `RegisterHotKey` op een verborgen message-only
  venster op de thread van het tray-icoon; `WM_HOTKEY` komt binnen via de message loop die er al
  is, dus er draait geen extra thread of timer. `TrayPresenter.ApplyHotkeys` registreert ze
  zodra de engine gestart is en roept bij een druk op een toets dezelfde `SetAllOn` aan als de
  menu-items. Zet de app ze uit (`IEngineApi.SetHotkeysAsync`, op een IPC-thread), dan meldt
  `AllOnOffHotkeys.EnabledChanged` dat; het tray-icoon post het naar zijn eigen thread, waar
  `UnregisterHotKey` de toetsen vrijgeeft, en `EngineHost` bewaart het als `hotkeys`. Een
  toets die al bezet is, geeft `false` (gelogd met de Windows-foutcode) en een melding bij het
  icoon; de andere toets werkt gewoon.
- **Scènes van buitenaf (`scene-commandline`, panelvoorstel G):** `--scene "<naam>"`,
  `--all-on` en `--all-off` (`EngineCommand`, de eerste op de commandline telt) gaan over
  hetzelfde mechanisme als `--exit`, zonder poort of pipe. Een tweede start vindt de mutex,
  geeft zijn eigen handle meteen terug (zodat een engine die intussen start de eerste is) en
  roept `CommandMailbox.Send` aan (in `BuurmansRgb.Platform`): om de beurt via de mutex `Local\BuurmansRgb.Engine.CommandTurn`
  schrijft hij de opdracht (`scene:<naam>`, `all-on`, `all-off`, UTF-8, hooguit 1 KB) met een
  willekeurig id (nooit 0, nooit het vorige; als laatste geschreven) in een named shared
  memory-blok `Local\BuurmansRgb.Engine.CommandMailbox`, zet het
  event `Local\BuurmansRgb.Engine.Command` en wacht hooguit 10 s op
  `Local\BuurmansRgb.Engine.CommandAnswered`; het antwoord bij zijn eigen id wordt zijn
  exitcode (`EngineCommandResult`: 0 gelukt, 1 mislukt, 2 onbekende scène, 3 engine nog niet
  gestart, 4 geen antwoord). De engine slaat een id over dat al beantwoord is, zodat een
  overgebleven signaal een opdracht niet twee keer uitvoert. De engine luistert met
  `ListenForCommand`, een geregistreerde
  wait zoals bij activeren en `--exit`: geen thread, timer of polling zolang niemand iets
  stuurt. Het event maakt de eerste instantie al in `SingleInstance.Acquire(name, acceptsCommands: true)` (auto-reset; alleen de engine vraagt dat, de instellingen-app niet, dus een opdracht met de naam van de app krijgt meteen `null`), dus
  een opdracht die komt terwijl de engine nog opstart, blijft staan tot `ListenForCommand`
  luistert en krijgt dan 3 of het resultaat (binnen de 10 s). Een oudere engine (v1.5.0) maakt
  het event niet: daar vindt `CommandMailbox.Send` niets en eindigt de tweede start meteen met 4, in
  plaats van de instellingen-app te openen. Een fout tijdens het beantwoorden (in het
  gedeelde geheugen of in de engine) logt `CommandMailbox` met `Trace.TraceError`; de tweede
  start krijgt dan na de 10 s een 4. `EngineCommand.Answer` vertaalt het bericht (een onbekend
  bericht geeft 1 met een regel in het log), zet de opdracht via `TrayApplicationContext.RunCommand`
  op de thread van het tray-icoon en geeft 4 bij afsluiten of als die thread langer dan 8 s (korter dan de 10 s van de tweede start, zodat die de 4 nog als antwoord krijgt)
  vastzit; een opdracht die daarna pas aan de beurt komt, slaat hij over (een die al liep, maakt
  hij af). `TrayPresenter.Run` doet wat "Scène aanzetten", "Alles aan" en
  "Alles uit" in het menu doen (een scène hoofdletterongevoelig via `SceneNames.Comparer`),
  met een regel in `engine.log`. Draait er geen engine, dan wordt deze start de engine: een
  onbekende scène stopt hem vóór er iets start (`EngineCommand.CheckBeforeStart`, met de regel
  in het log en exitcode 2); anders voert `TrayPresenter.StartAsync` de opdracht uit zodra de
  opgeslagen verlichting staat. Alles hangt aan de Windows-sessie (`Local\`), net als `--exit`:
  een eigen `APPDATA` scheidt het niet van je eigen engine. Test het daarom met
  `CommandMailboxTests`, `SingleInstanceTests` en `EngineCommandTests`, die een eigen naam
  (`BuurmansRgb.Tests.<guid>`) gebruiken, en start voor een proef met de hand geen tweede
  engine naast je eigen.
- **Starten met Windows:** `RegistryAutoStart` (achter `IAutoStart`) zet `BuurmansRgb` in de
  Run-sleutel. `AutoStartSwitch` deelt dat tussen het tray-menu (`TrayPresenter.SetAutoStart`)
  en de instellingen-app (`IEngineApi.GetAutoStartAsync` en `SetAutoStartAsync`, op een
  IPC-thread; een lock houdt lezen en schrijven bij elkaar). Een andere waarde meldt
  `AutoStartSwitch.Changed`, dat `EngineApi` als `OptionsChanged` doorgeeft, zodat de
  schakelaar in de app het tray-menu volgt; het menu leest het register elke keer dat het
  opengaat (`RefreshAutoStart`) en toont zo wat de app zette. Het staat niet in `settings.json`:
  het register is de waarheid, ook als iemand de waarde met de hand weghaalt. Lukt schrijven
  niet (`UnauthorizedAccessException`, `SecurityException`, `IOException`), dan logt
  `TrySetEnabled` de reden en geeft `SetAutoStartAsync` `false` (geen RPC-fout, zodat de app
  een eigen melding geeft in plaats van "De engine kon de wijziging niet verwerken."); de app zet
  de schakelaar terug op wat de engine heeft en toont dezelfde zin als het tray-icoon.
- **Logbestand, versie en handleiding in de app:** `AppInfoViewModel`, onderaan Instellingen.
  "Logbestand openen" opent `engine.log` zelf (`FileLog.PathOf(FileLog.EngineName)`, met
  `ShellLauncher.Open`) in plaats van het via de engine te vragen: zo werkt het ook als de
  engine niet draait of niet antwoordt, juist als je het log nodig hebt, en komt Kladblok
  vooraan, omdat de app de focus heeft (een programma dat de engine op de achtergrond start, mag
  dat van Windows niet altijd). Het versienummer is de `AssemblyInformationalVersion` van de app
  zonder de commit na de `+` (`installer\build.ps1` zet hem met `-p:Version`, anders is het
  1.0.0). De link "Handleiding" staat er al, maar is verborgen (`HasGuide`) zolang
  `AppInfoViewModel.GuideAddress` `null` is: de repo op GitHub is privé, dus een link daarheen
  geeft een gewone gebruiker een inlogscherm of een 404, en de installer levert de docs (nog)
  niet mee. Eén adres in `GuideAddress` (een webadres of het pad van een meegeleverde
  handleiding) zet de link aan; hij opent het met `ShellLauncher.Open`. `App` maakt
  `AppInfoViewModel.ForThisApp(ShellLauncher.Open)` en geeft hem aan `MainViewModel`; tests
  geven een nep-`open`, en zonder `appInfo` opent `MainViewModel` niets, zodat een test nooit
  echt Kladblok of de browser opent. `ShellLauncher` staat in `BuurmansRgb.Platform`, want het
  item in het tray-menu gebruikt hem ook.
- **Dialogen:** de viewmodels openen zelf geen venster. Ze krijgen van `MainViewModel` een
  `IFileDialogs` (een bestand kiezen om te bewaren, terug te zetten, te delen of te importeren,
  een programma kiezen bij "Bladeren…", en dat bestand schrijven of lezen met `UserFiles`) en een
  `IConfirmDialogs` (de vragen voor het verwijderen of bijwerken van een scène, het verwijderen
  van een eigen effect en het terugzetten van een back-up), beide in `UI/Services`. `App` maakt
  eerst `MainWindow` en dan één `WindowDialogs` met dat venster als eigenaar van elke dialoog, en
  geeft die als beide aan `MainViewModel`; `MainWindow` en de pagina's hebben dus geen
  dialoogcode. Na elke dialoog krijgt het element dat de focus had (de knop die hem opende) die
  terug, tenzij het intussen weg is. Zonder dialogen gebruikt `MainViewModel` `NoDialogs`: geen
  bestand gekozen, verwijderen en bijwerken zonder vraag, terugzetten niet. Een nieuwe dialoog
  komt als methode op een van de twee interfaces, met de opties in `WindowDialogs`. Tests geven
  `FakeDialogs` mee (`ConnectedViewModel.CreateAsync(dialogs: ...)`, of aan de constructor van
  het viewmodel): elk antwoord is een instelbare `Func` met de naam van de methode, zonder
  antwoord doet hij wat `NoDialogs` doet, en de bestanden schrijft en leest hij echt.
  `WindowDialogsTests` controleert met de interne constructor (een eigen `ask` en `showFile`,
  zodat geen dialoog de focus van het bureaublad pakt) de eigenaar, de opties, het antwoord en de
  focus terug.
- **Focus in een lijst:** `VisualTreeSearch` (in `Views`) zoekt in de visuele boom:
  `FirstDescendant<T>` het eerste element in een sjabloon, `Ancestor<T>` het dichtstbijzijnde
  eromheen (de scroller van een apparaatkaart) en `ItemsControl.FocusItemAt<T>(index)` geeft de
  focus aan het eerste `T` van het item op die plek, of van het laatste als de lijst korter werd
  (de tegel na een weggehaalde kleur of stap op Kleur, het nieuwe tijdveld na "+ Nog een tijd" op
  Scènes); zonder item geeft hij `false` en kiest de pagina zelf een ander doel
  (`VisualTreeSearchTests`). `ItemsControl.FocusTileAt(index, fallback)` doet dat voor de knop van
  een tegel, met een ander doel als er geen tegel meer is, zodra de tegels opnieuw staan
  (`CustomEffectEditor` en `ColorMixer`).
- **Onderdelen van Kleur** (`kleurpagina-opsplitsen`): `ColorPage.xaml` houdt de kaarten bij elkaar;
  drie delen staan in `Views` in een eigen bestand met hun code-behind. `ValueSlider` is een
  schuif met zijn naam erboven en zijn waarde rechts (Hold, Fade, Rood, Groen, Blauw, Helderheid,
  Snelheid en Richting): `Label` is ook de naam voor een schermlezer, `HelpText` ook de tooltip,
  `ItemStatus` wat een schermlezer zegt in plaats van het getal, `FillBrush` de kleur van de
  schuif (niet `Foreground`, want die zou de naam ook kleuren), en de schuif krijgt de `Name` van
  het control als AutomationId (zo blijft `DirectionSlider` hetzelfde). `CustomEffectEditor` is
  "Jouw effect" en `ColorMixer` het mengpaneel; hun DataContext is die van de pagina
  (`MainViewModel`), en de pagina toont ze en zet `FocusFallback.Target` erop, want een
  `ElementName` naar `EffectTiles` werkt niet over de grens van hun namescope. Alle drie zijn een
  `StackPanel` met `x:Class`, geen `UserControl`: een verborgen `UserControl` bouwt zijn inhoud pas
  als hij voor het eerst zichtbaar wordt, zodat bijvoorbeeld de schuif van Richting bij Statisch
  uit de UI Automation-boom en de tests zou verdwijnen; een panel heeft ook geen eigen element voor
  UI Automation, zodat een schermlezer dezelfde boom ziet als toen alles in de pagina stond
  (`ValueSliderViewTests`, `ColorPagePartsViewTests`). Een `StaticResource` in zo'n bestand ziet
  alleen de resources van de app en van het bestand zelf, niet die van de pagina: daarom heeft elk
  zijn eigen `Label`, `HexBox` of `ToolboxTile`, en voegen de pagina, `ColorMixer` en
  `CustomEffectEditor` de breedtes (`EmConverter`) uit `Views/ColorPageResources.xaml` samen.
  `FindName` op de pagina vindt hun elementen niet; tests zoeken ze in de visuele boom
  (`AppTheme.Descendants`).
- **Bewaren en terugzetten:** `SettingsBackupViewModel` bij Instellingen vraagt de engine om de zip
  (`IEngineApi.ExportSettingsAsync`) en geeft hem terug (`RestoreSettingsAsync`); de app kiest
  alleen het bestand (`IFileDialogs.ChooseBackupToSave` en `ChooseBackupToRestore`, met
  `IConfirmDialogs.ConfirmRestore` ervoor, zie Dialogen) en schrijft of leest het met `UserFiles` (schrijven eerst naar `<pad>.tmp` en dan
  met `File.Move` eroverheen, zodat een schijf die vol raakt geen kapotte zip achterlaat; lezen
  tot de grens en geen byte verder, ook bij een link, waarvan Windows de lengte 0 geeft). Bewust via de engine en
  niet door de bestanden zelf te lezen: zo heeft de zip de wijziging van de laatste seconde (de
  saver en `CustomEffectLibrary` schrijven eerst wat wacht, `Flush`, buiten een herlaadbeurt om:
  `SettingsReloader.RunBetweenReloads`), en schrijft geen saver van de engine bij terugzetten zijn
  oude stand over de zip heen. De engine (`SettingsTransfer`, als `ISettingsTransfer`; `EngineHost` maakt
  hem en geeft hem in `StartAsync` de saver en de reloader) leest de bestanden
  zonder de stores (`SettingsFolder.Read`), gedeeld voor schrijven en verwijderen: elk bestand komt
  er met één `File.Move` in (`JsonFile`), dus een lezer krijgt het oude of het nieuwe, nooit de
  helft. `SettingsArchive` controleert een zip helemaal voordat er iets verandert: alleen
  `settings.json`, `profiles.json` en `effects.json` bovenaan (geen map, geen pad, dus niets buiten
  de map), elk één keer, de zip hooguit `SettingsBackup.MaxArchiveBytes` (4 MB, lager dan een
  bestand uitgepakt mag zijn, zodat een zip met een enorme lijst entries niet eerst gelezen wordt)
  en elk bestand uitgepakt hooguit `MaxFileBytes` (16 MB, in stukken gelezen tot die grens, niet op
  de grootte die de zip zegt), en elk bestand te lezen zoals de stores het lezen (`LenientJson`).
  Daarna zet `SettingsTransfer` de bestanden van nu in `backups\before-restore-<datum>-<tijd>-<ms>.zip`
  (`SettingsFolder.WriteBackup`; in UTC, zodat de namen ook over de wintertijd heen op volgorde
  staan; een naam die er al is krijgt de volgende milliseconde; de nieuwste
  `SettingsFolder.BackupsKept` = 5 blijven) en vervangt ze in de volgorde effecten, scènes,
  instellingen: `CustomEffectLibrary.Replace` en `ProfileLibrary.Replace` schrijven het bestand,
  gooien weg wat wachtte en lezen opnieuw (`Changed`, dus de tijden en programma's van de scènes
  plannen opnieuw); `JsonSettingsStore.Replace` schrijft `settings.json` als een wijziging met de
  hand, die `SettingsReloader.ReloadNow` meteen toepast zoals een bewerking in een editor (de saver
  wacht erop), zodat de app via de gewone events meeloopt. Een bestand dat niet te schrijven is, zet
  de eerdere terug, en een bestand dat er vóór het terugzetten niet was gaat weer weg
  (`CustomEffectLibrary.Reset` en `ProfileLibrary.Reset`: het bestand weg, de lijst leeg,
  `Changed`), zodat bij een fout niets verandert. `autoStartChosen` en `hadRealDevices` komen van
  deze pc (`SettingsArchive.WithThisPc`): de Run-sleutel blijft zoals hij is, en zou een zip van een
  andere pc `autoStartChosen` op `false` zetten, dan zette de volgende update met `--first-run`
  autostart weer aan. Ook `startScenesCreated` is van deze pc, zodat een zip van vóór de startscènes
  ze niet nog eens oplevert. Het `dismissedOtherRgbSoftware` uit de zip geldt wel. "Map met instellingen en
  logs openen" opent `DataFolder.Path` (`%AppData%\BuurmansRgb`, gedeeld door engine en app in
  `BuurmansRgb.Platform`) met `ShellLauncher.Open`, net als het logbestand.
- **Scènes en eigen effecten delen:** `SharingViewModel` op Scènes en Kleur vraagt de engine om
  de JSON (`IEngineApi.ExportSceneAsync`, `ExportCustomEffectAsync`) en geeft er een terug
  (`ImportSharedAsync`); de app kiest alleen het bestand (`IFileDialogs.ChooseShareToSave` en
  `ChooseShareToImport`, zonder vaste map) en schrijft of leest het met `UserFiles`, zoals bij bewaren, of zet
  de code op het klembord en leest hem daar (`IClipboard`: `SystemClipboard` in `App`, anders
  `AppClipboard`, zodat een test nooit het klembord van de gebruiker raakt). De code is
  `ShareCode.Prefix` (`brgb1:`) en de JSON, met Brotli ingepakt en als base64url geschreven
  (`ShareCode`, in `BuurmansRgb.Contracts`): hooguit `ShareCode.MaxLength` tekens vóór het
  uitpakken, en uitgepakt in stukken gelezen tot `SharedFiles.MaxJsonBytes` (2 MB), tegen een
  zip bomb. Het bestand en de code zijn dezelfde JSON (`SharedFile` in `Engine/Sharing`, versie 1,
  `kind` `scene` of `effect`): de naam, de verlichting zoals `DeviceLighting`, per apparaat zijn
  id, type en naam met zijn eigen verlichting en per-LED-kleuren, `onlyDevices`, en de eigen
  effecten die de scène toont; geen tijden, programma's, `foregroundOnly` of `role`.
  `SharedFileReader` leest streng, strenger dan de bestanden van de engine (die zijn mild, zodat
  één waarde de rest niet kost): eerst alleen `version` en `kind` (een nieuwere versie zegt dat
  apart), dan `SharingJsonContext` met `UnmappedMemberHandling.Disallow`,
  `AllowDuplicateProperties = false`, `RespectNullableAnnotations` en de strikte
  `RgbColorJsonConverter`, en daarna elke waarde (`ShareImportOutcome.Invalid` met de reden in het
  log; een naam of id alleen met zijn lengte, en een apparaat met een onzichtbaar teken als U+200B
  of U+202E geweigerd). Exporteren leest het bestand eerst zelf zo terug en gooit als een andere pc
  het zou weigeren (meer dan 64 apparaten, ook oude, of groter dan 2 MB). `SceneSharing` (gemaakt
  door `EngineApi`) koppelt de apparaten (`SharedDeviceMatcher`: id, dan type en naam, op
  volgorde), houdt alleen de eigen effecten die de scène hier nog toont, en voegt die toe
  (`CustomEffectLibrary.Import`: hetzelfde effect hergebruikt, anders een nieuwe id en zo nodig
  een nummer, alles of niets onder `MaxEffects`) met daarbinnen de scène (`ProfileLibrary.Add`,
  met `SharedFiles.FreeName`) en de ids van de effecten van hier: lukt de scène niet (een
  `profiles.json` die niet te lezen of te schrijven is), dan gaan de effecten er weer uit, met
  één `CustomEffectsChanged` (een app die ze tussendoor las, vraagt opnieuw). Imports gaan één
  voor één (`_importGate` rond de hele `Import`, ook de scène), zodat een tweede import geen effect
  van de eerste hergebruikt dat daarna weer weggaat; bewaren en verwijderen wachten daar niet op.
  Niets wordt overschreven, en niets
  gebeurt zonder klik: geen timer, polling of luisteraar.
- **"Na een herstart" bij Instellingen:** `AfterRestartViewModel` leest alleen wat de app al heeft:
  `ProfilesViewModel.ActiveName` (de scène die aan staat, nu een observable property), de keuze
  van `EffectOptionsViewModel` bij slaapstand en `MainViewModel.AutoStart`, en volgt hun
  `PropertyChanged`; de engine doet er niets voor. Wat het blok noemt, is wat `EngineHost` bij het
  starten uit `settings.json` terugzet: de verlichting per apparaat (`LightingStateSettings`, met
  kleur, effect, helderheid en aan/uit), `activeScene` (`ProfileLibrary.RestoreActive`),
  `pausedLights` en `pauseOnLockAndSleep`. "Starten met Windows aanzetten" zet
  `AutoStart.IsOn`, zodat het dezelfde weg gaat als de schakelaar (`SendAutoStart`,
  `SetAutoStartAsync`, `AutoStartSwitch.SetEnabled` met `Chosen`, dus `autoStartChosen`); weigert
  Windows, dan springt `AutoStart` terug en staat de knop er weer. De knop heeft
  `FocusFallback.Target` op de schakelaar, zodat de focus niet verloren gaat als hij verdwijnt.
- **Het gebruik van de engine bij Instellingen:** `EngineUsageViewModel` meet in de app, niet in
  de engine: de engine geeft alleen zijn proces-id (`GetProcessIdAsync`, één keer na het
  verbinden) en doet er verder niets voor. `SystemProcessMeter` (achter `IProcessMeter`) opent
  het proces één keer en leest elke `Interval` (2 s) `GetProcessTimes` en `GetProcessMemoryInfo`
  op die handle (niet `Process.WorkingSet64`, dat elke keer alle processen van de pc ophaalt). De
  timer loopt alleen zolang `IsShown` (Instellingen gekozen en het venster niet geminimaliseerd,
  `MainViewModel.ShowEngineUsage`) en er een proces-id is; een andere pagina, minimaliseren, een
  verbroken verbinding en afsluiten (`Dispose`) zetten hem stil en sluiten de handle
  (`IProcessMeter.Release`; de volgende meting opent hem opnieuw). De CPU is het verschil in
  processortijd gedeeld door de verstreken tijd en het aantal kernen (een deel van de hele pc,
  zoals Taakbeheer), het geheugen de working set (de maat van het budget). Geen live region: een
  schermlezer leest de regel als je erop komt, niet elke 2 s.
- **Herstarten:** het tray-item roept `TrayPresenter.RestartAsync` aan, dat `EngineRestarter`
  gebruikt. Eerst kijkt `ElevatedServicesRestart` als gewone gebruiker of de service `OpenRGB`
  (de naam uit `installer/BuurmansRgb.iss`) of PawnIO er is; zo niet, dan geen UAC. Anders start
  het dezelfde engine-exe met `--restart-services` via `ShellExecute` met `Verb = "runas"`, en
  wacht hooguit `ServiceRestarter.MaxDuration` plus 30 s. Die stap (`Program.RestartServices`,
  zonder instance, log of tray) laat `ServiceRestarter` OpenRGB stoppen, PawnIO stoppen, PawnIO
  starten en OpenRGB starten, met `WindowsServiceManager` (advapi32 via `LibraryImport`, want
  `System.ServiceProcess.ServiceController` is een apart NuGet-pakket) en time-outs van 30 s
  voor OpenRGB en 15 s voor PawnIO (een service die nog start, laat hij binnen die tijd eerst
  opstarten voordat hij hem stopt, en een die nog stopt eerst stoppen voordat hij hem start).
  PawnIO zoekt hij als service `PawnIO` (zo heet de driver op de pc thuis, nagekeken op
  24-11-2026; zie `hardware.md` en `openrgb-meeleveren.md`), anders als eerste kerneldriver
  met "PawnIO" in de naam. De uitkomst
  (`ServicesRestartReport`) komt terug als exitcode: `0x42` in de hoogste byte, dan OpenRGB en PawnIO elk in 4 bits, en in de laagste 16 bits de oorzaak van de
  eerste fout (`ServicesRestartCause`: welke stap, de `ServiceControlFailure` en de Win32-code
  tot 2047). De engine logt die oorzaak ("The restart of the services went wrong first at
  stopping OpenRGB: TimedOut."), zodat "zie het logbestand" in de melding klopt; al het andere
  (een crash) leest als mislukt. Geen bestand, zodat het verhoogde proces niets schrijft waar de
  gebruiker kan schrijven. `ERROR_CANCELLED` (1223) bij het starten is een geweigerde UAC. Daarna vraagt
  `SettingsAppWindow` een open instellingen-app via haar mutex en exit-signaal
  (`SingleInstance.SignalExitIfRunning`, dat de mutex alleen opent en nooit aanmaakt; de app
  hoort het via `ListenForExit`, zoals `--exit` bij de engine) om te sluiten, en start
  `EngineLauncher` de engine met `--restarted <exitcode>` en zo nodig `--open-settings`. Lukt
  dat, dan sluit de oude af zoals bij "Afsluiten"; de nieuwe wacht in
  `PreviousEngine.AcquireAfterRestart` (`SingleInstance.AcquireWhenFree`, elke 200 ms, hooguit
  60 s) tot de mutex van de oude weg is. Is hij er dan nog, dan wacht de nieuwe nog eens 60 s;
  blijft de oude, dan stopt de nieuwe. Geen exit-signaal (`--exit`) ertussen: de oude heeft zijn
  message loop al verlaten en luistert dus niet meer (de `ListenForExit` in `Program.Main` is dan
  al gedisposed); het AutoReset-signaal zou blijven staan en een later gestarte engine meteen
  sluiten. De waarschuwingen geeft `AcquireAfterRestart` terug in plaats van ze te schrijven:
  `engine.log` is nog van de oude, en twee `FileLog`s die aan hetzelfde bestand toevoegen
  schrijven elk op hun eigen positie en overschrijven zo elkaars regels (en kunnen tegelijk
  roteren). Wordt de nieuwe primary, dan traceert hij ze na `FileLog.Start`; stopt hij, dan
  schrijft `PreviousEngine.WriteStopLog` ze naar `engine.restart.log` in dezelfde map, dat
  alleen zo'n engine schrijft. Anders start de nieuwe, meldt via
  `TrayPresenter.DescribeRestart` wat er herstart is en opent de app weer.
- **settings.json met de hand:** `SettingsFileWatcher` (achter `ISettingsFileEvents`) zet een
  `FileSystemWatcher` op het bestand; Windows meldt een wijziging, niets pollt. `SettingsReloader`
  wacht 400 ms na de laatste melding (een editor schrijft soms in stappen, of naar een ander
  bestand dat hij daarna hernoemt) en vraagt dan `ISettingsStore.LoadIfChanged`, ook één keer na
  het starten voor een wijziging tijdens het opstarten. De timer loopt alleen als er een melding
  wacht. Een exceptie bij het toepassen komt in het logbestand; de engine draait door.
  `JsonSettingsStore` onthoudt de bytes die hij het laatst las of schreef; staat precies dat
  in het bestand, dan was het zijn eigen opslag (die geeft meerdere meldingen, soms laat) en
  gebeurt er niets. Een bestand dat niet te lezen is (geen geldige JSON, half geschreven, open
  bij een ander programma), verandert niets en geeft een waarschuwing in het logbestand; de
  volgende melding leest opnieuw, en de volgende opslag zet een kapot bestand eerst opzij als
  `settings.json.broken`. Een bestand dat open is (`SettingsFileChange.ReadLater`) leest de
  reloader na de vertraging zelf nog eens, tot vijf keer. Een waarde die niet klopt, slaat
  `LenientJson` over zoals bij het starten. `EngineHost.ApplyChangedByHand` zet de opties via
  dezelfde properties als de IPC (dus `OptionsChanged` en de saver), de zonelengtes met
  `ZoneLengthKeeper.Change` en de verlichting met `LightingController.Replace`
  (`LightingChanged`), die alleen als hij anders is dan nu (`EngineSettings.SameLighting`), zodat
  de scène bij alleen een optie aan blijft.
  `activeScene` neemt hij niet over. Daarna roept hij `EngineSettingsSaver.Adopt` aan met de
  verlichting zoals het toepassen hem achterliet (die `Replace` teruggeeft, niet opnieuw gelezen):
  die, met de opties van de saver, geldt als de inhoud van het bestand (met `activeScene` uit het
  bestand), zodat de opslag die de wijzigingen plannen niets schrijft en het bestand de opmaak en
  onbekende sleutels van de gebruiker houdt. Alleen wat de engine anders heeft (een scène die
  uitging of niet overgenomen werd, of een wijziging uit de app op een andere thread tijdens het
  toepassen, ook een waarvan `LightingChanged` pas daarna komt) schrijft hij een seconde later
  terug. De reloader leest en past toe binnen
  `EngineSettingsSaver.HoldSaves`: een opslag die dan afloopt, wacht, zodat hij niet de stand
  van vóór het lezen over de wijziging heen schrijft. Een opslag met dezelfde inhoud als het
  bestand schrijft nooit. De saver
  slaat op met `ISettingsStore.SaveIfUnchanged`, een compare-and-swap: staan er andere bytes in
  het bestand dan de store kent (een wijziging met de hand die de reloader nog niet las), dan
  schrijft hij niets en probeert de saver het na zijn vertraging opnieuw; meestal heeft de
  reloader het dan toegepast en is er niets meer op te slaan. Na vijf keer schrijft hij toch (er
  is dan geen watcher die het leest), en bij afsluiten gaat de wijziging met de hand voor.
- **Opties en events in één lijst:** elke optie staat één keer in `EngineHost.CreateOptions`: hoe
  de host naar zijn event luistert en weer afmeldt, hoe een bestand hem zet en wat de saver dan
  bewaart. Een nieuwe optie is daar één `Bind(...)`, naast wat hij nog in `EngineSettings` raakt,
  en `EngineHostListenerTests` ziet of `Dispose` hem afmeldt. Zo staan ook de events die
  `EngineApi` doorgeeft één keer in zijn lijst `_listeners`.
- **Scènes in het geheugen:** staat er een `profiles.json`, dan leest de engine het bij het
  starten één keer, voor de tijden en programma's. Een wijziging met de hand komt pas na een
  herstart binnen.
- **Gesimuleerde apparaten:** `SimulatedDevicesSwitch` volgt de apparatenlijst en beslist bij elke
  wijziging opnieuw, onder één lock. Daarbij legt hij `HadRealDevices` vast zodra er een apparaat
  met `DeviceSource.Hardware` in de lijst staat, in elke stand; bij "Automatisch" blijven de
  gesimuleerde apparaten daarna weg, ook als de echte verdwijnen. `EngineHost` bewaart het als
  `hadRealDevices` in `settings.json` (`HadRealDevicesChanged`, en één keer na de eerste lijst als
  die al een echt apparaat had) en zet het bij het starten en na een wijziging met de hand terug
  op de switch; de switch zelf zet het nooit op `false`, dus `false` met de hand geldt tot er weer
  een echt apparaat is (dan meldt hij `true` opnieuw en schrijft de host het terug). Het staat
  alleen in het bestand als het `true` is (`JsonIgnoreCondition.WhenWritingDefault`), zodat een pc
  zonder echte apparaten zijn bestand houdt zoals het was. De app leest het met
  `GetHadRealDevicesAsync` naast de andere opties (`OptionsChanged`) en toont zonder apparaten
  de lege staat "Hier komen je apparaten zodra de verbinding terug is" met de verwijzing naar
  Herstarten (`MainViewModel.ShowsDevicesLost`, twee regels subtekst in een kaart, geen live
  region) in plaats van "Nog geen apparaten gevonden" (`ShowsNoLamps`); tot de engine het zei,
  staat geen van beide, zodat de verkeerde niet even opflitst. De melding dat de verbinding weg
  is, met "Opnieuw verbinden", staat sinds `een-melding` alleen in de statusregel bovenaan;
  die knop is `RescanDevicesAsync` via `DeviceRescanViewModel` (`ReconnectButtonText`), dus
  "Verversen" zegt tegelijk "Zoeken…".
- **Statusregel (`een-melding`):** `StatusLineViewModel` (`MainViewModel.StatusLine`, de view
  `Views/StatusLine.xaml` met de stijlen `StatusLine*` in `Themes/Controls.xaml`) verzamelt drie
  `StatusMessage`s en toont de eerste die geldt als `Current`, de rest als `Others` onder
  "Details" (`ShowsDetails`; sluit vanzelf als er niets meer onder staat). De volgorde is die van `StatusMessageKind`: de verbinding weg
  (`OpenRgbStatusViewModel.IsConnectionLost`: `IsDisconnected` zolang `DevicesExpected`, wat
  `MainViewModel` uit `HadRealDevices` zet; de actie is `DeviceRescanViewModel.RescanCommand`,
  de tekst volgt `ReconnectButtonText`) > de pauze (`EffectsPauseViewModel`, ook de 5 s "Effecten lopen weer.";
  "Hervatten" alleen bij `CanResume`) > het voorbeeld stil (`PreviewMotionViewModel`, "Laten
  lopen"/"Stilzetten"). De teksten en commando's blijven van die view models; de statusregel
  leest ze bij elke `PropertyChanged` opnieuw. De knop in de regel bindt aan
  `ActionText`/`ActionCommand` van `Current`, zodat hij bij een andere tekst ("Zoeken…",
  "Stilzetten") de focus houdt; alleen "Hervatten" (`ActionEndsMessage`) verplaatst de focus
  vóór het commando, omdat de knop daarna weggaat. Gaat een knop weg zonder dat de gebruiker
  dat deed (de verbinding komt terug, er staat niets meer onder Details), dan geeft hij de focus
  door vóór WPF hem naar het venster laat vallen (`OnButtonIsVisibleChanged`): Details aan de
  knop die in de regel blijft, een andere knop aan de volgende op de pagina. Daarvoor zet
  `Refresh` eerst de teksten van de meldingen die blijven, dan `Others` en `Current`, en maakt
  pas daarna de melding leeg die wegging (`Hide`), zodat haar knop niet verdwijnt terwijl hij
  nog in de regel staat; en `Others` verandert per melding (`UpdateOthers`), niet met `Clear`,
  zodat het item onder Details van een melding die blijft zijn knop en de focus houdt. De kaart
  ín het `UserControl` verbergt zich, niet het control, zodat `LiveRegion` de eerste melding als
  wijziging ziet. `OpenRgbStatusViewModel` zegt
  `Text` in gewone taal
  ("5 apparaten verbonden") en houdt de technische zin in `TechnicalText` (met de SDK-server) en
  `ToolTip` (met de tip); `CanRestart` en `RestartCommand` (via `RestartRequested`) horen bij
  "Herstarten" naast de status en bij Instellingen. Ook hier telt `DevicesExpected`
  (`HadRealDevices`): zonder echte apparaten ooit is OpenRGB niet bereikbaar de gewone staat van
  wie de app met de gesimuleerde apparaten probeert, dus zegt de status "Nog geen echte apparaten
  gevonden" met een rustige tip, en staat "Herstarten" er niet; bij "geen goed antwoord" wel.
- **Herstarten vanuit de app:** `IEngineApi.RestartAsync` geeft het verzoek in de engine door
  aan `TrayApplicationContext.RequestRestart`, hetzelfde als een klik op het tray-item
  (`TrayPresenter.RestartAsync`, `EngineRestarter`: UAC, OpenRGB en PawnIO herstarten, de app
  sluiten, een nieuwe engine starten die de app weer opent), en antwoordt meteen, vóór de
  UAC-vraag. `EngineApi` krijgt die actie van `Program` (`EngineServices.Restart`); zonder (tests) doet
  `RestartAsync` niets. De app zet onderaan "buurmansRgb herstart: de app gaat zo dicht en komt
  vanzelf terug." en wacht; start de nieuwe engine niet, dan meldt het tray-icoon dat en blijft
  de app open (zie `docs/ideas.md`). Niets per frame, geen timer: het is één aanroep bij een klik.
- **Zonelengtes:** `ZoneLengthKeeper` vraagt een bewaarde lengte alleen als een apparaat
  verschijnt (of `settings.json` met de hand veranderde) en wacht tot het die meldt, zodat een
  weigerend apparaat geen lus van aanpassingen geeft. De laatst gevraagde lengte wint: ook een
  lengte die de zone al heeft, wacht hij af zolang een eerder gevraagde nog niet kwam, zodat die
  eerdere niet blijft hangen (`ResizeZone` en `ResizeForAWhile` delen `ResizeLocked`). Een zone
  waarvan de naam weg is of dubbel voorkomt, blijft met rust; een lengte buiten het bereik blijft
  bewaard maar wordt niet gevraagd.
- **Knipperen:** `IEngineApi.FlashDeviceAsync`, in de engine `LightingController.Flash` en
  `DeviceFlash`. Eén zone gaat met `FlashZoneAsync` en `LightingController.FlashZone`: de flits
  dekt dan alleen het LED-bereik van die zone (`RgbZone.RangesOf`, zoals de engine de
  zone nu kent; het voorbeeld in de app deelt de zones met dezelfde functie in), de rest van
  het apparaat rendert zijn effect gewoon. Er is steeds één `DeviceFlash`, van een apparaat of
  een zone; een zone die de engine niet (meer) kent, slaat hij over, zoals een onbekend
  apparaat. Een apparaat of zone zonder LED's knippert niet, maar stopt wel de flits die liep,
  zoals een apparaat zonder LED's al deed vóór er zones knipperden.
- **LED 1 laten oplichten:** `IEngineApi.ShowFirstLedAsync`, in de engine een `FirstLedFlash` op
  dezelfde plek als `DeviceFlash` (beide `IDeviceFlash`): 3 s de eerste LED wit, daarna een witte LED
  langs het hele apparaat, 30 LED's per seconde en 4 tot 12 s lang. Hij eindigt op de engine-tijd, dus
  ook als de app weg is, en eerder door een pauze, een nieuwe apparatenlijst of een andere flits. Er
  verandert niets aan de verlichting, dus er wordt niets bewaard of gemeld.
- **LED's tellen:** `IEngineApi.StartZoneCountAsync`, `SetZoneCountAsync` (een
  `ZoneCountChange`: LED, pauze of tempo), `StopZoneCountAsync` en het event `ZoneCountChanged`
  met een `ZoneCountInfo`. Het tekenen zit in de controller, naar het voorbeeld van
  `DeviceFlash`: `LightingController.StartCount`, `ChangeCount` en `StopCount` met één
  `ZoneCountRun`, die op de engine-tijd telt (LED = LED bij de laatste wijziging + verstreken tijd ×
  tempo) en in `DeviceOutput.Render` na de helderheid en vóór een flits over het bereik van de
  zone tekent (`RgbZone.RangeOf`, met de lengte die de zone nu heeft). De zone heet bij index én
  `Key` (`RgbZone.Key`, `Id ?? Name`), zodat een nieuwe lijst met een andere zone op die plek de
  telling niet krijgt; een nieuwe lijst met de zone hangt hem aan de nieuwe `DeviceOutput`. Zolang
  hij loopt, draait de render-loop; bij de laatste LED of een pauze stopt die weer (bij een
  statisch effect). `CountChanged` gaat af bij een stap, zonder allocaties; `EngineApi` leest dan
  pas `CurrentZoneCount`, met een `Sequence` die onder de lock van de controller bij elke wijziging ophoogt. De render-thread
  en een IPC-thread kunnen hun stand in een andere volgorde versturen dan de wijzigingen, dus
  `PreviewViewModel.ShowZoneCount` laat een oudere stand vallen (`ZoneCountTracker.Take`;
  `ForgetZoneCount` begint weer bij 0 voor een nieuwe engine). De lengtes doet `ZoneCounter`, boven `ZoneLengthKeeper`:
  `ResizeForAWhile` geeft de zone zijn grootste lengte zonder die te onthouden (en zonder hem als
  lengte van elders te zien), en onthoudt eerst de huidige lengte als er nog geen was, zodat een
  apparaat dat terugkomt na een crash zijn oude lengte terugkrijgt. Een huidige lengte 0
  onthoudt hij niet (zoals 0 van elders): die komt dan niet in `settings.json`, en de teller zet
  hem toch terug, uit de lengte die hij bij de start zag; alleen na een crash blijft zo'n zone op
  zijn grootste lengte. Het terugzetten gaat met `GiveLengthBack`, dat niets onthoudt. De teller
  zet die onthouden lengte terug bij `Stop`, als de eigenaar (de `EngineApi` van de app die
  begon) wordt weggegooid, bij een andere zone, bij elke `PauseChanged` met een reden, vóór
  `RescanDevicesAsync` en bij `Dispose` van de engine. Bij het afsluiten wacht `Program` na de
  teller altijd hooguit 2 seconden tot OpenRGB zijn werk kreeg
  (`Program.WaitForResizesOnExit`, met `OpenRgbDeviceProvider.WaitUntilIdle`), voordat de
  provider sluit: ook als de telling al op een ander pad stopte, zoals de app die tegelijk sluit
  (zijn `EngineApi` wordt dan eerst weggegooid). Zonder werk in de wachtrij keert hij meteen
  terug; een OpenRGB dat langer nodig heeft, houdt de zone op zijn grootste lengte.
  `ResizeZoneAsync` van de getelde zone ("Dit is de laatste") gaat via `ZoneCounter.ResizeZone`:
  dat stopt de telling zonder terugzetten en geeft de lengte aan de keeper. Een lijst waarin het
  apparaat weg is, of de zone ná het bereiken van de grootste lengte een andere lengte heeft,
  stopt de telling zonder terugzetten. In de app houdt `PreviewViewModel` één
  `ZoneCountViewModel` per telling vast terwijl het voorbeeld opnieuw gemaakt wordt; de zone toont
  hem in plaats van de lengte. Verdwijnt de getelde zone uit beeld (een ander apparaat), of gaat
  de app van Kleur weg, dan vraagt de app zelf om te stoppen, maar alleen voor een telling die
  hij zelf startte (`PreviewViewModel` onthoudt de zone bij `StartZoneCount`): de telling van een
  tweede app loopt door. Die boekhouding (de nieuwste stand, de eigen telling en de gestopte zone)
  zit in `ZoneCountTracker`, een klasse zonder UI met eigen tests (`ZoneCountTrackerTests`);
  `PreviewViewModel` toont wat die bijhoudt en geeft het verzoek daarna door aan
  `PreviewActionsCoordinator`, die het naar de engine stuurt. Die zone vergeet hij weer bij "Dit is de laatste", bij een pauze (die
  stopt elke telling, en weigert een start die daarna aankomt), als de start-aanroep mislukt
  (`ForgetZoneCountStart`, zolang de engine hem niet bevestigde), en als de engine na
  de eerste stand met de eigen telling een stand stuurt die de zone niet meer telt. Alleen een
  stand met een `Sequence` boven die van de nieuwste stand bij de start telt daarvoor mee; een
  stap of `None` van vóór de start bevestigt of wist hem dus niet. Na een stop in de app negeert hij
  standen van die zone tot de engine de telling beëindigt, zodat een stap die nog onderweg was de
  teller niet even terugbrengt. Bij het verbinden haalt de app de stand op met `GetZoneCountAsync`
  (naast de pauze en de apparaten), zodat hij ook een gepauzeerde telling van een andere app
  toont, die geen events meer geeft.
- **Zones gelijk:** `LightingController.ZonesAlike` (een set apparaat-id's, in `settings.json`
  als `zonesAlike`) en `SetZonesAlike`, via `IEngineApi.SetZonesAlikeAsync`. Het hoort niet bij
  de verlichting: `LightingChanged` gaat niet af, een scène laat het staan, en de app hoort het
  als `DevicesChanged` met `DeviceInfo.ZonesAlike`. `DeviceOutput` deelt de LED's bij het maken
  één keer in met `RgbZone.PartsOf`: de zones en de LED's na de laatste zone, zonder de delen
  zonder LED's, de langste vooraan. Staat het aan, dan rendert het effect alleen in de langste en
  kopieert `Stretch` dat beeld naar de andere (elke LED neemt de LED op dezelfde plek, gemeten in
  het midden van de LED), zonder allocaties per frame. Bij `per-led` geeft de controller het niet
  door, zodat elke LED zijn eigen kleur houdt. De flits komt daarna, dus knipperen per zone
  werkt zoals eerst. Het voorbeeld telt de delen met dezelfde `RgbZone.PartsOf` en toont de
  schakelaar alleen bij twee of meer delen met LED's (`DevicePreviewViewModel.ShowsZonesAlike`).

## Ontwerp, lettertypes en icoon

- **Ontwerp:** `design/` bevat het ontwerppakket (`DESIGN.md`, het icoon en drie schermen als
  referentie). Kleuren, maten en lettertypes staan in `src/BuurmansRgb.UI/Themes/Tokens.xaml`:
  elke kleur eerst als `<Color x:Key="…Color">`, en een brush wijst daarnaar (of naar een kleur
  met een naam, zoals `Transparent`), ook de rode sluitknop (`CloseHoverColor`) en de links
  (`LinkColor`, `LinkHoverColor`); `TokenContrastTests` laat geen brush met een losse hexcode toe.
  Alleen het logo in `Controls.Window.xaml` heeft zijn eigen kleuren. De componenten en de donkere stijl
  van de gewone controls staan in `Themes/Controls*.xaml`, wat de pagina's delen in
  `Themes/Theme.xaml`, en de pagina's in `Views/Pages`. `Controls.xaml` zelf houdt de tekstrollen en de
  statusregel en voegt de andere bestanden samen: `Controls.Focus.xaml` (de focusringen: één template,
  de hoekradius per stijl via `Corners.Radius`), `Controls.Icons.xaml`, `Controls.Window.xaml`
  (logo en titelbalk), `Controls.Inputs.xaml` (schakelaar, schuif, tekstveld, keuzelijst, scrollbalk),
  `Controls.Buttons.xaml` (knoppen en tegels; de ronde knoppen delen `RoundButtonBase`) en
  `Controls.Cards.xaml` (kaarten, apparaatkaart, chip, effecttegel). Een `StaticResource` kijkt niet
  in een bestand naast het zijne: elk bestand voegt zelf `Tokens.xaml` (en waar nodig de focusringen
  en iconen) samen, alleen als het ze met een `StaticResource` gebruikt (elke `Source=` laadt een
  eigen kopie, dus een merge "voor de zekerheid" kost opstarttijd en geheugen), behalve
  `Controls.xaml`, dat alles samenvoegt voor de app. `Controls.Cards.xaml` staat als laatste, zodat
  de stijl van `LedBulb` en een opzoeking van een token dezelfde brush vinden. Hoeken komen uit de tokens (`ButtonRadius`,
  `RoundRadius`, `FieldRadius`), niet uit getallen in een template.
  De gloed van een LED-bolletje is een radiale gradiënt (`LedBulb`) in plaats van een `DropShadowEffect`, zodat
  niet elk bolletje elk frame apart gerenderd wordt. Een LED die geen licht geeft (uit, of elk
  kanaal onder 8: `LedRing.IsDark`) tekent `LedBulb` zonder gloed en met een ring van 1,5 px
  binnen zijn rand in `LedOffRingBrush`; `LedPreviewView` geeft een zwarte LED die ring in plaats
  van de vage omtrek van de andere. Beide krijgen de brush via hun stijl in `Controls.Cards.xaml`
  (`OffRingBrush`, als `DynamicResource`). Een bolletje op een kaartknop krijgt
  `CardLedOffRingBrush` van een stijl in de `Style.Resources` van `CardButton`, en de bolletjes
  op de strip van Kleur krijgen `StripLedOffRingBrush` in hun `DataTemplate`, die geen
  systeemkleur volgt. Zonder contrastthema zijn ze alle drie hetzelfde grijs. `LedRing.PenOf` maakt
  van elke brush één bevroren pen en houdt die van de laatste vier, die alle LED's en beelden delen
  tot een brush verandert: geen pen per beeld, ook niet als het voorbeeld en de strip om de beurt
  tekenen.
- **Klikdoel van een LED:** een klik of de muis in `LedPreviewView` gaat naar
  `LedLayout.NearestLed` over de vakken van de `ILedArrangement` (strip, ring en toetsenbord delen
  hem): de LED onder de muis, anders de dichtstbijzijnde tot `HitRadius` (12 px) van zijn midden,
  zodat elke LED een doel van 24 px is (WCAG 2.5.8), ook een verkleinde toets van 7 px. Het midden
  van een brede toets is de lijn door zijn midden. WPF vraagt `HitTestCore` alleen naar punten
  binnen de eigen grootte van de view samen met wat hij tekent, dus `OnRender` tekent eerst een
  onzichtbaar vlak (`Transparent`) dat 12 px buiten de view reikt. Een clip knipt die strook dan
  weer weg: die van de view zelf (bijv. een toetsenbord op `MinScale` dat breder is dan zijn vak)
  en die van zijn ouders (de rand van de `ScrollViewer`). `HitTestCore` zegt alleen "raak" bij
  een LED in de buurt, zodat een klik ver weg naar wat erachter ligt gaat. Buiten zijn eigen vak
  laat de view een punt aan wat vóór hem in zijn paneel staat (`YieldsAt`, bijv. de naam van een
  zone of Knipperen erboven): WPF probeert de latere view anders eerst. `Panel.ZIndex` zou dat ook doen, maar verandert de
  volgorde van Tab en UI Automation. `NearestLed` kijkt elke LED na, zonder allocaties, ongeveer
  0,2 µs bij 104 toetsen en 0,4 µs bij 300 LED's (zie "Metingen").
- **Contrast:** `TokenContrastTests` rekent de kleuren van `Tokens.xaml` na met de formule van
  WCAG 2: tekst minstens 4,5:1, wat geen tekst is maar een veld of grafiek herkenbaar maakt
  (zoals de rand van invoer, `InputBorderColor`) minstens 3:1. Komt er een kleur of een
  combinatie bij, zet het paar (voorgrond en ondergrond, als `Color`- of brush-sleutel) dan in
  `TextPairs` of `NonTextPairs`; een kleurwijziging die te weinig contrast geeft, wordt zo rood.
  De rail van een schuif (`ControlTrackBrush`, `led-off`) is maar 1,4:1 op een kaart, en dat
  mag: de knop en het gevulde deel dragen de waarde. Het spoor van een schakelaar die uit staat
  was dat ook, en dat mocht niet (WCAG 1.4.11): het is nu `SwitchOffTrackColor` (`#74727A`,
  3,2–4,1:1 op `surface`, `surface-raised`, `bg` en `preview-bg`), met de knop (`knob-off`,
  `#DAD7D1`) 3,3:1 op dat spoor en 11:1 op een kaart (alle in `NonTextPairs`); aan staat de knop
  aan de andere kant, in `bg` op het spoor in de kleur van het apparaat. Een knop die uit staat
  was de hele knop op 40 % doorzichtig, met de tekst 3,4:1 op een kaart; nu staat de tekst in
  `DisabledTextColor` (`#93918C`, 4,9–6,1:1 op de vier vlakken, in `TextPairs`) op een vlak dat
  de kaart laat zien (`DisabledFaceBrush`, doorzichtig) met de rand van een kaart
  (`DisabledBorderBrush`); `DisabledStyleTests` kijkt of de knopstijlen dat doen, en dat een
  aangevinkte dag die uit staat zijn stand houdt (vlak in `DisabledTextColor`, tekst in `bg`,
  5,7:1 in `TextPairs`). Dat spoor tilt `SwitchTrackBrushConverter` op tot de knop er minstens
  3:1 op haalt, met de formule van WCAG: eerst feller in dezelfde tint, en is het felste kanaal
  al vol (zoals bij `#0000FF`), met wit gemengd; zwart wordt grijs. Een kleur die het al haalt,
  blijft. Dat zijn twee binaire zoektochten over 0–255 met een tabel van de lineaire
  kanaalwaarden; ze sluiten elkaar
  uit, dus hooguit 8 stappen, plus een paar losse controles, zonder allocaties (`SwitchTrackBrushConverterTests`; `TokenContrastTests` houdt de knop gelijk aan
  `OnAccentBrush`). Die rekensom (`Luminance`, `Ratio`, `MinLuminanceAbove`, `Lift`) staat in
  `ColorContrast` (`ColorContrastTests`); de converter geeft alleen de knop en 3:1 mee, en
  `KeyCapDrawings` en de testhulp `Wcag` gebruiken dezelfde luminantie. Een nieuwe plek die
  contrast uitrekent, gebruikt `ColorContrast` in plaats van een eigen formule. Bij een schuif dragen de knop en het gevulde deel de waarde, in de tekstkleur (14:1 op een kaart) of in
  rood, groen of blauw (5,2–9:1); de rest van de rail toont alleen hoe ver hij nog kan.
- **Contrastthema:** `ContrastTheme` (in `Views`) volgt de contrastthema's van Windows. Staat er
  een aan, dan zet hij een eigen `ResourceDictionary` achter de samengevoegde woordenboeken van de
  app, met per token uit `ContrastTheme.SystemBrushes` een kleur van `SystemColors` (tekst
  `WindowText`, vlakken `Window`, randen `WindowText`, hover en selectie `Highlight` met
  `HighlightText`, links `HotTrack`, het spoor van een schuif `Window` met een ring in
  `WindowText` zoals een schakelaar die uit staat; `GrayText` zou "uitgeschakeld" betekenen).
  Knoppen en kaarten om op te klikken krijgen `ButtonFace` en `ButtonText` (in WPF
  `SystemColors.Control` en `ControlText`), en de primaire knop, een aangevinkt vakje en een dag
  die aan staat `Highlight` met `HighlightText`, zoals de richtlijnen van Microsoft voor
  contrastthema's zeggen. Elke hover is `Highlight`: een link (altijd onderstreept, de streep in de
  kleur van de tekst) en een schakelaar een ring (`HoverOutlineBrush`, zonder thema
  doorzichtig), en de primaire knop draait dan zijn kleuren om met een ring in `Highlight`. Gaat
  het thema uit, dan haalt hij dat woordenboek weg en gelden de kleuren van het ontwerp weer.
  `App` start hem vóór het venster met `SystemHighContrast`, dat `SystemParameters.HighContrast`
  leest en `SystemParameters.StaticPropertyChanged` volgt, en ook `SystemEvents.UserPreferenceChanged`
  met de categorie `Color` (`WM_SYSCOLORCHANGE`): `ContrastTheme` legt de brushes van
  `SystemColors` vast, en die vernieuwt WPF pas als de kleuren van Windows veranderen, ook zonder
  dat `HighContrast` verandert (bijv. als je de kleuren van een thema bewerkt). Brushes met een
  `DynamicResource` op `SystemColors.*ColorKey` zouden zichzelf bijwerken, maar zijn dan niet
  bevroren en niet meer de brushes van `SystemColors` zelf, die de tests met `Assert.Same`
  vergelijken. `HighContrastMessages` maakt van die meldingen één `Changed` op de dispatcher, ook
  als Windows er een reeks stuurt; `SystemHighContrast` geeft ze alleen door, zodat
  `HighContrastMessagesTests` het filteren en samenvoegen test zonder `SystemEvents`. Tests geven
  een `FakeHighContrast` via `IHighContrast`, zodat geen test de instelling van Windows leest of
  verandert. Wil je het zelf zien zonder je eigen instelling om te zetten, gebruik dan Windows
  Sandbox of een virtuele machine, met de app open:
  1. Zet een contrastthema aan (bijv. "Woestijn"): de open pagina krijgt de kleuren van het thema.
  2. Kies direct een ander contrastthema (bijv. "Nachthemel"), zonder het eerste uit te zetten:
     alles krijgt de kleuren van het nieuwe thema, ook knoppen, links en de focusring.
  3. Bewerk de kleuren van het thema dat aan staat (Bewerken bij het thema, bijv. een andere
     tekstkleur) en pas ze toe: de app volgt.
  4. Ga met de muis over een knop, kaart, link, "+ nieuw", een schakelaar, de schuifbalk en het
     kruisje: elk krijgt de markeerkleur; de streep onder een link staat er al en kleurt mee.
  5. Zet het contrastthema uit: de app is weer donker, gelijk aan hoe hij was.

  Een token dat hij vervangt, staat in de XAML altijd als `DynamicResource`: een
  `StaticResource` houdt de kleur van bij het laden, en `ContrastThemeTests` wordt rood als er
  een in `src/BuurmansRgb.UI` staat. Waar een token twee rollen had (bijv. `border` als rand en
  als achtergrond van een gekozen item), kreeg de tweede rol een eigen token
  (`ItemHighlightBrush`, `NavSelectedBrush`, ...) met dezelfde kleur, zodat het ontwerp gelijk
  blijft. Zo'n token hoort bij een rol, niet bij één onderdeel: onderdelen met
  dezelfde rol delen het, en een nieuw onderdeel gebruikt een bestaand token als de rol klopt.
  De rollen: `AccentBrush` met `OnAccentBrush` (wat primair is of aan staat: de primaire knop,
  een aangevinkt vakje, een dag die aan staat, de knop van een schakelaar die aan staat) en
  `AccentHoverBrush`/`OnAccentHoverBrush` (de primaire knop onder de muis);
  `ControlTrackBrush` (de rail van een schuif) en `SwitchOffTrackBrush` (het spoor van een
  schakelaar die uit staat); `Disabled*Brush` (de tekst en de rand van een knop die uit staat
  in `GrayText`, het vlak `ButtonFace`); `ControlHoverBrush` (de
  rand van een veld en een vakje, de streepjesrand van "+ nieuw" en de schuifbalk onder de
  muis); `ItemHighlightBrush` (een gekozen item in een lijst en een knop van de titelbalk onder
  de muis); `Button*Brush` (gewone knoppen en kaarten om op te klikken). Een *outline* is een
  lijn die alleen in een contrastthema te zien is en zonder thema doorzichtig is:
  `ControlOutlineBrush` (in de tekstkleur, om het spoor van een schakelaar en een schuif) en
  `HoverOutlineBrush` (in `Highlight` onder de muis: de ring van de primaire knop en van een
  schakelaar). `LedOffRingBrush` (de ring van een LED die uit staat
  of zwart is) krijgt `WindowText`, zoals de rand van een schakelaar die uit staat: het voorbeeld
  en de kaart Hele huis worden `Window`, dus zo blijft te zien waar een LED zit. De kaarten van
  een apparaat en een scène zijn een `CardButton` (`ButtonFaceBrush`, dus `Control`): daar krijgt
  de ring `CardLedOffRingBrush`, in `ControlText`. Wat inhoud is, blijft `StaticResource` en
  verandert niet: de LED-kleuren, `LedOffBrush` van de bolletjes, `StripBgBrush` en
  `StripLedOffRingBrush` (de ring op die strip van Kleur, die donker blijft: `WindowText` van een
  licht thema zou daar wegvallen), de gloed en de kleuren van het voorbeeld (die tekent
  `LedPreviewView` zelf, elk beeld opnieuw), het woordmerk en de schuiven R, G en B.
- **Tekstgrootte:** `TextSizes` (in `Views`) volgt de tekstgrootte van Windows (Toegankelijkheid →
  Tekstgrootte, 100–225 %) zoals `ContrastTheme` de contrastthema's: is die groter dan 100 %, dan
  zet hij een eigen `ResourceDictionary` achter de samengevoegde woordenboeken van de app, met de
  lettermaten uit `TextSizes.FontSizeKeys` maal de factor, en bij 100 % haalt hij die weer weg.
  Dat vervangen en weghalen doen ze allebei met een `ResourceOverlay`: die houdt zijn eigen
  woordenboek bij, zet een nieuw op dezelfde plek (één wijziging, dus WPF zoekt maar één keer
  opnieuw) en haalt het met `Set(null)` weg, ongeacht wat er later achter kwam. De maten van het ontwerp leest hij één keer uit `Tokens.xaml` (`DesignSizes`), dus hij werkt
  ook op de resources van een venster zonder tokens, zoals in de tests. Elke lettermaat van tekst
  is een token en staat in de XAML als `DynamicResource`, ook die buiten de typeschaal van het
  ontwerp (`SceneCardTitleSize`, `PrimaryButtonSize`, `NewButtonSize`, `SmallBodySize`,
  `CountValueSize`); `TextSizesTests` wordt rood bij een `StaticResource` op zo'n token of een
  getal als lettermaat. Vaste maten zijn alleen `WordmarkSize` (het logo, in een titelbalk van
  44 px), de iconen van de titelbalk, de "+" van een tegel en de ⓘ (een getal in hun stijl, die de
  test per stijlsleutel toestaat), en wat geen tekst is (`MinClickSize`, `SmallTileSize`, de
  LED's). `SmallScreenTitle` ("Kleur") heeft daarom een eigen token in plaats van
  `WordmarkSize`.
  `App` start hem vóór het venster met `SystemTextScale`, dat de waarde `TextScaleFactor` onder
  `HKCU\Software\Microsoft\Accessibility` alleen leest (een percentage; ontbreekt hij, dan 100 %).
  Dat is ook de bron van `UISettings.TextScaleFactor`, maar die WinRT-API vraagt een
  Windows-TargetFramework (`net10.0-windows10.0.x`) met de projectie van de Windows SDK erbij
  (enkele MB extra voor de app en de installer, en meer geheugen), en WPF heeft er geen
  gebeurtenis voor. `RegNotifyChangeKeyValue` (asynchroon, `REG_NOTIFY_THREAD_AGNOSTIC`) zet een
  event zodra Windows een waarde onder die sleutel zet. De eerste melding vraagt hij aan vóór hij
  de waarde leest, zodat een wijziging daartussen niet verloren gaat. Een wachtende thread van de
  pool vraagt de volgende melding aan (lukt dat niet, dan schrijft hij een waarschuwing in het
  log) en geeft het signaal aan `TextScaleMessages`: die leest de waarde op de dispatcher, en
  alleen een nieuwe factor geeft `Changed`. Die klasse krijgt een `Func<object?>` als lezer, zodat
  `TextScaleMessagesTests` dat test zonder register. Tests geven verder een `FakeTextScale` via
  `ITextScale`, zodat geen test de instelling leest of verandert.
  Plaats maken: wat tekst draagt en een vaste breedte had, rekent die nu in em van zijn eigen
  lettermaat uit met `EmConverter` (`Ems` maal de lettermaat plus `Extra` in px): het veld van
  de hex-code (4,2 em + 54 px, zeven tekens van 0,6 em in de mono-letter: 180 px bij 100 %), de
  tijd van een scène, de lengte van een zone, de keuzelijsten van Instellingen, de grootste
  breedte van `ConfirmDialog`, en de kleinste kolom van de `CardGrid`s op Kleur (voorbeeld en
  schuiven, de drie van "Helderheid en snelheid" en de twee tijden van een stap van een eigen
  effect, en de effecttegels van 9,5 em). Een ingeklapt kind van een `CardGrid` (zoals de
  richting bij een effect zonder) neemt geen plek in, dus geen lege rij of `Gap` eronder. Omdat
  zo'n breedte alleen de lettermaat volgt, verspringt het veld niet tijdens het typen. De
  navigatiebalk is een kolom `Auto` van minstens 88 px; onder elk label houdt een verborgen kopie
  in semibold de breedte vast, zodat de balk niet breder wordt als je een pagina kiest.
  `HeaderPanel` zet de titel van Kleur en de keuze van het apparaat naast elkaar zolang de titel
  `MinHeadingWidth` (12 em) houdt, en anders de keuze eronder. Die keuzelijst staat in een kolom
  `*` naast de schakelaar (`Auto`), dus krijgt hij hooguit wat de pagina naast de schakelaar
  overlaat; een naam die daar niet in past, eindigt op "…" (`TextTrimming` in de template van
  `DeviceItem`). `Body`, `SectionHeader` en de tekst in een lege keuzelijst lopen om, een dag bij
  een scènetijd heeft een `MinWidth` in plaats van een `Width`, en de naam op een scènekaart houdt
  rechts plaats voor de moersleutel. Bij 100 % blijft alles zoals het was, op drie terechte
  verbeteringen na die ook dan gelden: de naam op een scènekaart houdt rechts 36 px vrij
  (`ScenesPage.xaml`), zodat een lange naam op "…" eindigt vóór de moersleutel in plaats van
  eronder; een lange naam van een apparaat zet de keuze op Kleur onder de titel zodra de titel
  ernaast minder dan `MinHeadingWidth` zou houden (`HeaderPanel.FitsSideBySide`), in plaats van
  de titel weg te drukken; en een naam die breder is dan de pagina eindigt in die keuze op "…".
  Verder is wat elke pagina tekent bij 100 % gelijk aan vóór de tekstgrootte (zie
  "Metingen").
  Wil je het zelf zien zonder je eigen instelling om te zetten, gebruik dan Windows Sandbox of
  een virtuele machine, met de app open op 960 × 640:
  1. Zet de tekstgrootte op 150 % en klik op Toepassen: de tekst van de open pagina groeit mee,
     de navigatiebalk wordt breder en op Kleur staat het voorbeeld boven de schuiven.
  2. Zet hem op 225 %: loop de vier pagina's langs, ook een scène aanpassen, Kleurenloop en een
     eigen effect; niets is afgekapt of ligt over iets anders, en het veld van de hex-code past
     "#FFFFFF".
  3. Zet hem terug op 100 %: de app ziet eruit als eerst.
- **Minder beweging:** staat "Animatie-effecten" van Windows uit (Toegankelijkheid → Visuele
  effecten; `SystemParameters.ClientAreaAnimation`, uit `SPI_GETCLIENTAREAANIMATION`), dan staat
  het voorbeeld stil: op Apparaten en Kleur. `PreviewMotionViewModel` (`MainViewModel.Motion`)
  houdt bij of het stilstaat, met "Laten lopen" en "Stilzetten" voor de rest van de sessie (niet
  bewaard), en de statusregel (`StatusLineViewModel`, sinds `een-melding`) toont dat bovenaan
  Apparaten en Kleur, na een pauze of een verbinding die weg is. Stil vraagt `StillPreviewCoordinator` de
  engine om geen beelden (`WantsFrames` onwaar, via het bestaande `SetFramesWantedAsync`), dus
  kopieert en stuurt de engine niets meer, en haalt hij met `GetFrameAsync` één beeld op na alles
  wat kan veranderen wat de apparaten tonen (`RequestStill`): een wijziging van de app die lukte
  (de wachtrij geeft daarvoor de sleutel door aan `onSucceeded`; een aanroep die alleen leest of
  de engine zegt wat het voorbeeld wil, zoals `SetFramesWantedAsync`, `SetFrameDevicesAsync` en
  het herladen van scènes, opties en eigen effecten, geeft geen beeld, dus een paginawissel geeft
  er één), `LightingChanged`, `DevicesChanged`, `OptionsChanged` (bijv. de apparaten tijdens een
  pauze), `CustomEffectsChanged`, een pauze, een stap van Tellen, een andere pagina of een ander
  apparaat, en het venster dat terugkomt. Na een wijziging rendert de engine meteen, dus het beeld
  toont hem. Een beeld dat nog onderweg was, laat de app vallen, ook een stil beeld dat terugkomt
  nadat "Laten lopen" gekozen is. Knipperen wordt een markering op de kaart
  (`DevicePreviewViewModel.FlashMark`, via `PreviewViewModel.MarkFlash`, zo lang als
  `DeviceFlash.Duration`: 1,5 s), pas als de flits gelukt is (`OnCallSucceeded` met de sleutel
  `FlashTarget`) en niet tijdens een pauze, als de engine niet knippert. Tot 250 ms na de flits
  komt er geen beeld, ook niet als het voorbeeld tijdens de flits stil wordt, zodat het wit nooit
  te zien is; een beeld dat al gevraagd was toen het bericht van de flits binnenkwam, gaat weg.
  Tellen geeft per stap één beeld: één LED meer, niets gaat aan en uit. De engine
  en het IPC-contract veranderen niet; de echte apparaten doen wat de gebruiker koos.
  `SystemAnimationEffects` leest de instelling elke keer en volgt
  `SystemParameters.StaticPropertyChanged`; `SystemParameterMessages` maakt daar één `Changed`
  op de dispatcher van (het deel dat `HighContrastMessages` ook gebruikt). Tests geven een
  `FakeAnimationEffects` via `IAnimationEffects`; zonder seam (`AnimationEffectsOn`) beweegt het
  voorbeeld zoals altijd. Zelf bekijken zonder je eigen instelling om te zetten: in Windows
  Sandbox of een virtuele machine, met de app open:
  1. Zet "Animatie-effecten" uit: in de statusregel bovenaan Apparaten en Kleur staat "Voorbeeld
     staat stil omdat animaties in Windows uit staan." met "Laten lopen", en een regenboog staat
     stil.
  2. Verander de kleur of het effect: het voorbeeld toont de nieuwe keuze, weer stil.
  3. Kies Knipperen op Kleur: de kaart krijgt "Knippert nu op het apparaat", de LED's flitsen
     niet; het apparaat zelf knippert wel.
  4. Kies "Laten lopen": het voorbeeld beweegt, de knop heet "Stilzetten".
  5. Zet "Animatie-effecten" weer aan: de melding gaat weg en het voorbeeld beweegt.
- **Schermlezer:** UI Automation noemt een item van een `ItemsControl` naar de `ToString` van
  zijn view model, ook als de knop erin een eigen `AutomationProperties.Name` heeft. Elk view
  model in een lijst heeft daarom een `ToString` met de naam die de UI ervoor toont
  (`ColorSwatch`, `LampItem`, `ColorPreset`, ...), ook een record. Gelijke records worden voor UI
  Automation één item. Een rij bolletjes die alleen sier is, is een `DecorativeItemsControl`:
  zonder `AutomationProperties.Name` slaat UI Automation hem over, met een naam is hij één
  afbeelding (de bolletjes van een scènekaart). `AccessibleNamesViewTests` bewaakt dat per pagina.
  Decoratieve tekst (een opsommingsteken, de punt bij de hex-code, "Aan" of "Uit" naast een
  schakelaar) is een `views:DecorativeText`: hij groeit mee met de tekstgrootte en volgt het
  contrastthema, maar UI Automation ziet hem alleen in de ruwe weergave. Maak er geen eigen
  variant van. `SettingsViewTests.AfterRestartBlock_ScreenReaderSkipsTheBullets` en
  `ToggleSwitchTests.Switch_Word_IsNotReadOut` bewaken dat.
  Een tooltip als tekst op een knop zonder `AutomationProperties.HelpText` leest WPF voor als
  hulptekst, zodat een tooltip met de naam die naam twee keer laat zeggen; de kaart op Apparaten
  heeft zijn tooltip daarom op de inhoud van de knop.
  - **Een `_` in een naam:** de app heeft geen toegangstoetsen (geen `_` in `Strings.resx`, geen
    `Label Target`), dus geen `ContentPresenter` in de templates van het thema heeft
    `RecognizesAccessKey="True"`: anders maakt WPF van een tekst met `_` een `AccessText` die de
    eerste `_` verbergt. Daarnaast laat de peer van een knop met een tekst als inhoud
    (`ButtonBaseAutomationPeer`) de eerste `_` weg uit zijn naam, ook uit een eigen
    `AutomationProperties.Name`: "Zone ARGB_V2_1 van … laten knipperen" werd "ARGBV2_1". Een knop
    met een vaste tekst ("Knipperen", "−") en een naam met een naam uit OpenRGB of van de gebruiker
    erin is daarom een `views:LiteralNameButton`, `views:LiteralNameRepeatButton` of
    `views:LiteralNameToggleButton` (zelfde stijlen; hun peer geeft de eigen naam zoals hij is,
    `LiteralName`), ook "Uitleg" en "Niet meer melden" van de statusregel met de naam van andere
    RGB-software; `LinkButton` en `EffectTile` doen dat ook. Een knop waarvan de inhoud zelf zo'n naam is, krijgt een `TextBlock` als inhoud, zoals
    de vinkjes van de apparaten van een scène. `UnderscoreNamesViewTests` bewaakt de pagina's.
  - **Koppen:** zet `AutomationProperties.HeadingLevel` op de tekst zelf, niet in een stijl: de
    stijl `SectionHeader` zit ook op teksten die geen kop zijn (de status van OpenRGB, de vraag van
    `ConfirmDialog`). Titel van een pagina `Level1`, een blok `Level2`, een kaart in een blok
    `Level3`. Een `TextBlock` in een `ControlTemplate` ziet UI Automation alleen in zijn ruwe
    weergave, dus als kop telt hij niet; daarom heeft Apparaten `PageWordmark` (een
    `DataTemplate`) en zit het kopje van een groep (`GroupStyle.HeaderTemplate`) niet in de boom:
    de groep draagt die naam. `HeadingStructureViewTests` bewaakt de koppen per pagina, in volgorde.
  - **Lijsten:** een `ItemsControl` is voor UI Automation een lijst en krijgt een
    `AutomationProperties.Name`, meestal de kop erboven; `ColorListEditor` geeft zijn `ListName`
    door aan zijn lijst (een naam op de `UserControl` zelf zou er een element met die naam omheen
    zetten). `AccessibleNamesViewTests.ColorPage_NamesEveryList` faalt op een lijst zonder naam.
  - **Schakelaars:** gebruik `views:ToggleSwitch` met de stijl `Switch` of `LargeSwitch` (de
    stijlen hebben dat type als doel), geen `ToggleButton`: zijn `AutomationPeer` geeft de
    klassenaam `ToggleSwitch` en "schakelaar" als soort, zodat Verteller "aan" of "uit" zegt. Het
    woord "Aan" of "Uit" in het template is `DecorativeText` (zie hierboven). Ligt een schakelaar
    over een kaart, zoals op Apparaten, houd dan met `RightPaddingConverter` ruimte vrij voor zijn
    breedte; `TextFit` laat het woord over de kaart toe, niet over een tekst ervan. `ToggleSwitchTests`.
  - **Zelf testen met Verteller** (Ctrl+Win+Enter): H en Shift+H lopen langs de koppen van een
    pagina met hun niveau; een schakelaar zegt bij Tab "…, schakelaar, aan" of "uit", en na
    Spatie de nieuwe stand; in een lijst van kleuren noemt hij de naam van de lijst.
- **Lettertypes:** Bricolage Grotesque (Regular, SemiBold, ExtraBold) en IBM Plex Mono Medium
  zitten als resource in `BuurmansRgb.UI.dll` (`src/BuurmansRgb.UI/Fonts`), per gewicht een
  eigen bestand omdat WPF van een variabel lettertype alleen het standaardgewicht toont. Ze
  vallen onder de SIL Open Font License; de licenties gaan als `Fonts\OFL-*.txt` mee en staan
  in `installer/THIRD-PARTY-NOTICES.txt`. Ontbreekt een letter, dan valt WPF terug op Segoe UI
  of Cascadia Mono/Consolas.
- **Icoon:** `design/icon/buurmansrgb.ico` is het icoon van beide exe's, het venster, het
  tray-icoon en de installer (`AppIconPath` in `Directory.Build.props`). In de titelbalk staat
  de kleine donkere versie als vector (`AppIconSmallDark`).

## Metingen

Gemeten op de ontwikkel-pc; "één kern" is het percentage van één CPU-kern.

| Wat | Situatie | CPU | Geheugen |
| --- | --- | --- | --- |
| Engine | Statisch, app dicht | ~0,07 % van één kern | 21–24 MB working set, 12–13 MB private |
| Engine | Regenboog op 30 fps, app dicht | ~0,35 % van één kern (~0,02 % van de pc) | 22–27 MB working set, 12,5–13 MB private |
| Engine | Allocaties (`dotnet-counters`), app dicht | Regenboog ~101 KB, statisch ~89 KB per minuut: geen meetbaar verschil door 1.800 frames per minuut | |
| Engine | Alles uit, met regenboog als effect | 0,00–0,12 % van één kern, geen render-timer | 19–28 MB working set, 12–13 MB private |
| Engine | Vergrendeld, slaapstand, scherm uit of schermbeveiliging | 0 frames, geen timer | |
| Engine | Een scène met een programma | ~0,05 % van één kern extra (~100 miljoen CPU-cycli per minuut) | ~0,3 MB voor de procesnamen |
| Engine | Tien scènes met een tijd en eigen kleuren | | ~51 KB op de heap |
| Engine | Regenboog, "Gemiste tijden inhalen" aan met twee scènes met een tijd (#51) | 0,49–0,75 % van één kern, main zonder deze uitbreiding 0,65–0,73 %: geen verschil buiten de ruis | 27–30 MB working set, 11–12 MB private (main 25–29 en 11–12 MB) |
| Engine | Regenboog, sneltoetsen aan (#52) | 0,36–0,39 % van één kern, zonder sneltoetsen (#51) 0,26–0,39 %: geen verschil buiten de ruis; een toets kost alleen iets als je hem indrukt | 26–28 MB working set, 11–11,7 MB private (zonder: 24–27 en 11–12 MB) |
| Engine | Regenboog, `pauseOnLockAndSleep` uit, een scène met een programma, niet vergrendeld (#54) | 0,31–0,60 % van één kern, zonder deze uitbreiding (#53) 0,49–0,52 %: geen verschil buiten de ruis. Vergrendeld scheelt het de ~0,05 % van het kijken in de proceslijst | 27–31 MB working set, 11–12,6 MB private (zonder: 26–31 en 11–13 MB) |
| Engine | Regenboog, met het volgen van het scherm (#55); Windows vergrendeld, het scherm niet apart gemeten; het verschil is het extra venster | Met `pauseOnLockAndSleep` uit 0,16–0,57 % van één kern, zonder deze uitbreiding (#54) 0,21–0,36 %: geen verschil buiten de ruis. Met het pauzeren aan (gepauzeerd) 0,10 tegen 0,08 % | 23–28 MB working set, 11–12 MB private (zonder: 23–28 en 11–11,6 MB) |
| Engine | Regenboog, `pausedLights` "keep", "off" en "dim" (#56); Windows vergrendeld, dus gepauzeerd; zonder pauze stuurt de engine niets anders dan eerst | "keep" 0,08–0,13 %, "off" 0,05–0,10 %, "dim" 0,05–0,10 % van één kern, zonder deze uitbreiding (#55) 0,03–0,16 %: geen verschil buiten de ruis. Dimmen of uit kost alleen één keer sturen bij het begin en eind van de pauze | 23–28 MB working set, 11–12,4 MB private (zonder: 23–28 en 11–12 MB) |
| Engine | Regenboog, `pauseOnLockAndSleep` uit, "Gemiste tijden inhalen" aan, "Nacht" om 23:00 en "Ochtend" met drie tijden (`loadAt` en twee `loadTimes`) (#57); zonder deze uitbreiding (#56) leest de engine alleen `loadAt` | 0,18–0,78 % van één kern, zonder deze uitbreiding 0,34–0,55 %: geen verschil buiten de ruis; de timer rekent alleen bij het plannen een paar tijden meer uit | 27–28,4 MB working set, 11–12,4 MB private (zonder: 27–28,2 en 11–12,3 MB) |
| Engine | Regenboog, `pauseOnLockAndSleep` uit, één scène met een programma (#58): zonder vinkje (pollen) en met `foregroundOnly` (de hook, geen pollen; zonder deze uitbreiding pollen); Windows vergrendeld, dus geen pollen en geen wisselingen van de voorgrond | Zonder vinkje 0,29–0,60 % van één kern, zonder deze uitbreiding (#57) 0,26–0,42 %; met `foregroundOnly` 0,29–0,36 % tegen 0,31–0,44 %: geen verschil buiten de ruis. Een wisseling van de voorgrond kost alleen iets als je wisselt | Zonder vinkje 25–27 MB working set, 11–13 MB private (zonder deze uitbreiding 25–28 en 11–12,7 MB); met `foregroundOnly` 25,5–26,7 en 10,9–12,3 MB (zonder: 25,2–26,4 en 11,1–12,8 MB) |
| Engine | Regenboog, `pauseOnLockAndSleep` uit, Windows vergrendeld (#59): zonder app, en met een client die elke 2 s het moederbord laat knipperen (`FlashDeviceAsync`) of zijn eerste zone (`FlashZoneAsync`), zonder beelden | Zonder app 0,23–0,47 % van één kern, zonder deze uitbreiding (#58) 0,13–0,34 %; het apparaat knipperen 0,86 % tegen 0,73–1,04 %; een zone knipperen 0,94–1,01 %: geen verschil buiten de ruis. Knipperen kost alleen iets zolang het duurt (frames op 30 fps) | Zonder app 25–26,5 MB working set, 10,9–12 MB private (zonder: 25–26,3 en 11–12,7 MB); met knipperen 37–48 MB working set, 12,7–18,3 MB private, voor apparaat en zone gelijk aan #58 (37–44,5 en 12,7–18,4 MB) |
| Engine | Regenboog, `pauseOnLockAndSleep` uit, Windows vergrendeld (#61): met de `FileSystemWatcher` op `settings.json` en niemand die het bestand wijzigt, en met elke 5 s een wijziging met de hand (`framesPerSecond` 29 en 30 om en om) | Zonder wijzigingen 0,39–0,49 % van één kern, zonder deze uitbreiding (#60) 0,36–0,44 %: geen verschil buiten de ruis, er pollt niets. Met een wijziging elke 5 s 0,88–1,07 %: lezen, toepassen en een seconde later de eigen opslag | Zonder wijzigingen 25–28 MB working set, 11,1–11,8 MB private (zonder deze uitbreiding 25–27,6 en 11–11,7 MB); met een wijziging elke 5 s 27–33 en 11,3–14 MB |
| Engine | Regenboog, `pauseOnLockAndSleep` uit, sneltoetsen aan, Windows vergrendeld, na de refactor (#63): één lezer voor de keuzewoorden in `settings.json`, één basisklasse voor de verborgen vensters, de sneltoetsen alleen in `WindowsGlobalHotkeys` bijgehouden; drie keer 60 s om en om met `kleur-kiezen` | 0,13–0,34 % van één kern, zonder de refactor (`kleur-kiezen`) 0,16–0,39 %: geen verschil buiten de ruis | 25,5–29,2 MB working set, 11,1–15 MB private (zonder: 25,7–28,7 en 11,3–12,8 MB); de eerste ronde van elk hoger, daarna gelijk (25,5–27 en 11,1–11,9 MB) |
| Engine | Regenboog, Windows vergrendeld, met de schermbeveiliging (#64): de voorgrond-hook staat nu altijd, ook zonder scène met `foregroundOnly`; vergrendeld komen er geen wisselingen van de voorgrond. Drie keer 60 s om en om met `pauseOnLockAndSleep` uit, en één keer met het pauzeren aan (gepauzeerd); zonder deze uitbreiding is main (#63) | Pauzeren uit 0,10–0,31 % van één kern, zonder deze uitbreiding 0,16–0,31 %: geen verschil buiten de ruis. Gepauzeerd 0,05 tegen 0,05 %. Wat een wisseling kost, staat in de rij hieronder | Pauzeren uit 25,7–28,9 MB working set, 10,9–11,8 MB private (zonder: 25,6–29 en 11,1–12,5 MB); gepauzeerd 24–25,8 en 11,2–12,1 MB (zonder: 24,1–25,9 en 11,3–12,8 MB) |
| Engine | Het werk per wisseling van de voorgrond met de schermbeveiliging (#64), los gemeten: de handlers van een Release-build twee keer 7 × 10.000 keer aangeroepen met het venster dat vooraan stond en met het bureaublad (`explorer.exe`), zonder echte wisseling en zonder hook in Windows, met een meetprogramma buiten de repo; main (#63) op dezelfde manier. Niet gemeten: wat Windows kost om de gebeurtenis naar de tray-thread te posten | Zonder scène met `foregroundOnly` 20–29 µs per wisseling (`SystemScreenSaverEvents.Tell`; bijna alles is de exe-naam via `ProcessImageName`, 20–28 µs, en `SPI_GETSCREENSAVERRUNNING` 0,6–1,3 µs alleen bij een `.scr`), main 0 µs (geen hook). Met zo'n scène 48–62 µs, main 22–23 µs: elke luisteraar leest de exe-naam zelf. Bij één wisseling per seconde ~0,002–0,003 % van één kern extra, met zo'n scène ~0,003–0,004 % | 80 bytes per wisseling, ~4,8 KB per minuut bij één per seconde; met zo'n scène 200–224 bytes, main 120–144 bytes |
| Engine | Regenboog op 30 fps, `pauseOnLockAndSleep` uit, Windows vergrendeld, met "Zones gelijk" (#65): aan bij de vijf gesimuleerde lampen met twee of meer zones met LED's, de lampen met de schakelaar (`simulated-argb` heeft standaard alleen in ARGB 1 LED's), en uit; drie keer 60 s om en om, zonder deze uitbreiding is de schermbeveiliging (#64) | Aan 0,36–0,52 % van één kern, uit 0,36–0,47 %, zonder deze uitbreiding 0,34–0,65 %: geen verschil buiten de ruis. Een frame alloceert ook met "Zones gelijk" niets (`LightingControllerZonesAlikeTests`) | Aan 26,3–28,6 MB working set, 11–12,6 MB private; uit 26,4–27,9 en 11,1–12,4 MB; zonder: 26,5–29,5 en 11,1–12,4 MB |
| Engine | Fonkelen, Komeet, Scanner en Vuur (#66) op 30 fps tegen Regenboog op de basis ("Zones gelijk", #65), `pauseOnLockAndSleep` uit, Windows vergrendeld. Na de review (eigen toeval per apparaat, minder fonkelingen, vuur zonder strepen) per effect zes keer 120 s om en om, Vuur vier keer; daarvoor drie keer 60 s. Daarnaast de tijd van één `Render` over 104 LED's (het gesimuleerde toetsenbord) in een Release-meetprogramma buiten de repo, 200.000 frames na het opwarmen, voor en na de review om en om, en voor Vuur ook voor en na de tweede review | Na de review: Regenboog op de basis 0,20–0,39 % van één kern (gemiddeld 0,31), met #66 0,21–0,44 % (0,35); Fonkelen 0,22–0,35 % (0,31), Komeet 0,17–0,43 % (0,23), Scanner 0,20–0,36 % (0,28), Vuur 0,23–0,46 % (0,34; gemeten vóór de tweede review, die 0,5 µs per frame meer kost, ~0,002 % van één kern). De spreiding binnen één effect is groter dan het verschil tussen de effecten: geen effect kost aantoonbaar meer dan Regenboog, maar een klein verschil valt met deze meting niet uit te sluiten. De eerste meting van 60 s gaf Komeet 0,34–0,55 % en Fonkelen 0,29–0,36 % tegen Regenboog 0,13–0,31 %; met de langere runs kwam dat niet terug (de CPU-tijd van Windows telt in stappen van 15,6 ms, ~0,013 % per 120 s). Twee runs zijn weggelaten: in één met Komeet liep de engine op naar 0,87 % en 64 MB working set, en in één met Scanner stopte hij na 55 s vanzelf ("Engine stopped" in het log, zonder fout). De oorzaak staat niet in het log, maar waarschijnlijk was het een `--exit` van een andere `BuurmansRgb.Engine.exe` in dezelfde Windows-sessie: de mutex en de events `Local\BuurmansRgb.Engine.*` hangen aan de sessie, dus een `--exit` of een start elders bereikt ook een engine met een eigen `APPDATA` en `USERPROFILE` (zie de meettips hieronder). Per frame van 104 LED's: Regenboog 1,3–1,7 µs, Golf 1,6–2,0, Fonkelen 1,9–2,2 (was 2,9–3,0: er branden minder LED's), Komeet 1,0–1,4, Scanner 0,8–1,3 en Vuur 7,1–7,2 µs (was 6,0 vóór de review en 6,6 vóór de tweede: de ruis wordt tussen twee plaatsen en tussen twee stappen in de tijd weer opgerekt); bij 30 fps is ook Vuur ~0,02 % van één kern. Een frame alloceert met elk effect niets (`LightingControllerAnimationTests`) | Na de review: Regenboog op de basis 25,6–27,9 MB working set, 10,9–12,4 MB private, met #66 25,8–29,2 en 10,9–12,7 MB; Fonkelen 25,7–27,9 en 10,9–12,1, Komeet 25,8–28,4 en 10,9–12,4, Scanner 25,8–27,9 en 11–12,7, Vuur 25,8–27,9 en 11–12,3 MB |
| Engine | Kleuren per effect (#69) op 30 fps tegen de basis (#68), `pauseOnLockAndSleep` uit, Windows vergrendeld: Komeet en Vuur zonder eigen kleuren op de basis, met vier eigen kleuren, en Komeet in de lampkleur met deze uitbreiding; drie keer 120 s om en om. Daarnaast de tijd van één `Render` over 104 LED's in een Release-meetprogramma buiten de repo, 200.000 frames na het opwarmen | Komeet: basis 0,16–0,36 % van één kern (gemiddeld 0,24), vier kleuren 0,17–0,31 % (0,26), lampkleur 0,13–0,31 % (0,25); Vuur: basis 0,30–0,39 % (0,35), vier kleuren 0,22–0,31 % (0,27): geen verschil buiten de ruis. Per frame van 104 LED's: Komeet 0,97–1,00 µs op de basis, 0,94–0,98 µs met één of vier kleuren (de eerste versie zocht de kleur per LED op en kostte 2,1 µs; nu zoekt hij de drie kleuren die een frame kan hebben één keer op), Scanner 0,80–0,87 tegen 0,80–0,81, Fonkelen 1,88 tegen 1,80 (één kleur) en 1,93 (vier: een kans per fonkeling meer), Vuur 7,18–7,40 tegen 7,19–7,27 µs. Een frame alloceert ook met vier kleuren niets (`LightingControllerAnimationTests`) | Komeet: basis 24–26 MB working set, 10,9–11,7 MB private, vier kleuren 23,9–25,7 en 11,1–11,8 MB; Vuur: basis 23,9–25,7 en 11–12,1 MB, vier kleuren 23,9–25,8 en 11–11,7 MB |
| Engine | 12 kleuren (#74) op 30 fps in Release, `pauseOnLockAndSleep` uit, sessie losgekoppeld: Kleurenloop met 3, 8 en 12 kleuren en Komeet met 4 en 12, twee keer 60 s om en om (na 15 s opwarmen). Het werk per frame hangt niet van het aantal kleuren af (de loop zoekt per LED twee buren op, de komeet per frame drie kleuren), en een frame met 12 kleuren alloceert niets (`LightingControllerAnimationTests`) | Kleurenloop 3 kleuren 0,42–0,49 % van één kern, 8 kleuren 0,26–0,39 %, 12 kleuren 0,18–0,42 %; Komeet 4 kleuren 0,34–0,39 %, 12 kleuren 0,47–0,49 %: binnen de ruis van eerdere metingen | 26,2–29,2 MB working set en 10,9–12,6 MB private bij elke meting; geen verschil tussen 3, 8 en 12 kleuren |
| Engine | Eigen kleuren in de gereedschapskist (#76) op 30 fps in Release, Regenboog, `pauseOnLockAndSleep` uit, sessie losgekoppeld: met 12 `customColors` tegen de basis zonder (#75); vijf keer 60 s om en om (na 15 s opwarmen). De engine bewaart de kleuren alleen; de render-loop raakt ze niet | 0,16–0,60 % van één kern (gemiddeld 0,31; één uitschieter van 0,60, de andere 0,16–0,29), basis 0,16–0,39 % (0,27): geen verschil buiten de ruis | 26,4–29,1 MB working set, 11,0–12,0 MB private (basis: 26,1–29,2 en 11,0–12,9 MB) |
| Engine | Verversen (#77) op 30 fps in Release, Regenboog, `pauseOnLockAndSleep` uit, zonder OpenRGB: zonder te verversen tegen de basis (#76), en met een client die elke 5 s `RescanDevicesAsync` aanroept (zonder beelden); twee keer 60 s om en om (na 15 s opwarmen). Zonder verversen draait er niets extra: de watcher schrijft alleen bij een klik | Zonder verversen 0,16–0,39 % van één kern, basis 0,21–0,23 %: geen verschil buiten de ruis. Elke 5 s verversen 0,91–1,01 %: elke keer een poging om OpenRGB te bereiken (~1 s, de verbindingstime-out, omdat Windows een geweigerde verbinding op 127.0.0.1 nog even opnieuw probeert) en een nieuwe apparatenlijst; gemiddeld 1,9 s per verversing doordat hij soms achter de gewone poging van elke 5 s wacht | Zonder verversen 26,6–27,8 MB working set, 11,1–11,6 MB private (basis: 26,7–27,7 en 11,1–11,7 MB); met verversen en een verbonden client 38–41 en 13,2–14,7 MB, zoals bij knipperen met een client (#59) |
| Engine | LED's tellen (#78) op 30 fps in Release, Regenboog, `pauseOnLockAndSleep` uit, zonder OpenRGB: zonder te tellen tegen de basis (#77), een verbonden client die niets doet, en een client die ARGB 1 van de gesimuleerde ARGB-controller telt (1 en 5 LED's per seconde, bij de laatste LED weer vanaf 1; zonder beelden); twee keer drie rondes van 60 s om en om, in twee volgordes (na 15 s opwarmen): zonder tellen, de basis en 1 per seconde zes keer, de client zonder tellen en 5 per seconde drie keer. Zonder tellen loopt er niets extra: alleen een `null`-controle per frame. Een frame alloceert ook tijdens het tellen niets (`LightingControllerZoneCountTests`) | Zonder tellen 0,26–0,70 % van één kern, basis 0,31–0,81 %: geen verschil buiten de ruis (in de eerste volgorde was de basis steeds lager, in de omgekeerde steeds hoger). Een verbonden client zonder tellen 0,60–1,04 %; tellen 1 per seconde 1,06–1,77 %, 5 per seconde 1,46–2,26 %. Tellen kost dus zo'n 0,5–0,9 % van één kern zolang het loopt; waar dat precies zit (de zone die naar 60 LED's gaat met een nieuwe apparatenlijst, een event per LED over de pipe, of het eerste werk aan nieuwe code) is niet apart gemeten | Zonder tellen 26,6–29,1 MB working set, 11,2–13,1 MB private (basis: 26,5–30,2 en 11,1–14 MB); client zonder tellen 37–40 en 12,2–13,9 MB; tellen 39–47 en 12,9–19,2 MB, zoals bij knipperen met een client (#59) |
| Engine | LED's tellen (#78, na de review) met Statisch, `framesPerSecond` 30, in Release, `pauseOnLockAndSleep` uit, zonder OpenRGB: zonder client, een verbonden client die niets doet, en een client die ARGB 1 van de gesimuleerde ARGB-controller telt met 1 LED per seconde (bij de laatste LED weer vanaf 1; zonder beelden); drie rondes van 60 s om en om (na 15 s opwarmen). Bij een statisch effect draait er zonder tellen geen render-loop; tijdens het tellen loopt hij op 30 fps, ook al verandert er maar één keer per seconde iets (zie `docs/ideas.md`) | Zonder client 0,03–0,08 % van één kern; een verbonden client zonder tellen 0,34–0,49 %; tellen 1 per seconde 1,27–1,61 %. Tellen kost dus zo'n 1 % van één kern zolang het loopt, iets meer dan met Regenboog (0,5–0,9 %), omdat de render-loop er dan helemaal bij komt | Zonder client 25,3–27,0 MB working set, 11,0–12,5 MB private; client zonder tellen 35,5–36,8 en 12,1–13,9 MB; tellen 38,7–45,6 en 13,3–18,7 MB, zoals met Regenboog |
| Engine | Richting (#79) op 30 fps in Release, Regenboog, `pauseOnLockAndSleep` uit, zonder OpenRGB: zonder richting tegen de basis (#78), en met `direction` 45 bij "Hele huis" (alle gesimuleerde apparaten over hun plekken); drie rondes van 60 s om en om, de volgorde per ronde omgedraaid (na 15 s opwarmen). Daarnaast de tijd van één `Render` over 104 LED's (het gesimuleerde toetsenbord) in een Release-meetprogramma buiten de repo, 200.000 frames na het opwarmen, per index en over de plekken van 45°. De plekken rekent de engine alleen uit als de hoek of de apparatenlijst verandert, en een frame alloceert ook met een richting niets (`LightingControllerDirectionTests`) | Zonder richting 0,29–0,47 % van één kern, basis 0,21–0,47 %; met 45° 0,13–0,55 %: geen verschil buiten de ruis. Per frame van 104 LED's: Regenboog per index 1,1–1,2 µs, over de plekken 1,0–1,5 µs; Golf 1,6–1,8 tegen 1,5–1,6 µs; Kleurenloop 1,7–1,9 tegen 2,2 µs (de plekken springen over de toetsen, de index loopt op); bij 30 fps is het verschil ~0,002 % van één kern. De plekken van het toetsenbord uitrekenen kost ~17 µs per nieuwe hoek | Zonder richting 26,7–29,0 MB working set, 11,2–12,0 MB private (basis: 26,6–28,9 en 11,1–11,9 MB); met 45° 27,0–28,5 en 11,1–11,7 MB. De plekken zelf zijn een `double` per LED per apparaat (~1 KB voor het toetsenbord) |
| Engine | Eigen effecten (#80) op 30 fps in Release, `pauseOnLockAndSleep` uit, zonder OpenRGB: Regenboog op de basis (richting, #79), Regenboog met één eigen effect in `effects.json`, en dat eigen effect bij "Hele huis" (alle gesimuleerde apparaten): een patroon van 104 kleuren, een kleur en een kleur zonder blijven staan, met 1–2 s overlopen, dus bijna altijd een overgang; drie rondes van 60 s om en om, de volgorde per ronde omgedraaid (na 15 s opwarmen). Daarnaast de tijd van één `Render` over 104 LED's in een Release-meetprogramma buiten de repo, 200.000 frames na het opwarmen. Een eigen effect maakt de engine alleen als de lijst van effecten of de verlichting verandert, en een frame alloceert niets (`StepEffectTests`, `LightingControllerCustomEffectTests`) | Regenboog op de basis 0,26–0,68 % van één kern, met deze uitbreiding 0,29–0,75 %; het eigen effect 0,26–0,49 %: geen verschil buiten de ruis (in de eerste ronde lag alles hoger, ook de basis). Per frame van 104 LED's: Regenboog 1,1–1,5 µs; een stap van één kleur 0,08–0,14 µs, ook tijdens het overlopen (één kleur voor alle LED's); een patroon van 104 kleuren 0,64–0,99 µs als het blijft staan en 1,4–1,8 µs tijdens het overlopen; een patroon van 24 kleuren uitgerekt over 104 LED's tijdens het overlopen naar een patroon van 104 2,0–2,4 µs; bij 30 fps hooguit ~0,007 % van één kern | Regenboog op de basis 26,6–29,9 MB working set, 11,1–12,0 MB private; met deze uitbreiding 26,7–29,1 en 11,0–12,0 MB; het eigen effect 27,1–29,5 en 11,1–12,0 MB. Een stap houdt zijn kleuren één keer in het geheugen (3 bytes per kleur), voor alle apparaten samen |
| Engine | Slepen in het paneel Eigen effect (#80, na review) in Release, zonder OpenRGB en zonder beelden voor de app: een client bewaart één eigen effect (4 stappen: twee patronen van 104 kleuren en twee kleuren) 30 keer per seconde, 30 s lang, één aanroep tegelijk, met zes eigen effecten in de lijst, en haalt bij elke `CustomEffectsChanged` de lijst op zoals de app; het effect staat op alle gesimuleerde apparaten. Basis: `effects.json` bij elke wijziging; nieuw: een seconde na de laatste wijziging en bij afsluiten. Drie rondes, de volgorde per ronde omgedraaid; gemeten over 25 s van het slepen | Basis 8,8–14,3 % van één kern, nieuw 6,1–7,2 %; een aanroep gemiddeld 1,5–1,9 ms, nieuw 0,4–0,6 ms; `effects.json` 900 keer geschreven, nieuw 1 keer, met de laatste waarde. Wat overblijft is vooral het ophalen van de hele lijst bij elke wijziging (zie `docs/ideas.md`) | Basis 56–65 MB working set, 25–35 MB private; nieuw 54–61 MB en 24–30 MB |
| Engine | Herstarten (#81) op 30 fps in Release, Regenboog, `pauseOnLockAndSleep` uit, zonder OpenRGB, zonder te herstarten: tegen de basis (eigen effecten, #80); drie rondes van 60 s om en om, de volgorde per ronde omgedraaid (na 15 s opwarmen). Zolang je niet herstart, doet de uitbreiding niets: één menu-item en een `null`-controle bij het starten. Herstarten zelf is niet gemeten (dat stopt en start services, wat alleen op de eigen pc mag) | Basis 0,31–0,44 % van één kern, nieuw 0,13–0,57 %: geen verschil buiten de ruis | Basis 26,8–29,7 MB working set, 11,1–12,2 MB private; nieuw 26,8–29,6 en 11,2–12,0 MB |
| Engine | Geen eigen effect onder de naam van een ingebouwd effect (#84) op 30 fps in Release, Regenboog, `pauseOnLockAndSleep` uit, zonder OpenRGB, zonder `effects.json`: tegen de basis (`schermlezer-namen`); vier rondes van 60 s om en om, de volgorde per ronde omgedraaid (na 15 s opwarmen). De engine kijkt de namen alleen na bij het lezen van `effects.json` en bij het bewaren van een eigen effect; de render-loop raakt het niet | Basis 0,18–0,62 % van één kern (gemiddeld 0,47), nieuw 0,26–0,44 % (0,31): geen verschil buiten de ruis | Basis 26,9–30,3 MB working set, 11,0–11,9 MB private; nieuw 27,0–29,8 en 11,2–12,2 MB |
| Engine | `ProcessImageName` gedeeld met de instellingen-app (#91, "Kies uit wat nu draait"): in `BuurmansRgb.Contracts`, `TryRead` via het gedeelde `TryReadPath`, `OpenProcess` via `Open`, en de onderdelen van Windows in `ProgramNames.ShellParts`. Los gemeten zoals bij #64: de handlers van een Release-build 7 × 10.000 keer aangeroepen met het bureaublad (`explorer.exe`; de sessie was losgekoppeld, dus er stond geen ander venster vooraan) en één ronde van `ProcessList.Find` 7 × 1.000 keer, met een meetprogramma buiten de repo, twee keer om en om met de basis (`verwijderen-bevestigen`). Daarnaast Regenboog op 30 fps in Release, `pauseOnLockAndSleep` uit, zonder OpenRGB, met één scène met `vlc.exe` en `foregroundOnly`; drie rondes van 60 s om en om, de volgorde per ronde omgedraaid (na 15 s opwarmen) | Per aanroep (mediaan): `ProcessImageName.TryRead` 19,9–20,2 µs, basis 19,9–20,3 µs; `SystemScreenSaverEvents.Tell` 20,5 tegen 20,4 µs; `SystemForegroundWindow.Tell` 23,5–24,0 tegen 23,7 µs; beide luisteraars via `ForegroundHook.Tell` 44,9–46,1 tegen 45,0–45,2 µs; `ProcessList.Find` 48,8–54,0 tegen 49,9–55,2 µs: geen verschil buiten de ruis. De engine 0,26–0,39 % van één kern, basis 0,34–0,57 %: geen verschil buiten de ruis | Per aanroep gelijk aan de basis: 80 bytes voor `TryRead` en `SystemScreenSaverEvents.Tell` (alleen de exe-naam; het pad blijft in de buffer die hij hergebruikt), 120 voor `SystemForegroundWindow.Tell`, 200 voor beide luisteraars en 176 voor `ProcessList.Find`. De engine 27,0–29,9 MB working set, 11,2–11,7 MB private (basis: 27,3–30,1 en 11,2–12,0 MB) |
| Engine | "Starten met Windows" gedeeld met de instellingen-app (#92, `AutoStartSwitch` en `GetAutoStartAsync`/`SetAutoStartAsync`): Regenboog op 30 fps in Release, `pauseOnLockAndSleep` uit, zonder OpenRGB en zonder scènes, app dicht; drie rondes van 60 s om en om met de basis (`programma-kiezen`), de volgorde per ronde omgedraaid (na 15 s opwarmen). De switch doet alleen iets bij een klik of als een app de opties leest, dus niets per frame | 0,26–0,36 % van één kern, basis 0,26–0,39 %: geen verschil buiten de ruis | 27,2–29,9 MB working set, 11,2–12,2 MB private (basis: 27,0–29,7 en 11,1–13,0 MB) |
| Engine | Refactor na de review van 28-10 (#93): `AutoStartSwitch.IsAccessError` ook voor de `catch` van `AutoStartExtensions`, en een ongebruikte `using` weg uit `TrayApplicationContext`; Regenboog op 30 fps in Release, `pauseOnLockAndSleep` uit, zonder OpenRGB en zonder scènes, app dicht; vijf rondes van 60 s om en om met de basis (`instellingen-aanvullen`, #92), in een reeks van drie en een van twee, de volgorde per ronde omgedraaid (na 15 s opwarmen). Er verandert niets per frame: de foutafhandeling van "Starten met Windows" draait alleen bij het starten en bij een klik | 0,26–0,34 % van één kern, met één uitschieter van 0,78, basis 0,31–0,44 %: geen verschil buiten de ruis | 26,8–29,6 MB working set, 11,0–12,0 MB private (basis: 26,9–29,8 en 11,1–12,8 MB) |
| Engine | Scherm van de eigen sessie (`scherm-uit-sessie`, #104): `GUID_SESSION_DISPLAY_STATUS` in plaats van de console-GUID, opnieuw registreren bij een sessiewissel en een logregel bij het begin en einde van elke pauze; Regenboog op 30 fps in Release, `pauseOnLockAndSleep` uit, zonder OpenRGB en zonder scènes, app dicht, sessie losgekoppeld (Extern bureaublad verbroken, dus geen sessiewissel tijdens de meting); drie rondes van 60 s om en om met de basis (`ci-pull-requests`, f36dd00, bovenop main), de volgorde per ronde omgedraaid (na 15 s opwarmen). Er verandert niets per frame, er komt geen timer of polling bij; een pauze kost één logregel. In het log van de branch staat bij het starten "Effects paused (locked)." en 150 ms later "Pause ended (locked)": de losgekoppelde sessie telt als vergrendeld tot `pauseOnLockAndSleep` uit `settings.json` is toegepast, zoals de basis dat zonder regel ook deed; geen pauze voor het scherm | 0,23–0,55 % van één kern, basis 0,39–0,47 %: geen verschil buiten de ruis | 26,4–29,0 MB working set, 11,1–12,3 MB private (basis: 26,2–28,9 en 10,9–12,8 MB) |
| Engine | OpenRGB weg na echte apparaten (`openrgb-weg`, #105): `HadRealDevices` in `SimulatedDevicesSwitch` (één bool die bij elke `DevicesChanged` meegaat in de beslissing die er al was), `hadRealDevices` in `settings.json` en `GetHadRealDevicesAsync`; Regenboog op 30 fps in Release, `pauseOnLockAndSleep` uit, zonder OpenRGB (dus de twaalf gesimuleerde apparaten, `hadRealDevices` niet gezet) en zonder scènes, app dicht, sessie losgekoppeld; drie rondes van 60 s om en om met de basis (`scherm-uit-sessie`, ad3d69c), de volgorde per ronde omgedraaid (na 15 s opwarmen). Er verandert niets per frame, er komt geen timer of polling bij; het feit wordt hooguit één keer geschreven. In ronde 3 van de branch kwam de sessie halverwege weer op een scherm (`RemoteConnect` in het log), vandaar de uitschieter in die ronde | 0,39–0,44 % van één kern (ronde 3 met de sessiewissel 0,73 %), basis 0,23–0,57 %: geen verschil buiten de ruis | 26,3–29,4 MB working set (ronde 3 tot 31,2 MB), 11,0–12,9 MB private (basis: 26,2–29,0 en 10,9–11,9 MB) |
| Engine | Eén statusregel en Herstarten vanuit de app (`een-melding`, #107): in de engine alleen `IEngineApi.RestartAsync`, dat het verzoek doorgeeft aan `TrayApplicationContext.RequestRestart`; de rest zit in de instellingen-app. Regenboog op 30 fps in Release, `pauseOnLockAndSleep` uit, zonder OpenRGB en zonder scènes, app dicht, sessie actief op de console (niet losgekoppeld; in de logs alleen het starten en "OpenRGB is not reachable"); drie rondes van 60 s om en om met de basis (`knop-reden`, 1016a0b), de volgorde per ronde omgedraaid (na 15 s opwarmen). Er verandert niets per frame, er komt geen timer of polling bij: `RestartAsync` is één IPC-aanroep die alleen werk doet als je op Herstarten klikt, en tijdens de meting klikte niemand | 0,23–0,49 % van één kern, basis 0,23–0,44 %: geen verschil buiten de ruis | 26,9–28,0 MB working set, 11,0–12,8 MB private (basis: 26,8–28,0 en 11,0–13,0 MB) |
| Engine | Autostart na een update (`update-autostart`): `autoStartChosen` in `settings.json`, bij het starten één keer gelezen (en voor een bestand zonder het veld één keer de Run-sleutel); verder alleen een event bij een klik op "Starten met Windows". Regenboog op 30 fps in Release, `pauseOnLockAndSleep` uit, `simulatedDevices` "always", zonder OpenRGB en zonder scènes, app dicht, zonder `--first-run` (dat zou de echte Run-sleutel schrijven); om en om met de basis (`refactor-na-panel-2026-11-02`, d34889a), de volgorde per ronde omgedraaid (na 15 s opwarmen). Eerst drie rondes van 60 s met een `settings.json` zonder het veld (zoals van 1.5.0), daarna twee met `"autoStartChosen": true`. Na de review nog drie rondes zonder het veld: de engine slaat de afgeleide keuze dan niet meer apart op, dus het bestand bleef ongewijzigd. Er verandert niets per frame, er komt geen timer of polling bij | Zonder het veld 0,21–0,31 % van één kern, basis 0,23–0,36 %; met het veld 0,23–0,29 %, basis 0,21–0,26 %; na de review zonder het veld 0,08–0,44 %, basis 0,18–0,31 %: geen verschil buiten de ruis | Zonder het veld 27,9–32,0 MB working set, 11,3–13,5 MB private (basis: 26,0–28,9 en 11,2–13,3 MB): ~1,5–2 MB working set meer door het éne keer opslaan (de code om JSON te schrijven). Na de review, zonder dat opslaan, 26,0–29,1 en 11,2–12,1 MB (basis: 26,0–27,2 en 11,3–13,2 MB; alleen de eerste ronde 28,1–29,1, daarna 26,0–27,2). Met het veld 25,9–27,2 en 11,2–12,1 MB (basis: 25,9–27,2 en 11,1–12,1 MB) |
| Engine | Andere RGB-software (`conflict-melding`): één `Process.GetProcesses()` bij het starten, na het ontwaken en bij "Verversen", geen timer of polling. Regenboog op 30 fps in Release, `pauseOnLockAndSleep` uit, `simulatedDevices` "always", zonder OpenRGB en zonder scènes, app dicht, sessie losgekoppeld; drie rondes van 60 s om en om met de basis (`installatie-uitleg`, 284d4e2), de volgorde per ronde omgedraaid (na 15 s opwarmen). De kosten van één check uit `engine.log` ("Other RGB software checked in … ms"), met ~410 processen op de pc: bij het starten (de eerste keer, met het compileren van `GetProcesses`) en bij "Verversen" (vijf keer via UI Automation, in de Debug-build met een nep-`SignalRgb.exe`, een kopie van `PING.EXE`) | 0,21–0,42 % van één kern, basis 0,18–0,39 %: geen verschil buiten de ruis. Eén check: bij het starten 7,5–10,0 ms (Release) en 8,1 ms (Debug), bij "Verversen" 4,6–6,2 ms; daartussen kost hij niets | 25,9–29,1 MB working set, 11,1–12,2 MB private (basis: 25,8–28,8 en 11,0–12,5 MB): gelijk. De lijst van processen is na de check weer weg |
| Engine | G HUB en Control Center herkennen (`rgb-software-herkennen`): `OtherRgbSoftwareList` van 7 naar 8 programma's en van 19 naar 22 exe-namen, alleen buiten de render-loop. Los meetprogramma in Release zonder engine: `SystemProcessSnapshot.Take()` + `FindIn` zoals `Check`, 300 keer na 50 keer opwarmen, en `FindIn` alleen 200.000 keer op één proceslijst; drie rondes om en om met main (674ef6b), volgorde per ronde omgedraaid, op een drukke pc met 536–683 processen | Eén check (mediaan) 9,5–13,5 ms, basis 8,2–13,0 ms; `FindIn` alleen 17–25 µs, basis 21–27 µs: geen verschil buiten de ruis. De render-loop en de engine tussen de checks veranderen niet | `FindIn` 432 bytes per aanroep, gelijk aan de basis; drie namen meer in de vaste opzoektabel |
| Engine | Instellingen beheren (`instellingen-beheer`): bewaren en terugzetten alleen bij een klik (de zip in het geheugen, `System.IO.Compression` pas dan geladen), het proces-id één keer na het verbinden; geen timer of polling in de engine. Regenboog op 30 fps in Release, `pauseOnLockAndSleep` uit, `simulatedDevices` "always", zonder OpenRGB en zonder scènes, sessie losgekoppeld; om en om met de basis (`conflict-melding`, d96ee84), de volgorde per ronde omgedraaid, na 15 s opwarmen. Eerst drie rondes van 60 s met de app dicht; daarna met de app (Release, venster buiten beeld) op Instellingen, waar hij elke 2 s het geheugen en de CPU van de engine leest: twee rondes, drie rondes en nog twee met daarbij de app op Scènes als maat voor de ruis | App dicht: 0,31–0,44 % van één kern, basis 0,34–0,39 %: geen verschil buiten de ruis. App op Instellingen: 0,26–0,39 % van één kern, basis 0,18–0,39 % (dezelfde branch op Scènes 0,18–0,57 %): ook binnen de ruis. Het lezen gebeurt in de app: met `Process.WorkingSet64` (een momentopname van alle processen) kostte dat de app 0,29 % van één kern, met `GetProcessMemoryInfo` en `GetProcessTimes` op één handle 0,00–0,10 % (basis 0,00 %) | App dicht: 25,8–29,0 MB working set, 11,0–12,3 MB private (basis 25,8–29,2 en 11,1–12,2 MB). App op Instellingen: 42,5–44,4 en 13,8–16,3 MB (basis 42,5–43,7 en 13,9–16,5 MB): gelijk. De app 105,2–105,7 MB working set (basis 105,1–109,7) |
| Engine | Opslaan opnieuw proberen (`reloadtest-stabiel`, #110): een opslag die faalt omdat een ander programma `settings.json` openhoudt, probeert `LightingSettingsSaver` tot vijf keer opnieuw op de timer die er al is; die code draait alleen als een opslag faalt, er komt geen timer of polling bij. Regenboog op 30 fps in Release, `pauseOnLockAndSleep` uit, zonder OpenRGB en zonder scènes, app dicht, sessie actief via Extern bureaublad; drie rondes van 60 s om en om met de basis (`main`, d34889a), de volgorde per ronde omgedraaid (na 15 s opwarmen) | 0,23–0,52 % van één kern, basis 0,29–0,62 %: geen verschil buiten de ruis | 27,2–30,1 MB working set, 11,1–12,7 MB private (basis: 27,3–30,2 en 11,2–12,6 MB) |
| Engine | Gewone taal (`gewone-taal`): `ZoneLengthKeeper` kent een zone aan `RgbZone.Key` (de id, anders de naam) in plaats van de naam, alleen bij een nieuwe apparatenlijst of een lengte; niets per frame. Regenboog op 30 fps in Release, `pauseOnLockAndSleep` uit, zonder OpenRGB en zonder scènes, app dicht; drie rondes van 60 s om en om met de basis (`main`, 2ab046b), de volgorde per ronde omgedraaid (na 15 s opwarmen) | 0,26–0,52 % van één kern, basis 0,23–0,65 %: geen verschil buiten de ruis | 27,0–31,3 MB working set, 11,1–11,8 MB private (basis: 26,8–30,5 en 11,1–12,1 MB) |
| Engine | Slaapstand vooraan (`slaapstand-vooraan`): alleen een nieuw `settings.json` begint met `pausedLights` "off" (`EngineSettings.CreateNew`); niets per frame, geen timer. Regenboog op 30 fps in Release, `pauseOnLockAndSleep` uit, zonder OpenRGB en zonder scènes, app dicht, sessie losgekoppeld; drie rondes van 60 s om en om met de basis (`gewone-taal`), de volgorde per ronde omgedraaid (na 15 s opwarmen). Daarna beide één keer zonder `settings.json`: de basis schrijft `"keep"`, deze uitbreiding `"off"` | 0,29–0,42 % van één kern, basis 0,26–0,47 %: geen verschil buiten de ruis | 27,1–32,8 MB working set, 11,3–12,2 MB private (basis: 27,3–30,2 en 11,3–12,7 MB) |
| Engine | Wat blijft bewaard (`wat-blijft-bewaard`): de kleur van een apparaat (en bij "Hele huis" van alle apparaten) gaat bij Kleur meteen mee met de schuiven, zonder knop. De engine zelf veranderde niet; tijdens het slepen krijgt hij nu `SetColorAsync` waar eerst niets kwam tot de knop. Release, Statisch, `framesPerSecond` 30, `pauseOnLockAndSleep` uit, zonder OpenRGB (twaalf gesimuleerde apparaten), app dicht; een client verbindt en stuurt 40 s lang 60 aanroepen per seconde, één tegelijk zoals de wachtrij van de app, en vraagt na elke `LightingChanged` de verlichting en de scène die aan staat, zoals de app: niets (de oude situatie), `SetColorAsync` voor "Hele huis" (nieuw), of `SetLedColorsAsync` voor alle 30 LED's van de strip (slepen met gekozen LED's, #62). Gemeten over 30 s, drie rondes om en om (na 15 s opwarmen). Slepen in de app geeft minder dan 60 aanroepen per seconde, want de wachtrij laat een nieuwere kleur een wachtende vervangen; `settings.json` wordt pas een seconde na de laatste kleur geschreven (één keer per sleep) | Niets 0,05–0,16 % van één kern; kleur slepen 3,8–5,7 % van één kern (0,2–0,3 % van de pc met 20 kernen); LED's slepen 4,6–7,7 %: kleur slepen kost niet meer dan LED's slepen, en alleen zolang je sleept | Niets 38,8–40,7 MB working set, 13,1–15,0 MB private; kleur slepen 51,3–56,1 en 22,4–26,6 MB; LED's slepen 52,8–57,4 en 23,6–27,8 MB |
| Engine | Startscènes (`startscenes`): alleen bij het starten, hooguit twee keer `File.Exists` (`profiles.json` en `profiles.json.broken`) en, op een nieuwe pc, één keer de vijf scènes schrijven; niets per frame, geen timer of polling. Een eigen engine is niet gemeten, omdat de mutex en de events van de engine (`Local\BuurmansRgb.Engine*`) voor de hele Windows-sessie gelden en die van de gebruiker zouden raken. Los gemeten in Release met `ProfileLibrary.AddStartScenes` op `JsonProfileStore` in een tijdelijke map, vijf keer na één keer opwarmen; een `profiles.json` van 1.103 bytes | Eenmalig: schrijven 1,3–1,8 ms; op een pc die al een `profiles.json` heeft alleen de beslissing, 0,05–0,08 ms; daarna niets | 7,0 KB allocaties bij het schrijven; de vijf scènes blijven als lijst in de bibliotheek (een paar KB), zoals elke scène |
| Engine | Uit om en Aan om (`uit-om`): geen eigen timer of polling; de tijden staan op de timer van de scènetijden (`ProfileTimer`), die alleen bij een wijziging, een klokverandering of het ontwaken opnieuw plant. Zonder Uit om en Aan om loopt er geen timer (`WholeHouseTimesTests.Off_WithoutTimes_IsNone_AndNoTimerRuns`). Niets per frame en geen luisteraar op de verlichting. Een eigen engine is niet gemeten, omdat de mutex en de events van de engine (`Local\BuurmansRgb.Engine*`) voor de hele Windows-sessie gelden en die van de gebruiker zouden raken. Los gemeten in Release met een tijdelijke test (daarna weg) op `ProfileLibrary` met `JsonProfileStore` in een tijdelijke map en de vijf startscènes, 20.000 keer na het opwarmen (schrijven 200 keer) | Per keer plannen `TryGetTimed` 1,7 µs met Uit om en Aan om, zonder 1,5 µs; `GetWholeHouseTimes` 0,3 µs. Eén Uit om met Aan om, inclusief één keer `profiles.json` schrijven voor de verlichting van daarvoor: 1,2 ms; `SetWholeHouseTimes` (schrijven) 1,0 ms | 1,1 KB per keer plannen (zonder 0,8 KB); 10 KB voor een Uit om met Aan om, 8,8 KB per opslag; `profiles.json` 230 bytes groter (1.128 → 1.357) |
| Engine | Scènes van een paar apparaten (`scene-bewerken`): geen timer, polling of luisteraar erbij en niets per frame; het werk zit alleen in het aanzetten van een scène (`Profile.LightingOver`). Een eigen engine is niet gemeten, omdat de mutex en de events van de engine (`Local\BuurmansRgb.Engine*`) voor de hele Windows-sessie gelden en die van de gebruiker zouden raken. Los gemeten in Release met een tijdelijke test (daarna weg): `ProfileLibrary.Load` van een scène met de globale verlichting en acht apparaten met eigen verlichting, voor alle apparaten (zoals vóór deze uitbreiding) en voor vier daarvan, drie rondes van 20.000 keer na het opwarmen, om en om | `Load` voor alle apparaten 5,6–7,8 µs, voor vier apparaten 7,6–10,8 µs; `LightingOver` alleen 1,0–2,1 µs. Eén keer per scène die aangaat, dus niet te merken | 1,7 KB per `Load` voor alle apparaten, 2,4 KB voor vier (0,7 KB voor de samengevoegde verlichting); `profiles.json` 102 bytes groter (3.046 → 3.148) voor één scène met vier ids |
| Engine | Meer programma's bij één scène (`scene-programmas`): `ProgramWatcher` maakt per naam een regel in dezelfde tabel en dezelfde set voor de proceslijst als eerst per scène; geen timer, polling of luisteraar erbij en niets per frame. Een eigen engine is niet gemeten (de mutex en de events `Local\BuurmansRgb.Engine*` gelden voor de hele Windows-sessie). Los gemeten in Release met een tijdelijke test (daarna weg): één ronde van `ProgramWatcher` met de echte `ProcessList` en een nepklok, 7 × 1.000 rondes na 200 om op te warmen, met 1, 3 en 20 namen, zonder en met een naam die draait (het testproces zelf), twee keer; de basis (`scene-bewerken`, 1b1e96c) met één naam op dezelfde manier | Per ronde 42–66 µs (mediaan) met 1, 3 of 20 namen, de basis 43–87 µs met één: geen verschil buiten de ruis; de proceslijst zoekt elke naam in een `HashSet`, dus meer namen kosten geen extra blik | 88 bytes per ronde zonder programma dat draait en 264 bytes met een, voor 1, 3 en 20 namen gelijk aan de basis (88 en 264) |
| Engine | Scènes en eigen effecten delen (`scene-delen`): alleen bij een klik op Exporteren, Code kopiëren, Importeren of Code plakken; geen timer, polling of luisteraar erbij en niets per frame. Brotli zit alleen in de app (`ShareCode`). Een eigen engine is niet gemeten (de mutex en de events `Local\BuurmansRgb.Engine*` gelden voor de hele Windows-sessie). Los gemeten in Release met een tijdelijke test (daarna weg) op `EngineApi` met de gesimuleerde apparaten: een scène met een eigen effect van drie stappen, acht apparaten met een eigen kleur, 100 per-LED-kleuren en vier apparaten die meedoen; drie rondes van 2.000 keer na 200 om op te warmen (importeren 200 keer) | Exporteren 29–117 µs, `SharedFileReader.Read` 37–182 µs, de code maken 3,8–4,0 ms (Brotli op de kleinste stand, in de app) en lezen 25–37 µs; importeren 2,4 ms per scène, oplopend tot 10–25 ms als er al honderden "Gamen (n)" zijn (de vrije naam zoeken). Eén keer per klik, dus niet te merken | 17–22 KB per export, 36–37 KB per lezen, 28 KB per code lezen, ~100 KB per import; de JSON 4.781 bytes, de code 636 tekens (een scène zonder per-LED-kleuren 482) |
| Engine | Overgang naar een scène (`scene-overgang`): een eigen engine is niet gemeten (de mutex en de events `Local\BuurmansRgb.Engine*` gelden voor de hele Windows-sessie). Los gemeten in Release met een tijdelijke testklasse (daarna weg) in een `git archive` van main (fa954a5) en van de branch: `RenderAnimationFrame` (Render + `DeviceOutput` + versturen) over één apparaat van 104 LED's op een `ManualClock`, 20.000 frames opwarmen en dan 200.000, vier rondes om en om met main; en het begin van een wissel (`Replace`) over de twaalf gesimuleerde apparaten, 2.000 keer. Zonder overgang komt er niets bij: geen timer, geen polling | Regenboog per frame 1,59–1,97 µs, main 1,53–1,87 µs: geen verschil buiten de ruis. Tijdens een overgang van regenboog naar regenboog 2,34–2,67 µs (~0,8 µs voor de mengkleur), van statisch naar statisch 0,83–0,87 µs; bij 30 fps ~0,008 % van één kern, alleen zolang de overgang loopt (standaard 0,5 s). Bij een statisch effect loopt de render-loop alleen tijdens de overgang en stopt daarna weer. Het begin van een wissel 11,4–13,2 µs met overgang tegen 9,2–10,7 µs direct (één render extra per apparaat voor de kleuren van dat moment). Na "alleen apparaten die veranderen gaan over" (opnieuw gemeten, 1f1e886 tegen de fix, om en om, de pc drukker dus alles hoger): een wissel van alle apparaten met overgang 31,5–38,6 µs (was 33,1–43,6), een scène van één apparaat 12,3–30,2 µs (was 13,5–48,9: de andere elf renderen niet meer extra), "Alles aan/uit" 14,7–40,7 µs (was 10,0–35,6): het vergelijken valt in de ruis | 0 bytes per frame, ook tijdens een overgang (`LightingControllerSceneFadeTests`). Per apparaat één buffer van 3 bytes per LED bij de eerste overgang, daarna hergebruikt (~336 bytes voor 104 LED's). Een wissel alloceert 2.040 bytes met overgang, 2.256 direct: de nieuwe effecten, zoals altijd. "Alles aan/uit" met overgang ~1,2 KB meer per wissel (de verlichting van vóór, om te vergelijken), een scène niets meer; een frame nog steeds 0 bytes |
| Engine | Laag boven het effect (`toetsenbord-laag`): geen eigen engine gemeten (de mutex en de events `Local\BuurmansRgb.Engine*` gelden voor de hele sessie). Los gemeten in Release in een testproces (tijdelijke testklassen in een kopie van `scene-overgang` en van de branch, `artifacts\toetsenbord-laag\meting.md` in de werkruimte van de nacht): `RenderAnimationFrame` over één apparaat van 104 LED's met Regenboog, 200.000 frames na 200.000 opwarmen, vier runs om en om | Per frame: vóór 1,23–1,48 µs; na zonder laag 1,25–1,66 µs, met een laag op 4 LED's (WASD) 1,25–1,38 µs, op alle 104 LED's 1,49–1,92 µs (binnen de ruis tot ~0,3 µs meer, ~0,001 % van één kern bij 30 fps). Statisch met een laag: geen render-loop | 0 bytes per frame (ook `RenderAnimationFrame_WithALayer_AllocatesNothing`); een paar honderd bytes per apparaat met een laag, één keer gemaakt bij een andere laag |
| Engine | Verversen terwijl OpenRGB lang zoekt (`verversen-time-out`): geen eigen engine en geen echte OpenRGB gemeten. Los meetprogramma in Release (`artifacts\verversen-time-out\` in de werkruimte van de nacht): `OpenRgbDeviceProvider` met de echte `OpenRgbNetConnector` tegen de nep-OpenRGB-server (`OpenRgbTestServer`) op loopback, één apparaat van 104 LED's; `SetLeds` 200.000 keer na 20.000 opwarmen, en 500 keer herladen na een `DeviceListUpdated`; drie rondes om en om met het begin van de branch (481af2c) | Per frame (`SetLeds` met versturen) 17,8–18,4 µs, vóór 17,9–18,3 µs, 0 bytes per frame; herladen 0,445–0,485 ms, vóór 0,444–0,456 ms: geen verschil buiten de ruis. Geen timer of polling erbij: het wachten loopt alleen tijdens een herlaadactie | Herladen ~74,1–74,7 KB tegen ~73,4–73,7 KB per keer (~0,5 KB meer: een `TaskCompletionSource`, de handler voor `Closed` en de vervolgtaak); proces 47–49 MB working set, 23–25 MB private, gelijk |
| Engine | Effecten opschonen (`effecten-opschonen`, refactorplan 26-11-2026, taak 5): de snelheid van Regenboog, Golf, Kleurenloop, Komeet, Scanner, Fonkelen en Vuur is een `const` (geen parameter, geen tak voor een negatieve snelheid, geen `FiniteSpeed`), één private `ColorAt` bij Regenboog en Golf (die van Kleurenloop is ongewijzigd), `EffectMath.CopyColors`. Geen eigen engine gemeten (de mutex en de events `Local\BuurmansRgb.Engine*` gelden voor de hele sessie). Los meetprogramma in Release zonder engine (`artifacts\effecten-opschonen\Meter\` in de werkruimte): `Render` van elk effect over 104 LED's, 20.000 frames opwarmen en 200.000 frames, vier rondes om en om met `json-bestanden-delen` (zonder deze taak) | Mediaan per frame vóór → na: Regenboog 1,60 → 1,55 µs (met plekken 1,26 → 1,24), Golf 2,23 → 2,21 (1,90 → 1,79), Kleurenloop (zes rondes na een laatste aanpassing van `ColorAt`, die weer de plek plus verschuiving krijgt zoals vóór de taak) 2,38 → 2,47 (spreiding 2,35–2,68, de code is gelijk aan vóór de taak, dus het verschil is ruis), met plekken 2,02 → 1,97, Komeet 1,56 → 1,55, Scanner 1,39 → 1,12, Fonkelen 2,47 → 2,47, Vuur 10,32 → 10,28 µs; de pc was niet stil | 0,00 B per frame vóór en na, bij alle effecten |
| Engine | Lichtcontroller opsplitsen (`lichtcontroller-opsplitsen`, refactorplan 26-11-2026, taak 10): `LightingController` in partial-bestanden, `CustomEffectPlayers`, `Mutate` en `SetOption`, geen render bij een `SetOverlay` die niets verandert. Geen eigen engine gemeten (de mutex en de events `Local\BuurmansRgb.Engine*` gelden voor de hele sessie). Los meetprogramma in Release zonder engine (`artifacts\lichtcontroller-opsplitsen\Meter\` en `meting.md` in de werkruimte): `RenderAnimationFrame` met Regenboog en alleen `Providers.Simulated`, 200.000 frames na opwarmen, vijf rondes om en om met het begin van de branch (75c67a5); en 20.000 keer `SetLighting` | Mediaan per frame vóór → na: toetsenbord (104 LED's) 1,331 → 1,280 µs, alle gesimuleerde apparaten (246 LED's) 3,767 → 3,702 µs: geen verschil buiten de ruis. `SetLighting` 4,785 → 5,020 µs per aanroep (spreiding 4,67–5,63, ruis) | 0,00 B per frame vóór en na; `SetLighting` 1.852 → 1.940 B per aanroep (de closures van `Mutate`, geen pad per frame) |
| Engine | WLED (`wled-koppeling`, na review ronde 1): de echte engine in Release van c7a39916, app dicht, met een eigen profielmap (`USERPROFILE`, `APPDATA` en `LOCALAPPDATA` van het meetprogramma), 30 fps en `"simulatedDevices": "never"`, zodat "zonder" echt geen apparaten heeft en de engine dan ook niet rendert. Twee nep-WLED's op loopback (`FakeWled`, 120 en 600 LED's, de tweede in 2 pakketten per frame); 15 s opwarmen, 300 s meten (10 polls), drie rondes in wisselende volgorde. Daarnaast per onderdeel een eigen proces met alleen de provider (`TestWledProviders` met een klok die de poll of de keepalive uitzet), en een proces dat alleen elke 30 s wakker wordt of alleen elke 30 s `/json/info` van twee adressen vraagt met `HttpClient`, met en zonder `Connection: close` (`artifacts\wled-meting-2\` in de werkruimte van de nacht). Na `--exit` kwam er geen pakket meer en stopte de engine in 0,09–0,12 s | **Engine:** statisch 0,23–0,28 % van één kern met twee WLED's tegen 0,07–0,10 % zonder (boven het budget van ~0 %); Regenboog 0,67–0,90 % met twee WLED's (binnen < 1 %) tegen 0,07–0,13 % zonder. **Per onderdeel**, alleen de provider: leeg proces 0,00 %; alleen de poll 0,15 % (drie keer gelijk, ~44 ms CPU per ronde van twee WLED's); alleen de keepalive 0,02–0,05 % (los 0,13 ms per tik van 3 pakketten); beide 0,16–0,17 %; 30 fps naar beide 0,67–0,78 %. Elke 30 s alleen wakker worden kost 0,01 %, elke 30 s twee keer `HttpClient` 0,11–0,15 %, met en zonder hergebruik van de verbinding. Het statische verschil is dus vooral de poll van 30 s, en daarvan vooral `HttpClient` zelf; de keepalive is een kwart of minder. Gaat het pollen achter elkaar door, dan kost een ronde 1,8–3,1 ms: de kosten zitten in koude code na 30 s stilte. Langer dan 5 min per proces is niet gemeten | Statisch met twee WLED's 27–45 MB working set, 13–22 MB private; Regenboog 28–45 MB en 13–22 MB (zonder WLED's 22–32 MB en 11–14 MB): binnen het budget |
| Engine | WLED, een zuiniger poll (`wled-koppeling`): een WLED die antwoordt krijgt elke 2 min een vraag in plaats van elke 30 s. Gemeten zoals in de rij hierboven (echte engine in Release, app dicht, eigen profielmap, 30 fps, `"simulatedDevices": "never"`, dezelfde twee nep-WLED's, 15 s opwarmen), met de engine van vóór (eaf2d3ee) en na (456f22d2) om en om in dezelfde sessie, drie rondes in wisselende volgorde. Langer dan toen, zodat er meer vragen van 2 min in vallen: statisch met twee WLED's 480 s (4 rondes van vragen, vóór 16), Regenboog 360 s (3, vóór 12), statisch zonder WLED's 300 s. De pc was niet stil (7–50 % belast). `artifacts\wled-meting-3\` in de werkruimte van de nacht. Na `--exit` kwam er geen pakket meer en stopte de engine in 0,09–0,15 s | Statisch met twee WLED's 0,15–0,16 % van één kern, vóór 0,21–0,27 %: binnen het budget voor een statische kleur met WLED's (< 0,2 %, na deze meting vastgesteld). Zonder WLED's 0,11–0,14 %, vóór 0,10–0,11 %: daar is geen WLED om te vragen, dus waarschijnlijk ruis (de pc was bij de nieuwe engine drukker). Regenboog met twee WLED's 0,61–0,71 %, vóór 0,68–0,79 % (binnen < 1 %). Statisch scheelt dat ~36 ms CPU per ronde die wegvalt | Statisch met twee WLED's 28–43 MB working set en 12–18 MB private, vóór 28–48 en 13–23 MB; Regenboog 29–42 en 13–18 MB, vóór 29–46 en 13–23 MB; zonder WLED's 22–31 en 11–14 MB, vóór 22–32 en 11–14 MB: binnen het budget |
| Schermopname, los proefprogramma | **Ontwikkel-pc** (i9-10900K, Intel UHD 630, twee monitoren van 1920 × 1080 op 60 Hz, SDR), deel 2 van het plan voor `schermsync`: Desktop Duplication met CsWin32, elk beeld verkleind tot 60 × 33 en teruggelezen, ook als het scherm stilstaat. Het proefprogramma staat buiten de repo (`Ai-work\adhoc\BuurmansRgb\2026-12-23-schermsync-meting\`: `src\` is de code, `meting\` de map om op een andere pc te draaien). Uitkomst: **CsWin32**, en **voorlopig een eigen proces**, want in de engine zou het ongeveer 43 + 41,7 = 85 MB worden (een schatting, niet in de engine gemeten), boven het budget van 60 MB. De meting op de pc met de twee monitoren moet dat nog bevestigen | Twee monitoren: 0,60 % van één kern op 30 fps (andere rondes 0,78 en 1,21 %) en 1,15 % op 60 fps, videokaart 7,9 en 15,8 %. Eén monitor: 0,33 en 0,70 %, videokaart 4,0 en 8,0 % | Eigen proces 67,7 MB working set met twee monitoren, 54,0 MB met één. Direct3D en de opname zelf: +41,7 en +28 MB; na opruimen blijft een proces op ~58 MB staan (ervoor 25 MB) |
| Engine en opnameproces | **Ontwikkel-pc**, Scherm (`schermsync`), lange meting: engine en `BuurmansRgb.Capture` in Release, gepubliceerd zoals de installer, app dicht, eigen profielmap, twee nep-WLED's (`FakeWled`, 120 LED's) op loopback, elk op Scherm met een eigen echte monitor; 7 minuten op 30 fps en 4 minuten op 60 fps, per minuut gemeten. De schermen stonden meestal stil, dus er kwamen weinig beelden: de CPU van het opnameproces is een ondergrens (elk beeld verwerken: zie de rij hierboven) | Engine 0,64–0,99 % van één kern op 30 fps, 1,19–1,61 % op 60 fps. Opnameproces 0,52–0,82 % en 0,28–0,62 % | Engine 24–39 MB working set, 15–18 MB private, loopt niet op. Opnameproces 66 MB en 37–38 MB private (budget: < 80 MB en < 3 % van één kern) |
| Engine en opnameproces | **Ontwikkel-pc**, Scherm (`schermsync`), dezelfde opzet, maar met een meetprogramma dat als app verbonden is (dat kost de engine ~10–20 MB extra); twee rondes van 60 s per stand. Zonder Scherm loopt er geen opnameproces | Engine zonder apparaten 0,12 en 0,17 %, twee WLED's op Statisch 0,16 en 0,26 %, Scherm met twee monitoren op 30 fps 0,73 en 1,05 %, op 60 fps 1,04 en 1,14 %, twee strips op één monitor (één opname) 0,92 en 0,96 %. Opnameproces 0,12–0,73 % | Engine 36–37 MB zonder apparaten, 48 MB op Statisch, 51–52 MB met Scherm op 30 fps, 55–56 MB op 60 fps, 58 MB met twee strips op één monitor (hoogste stand 59,8 MB). Opnameproces 66–67 MB, met één monitor 53 MB |
| Engine en opnameproces | **Ontwikkel-pc**, Scherm (`schermsync`) na review ronde 1 (monitor opnieuw opzoeken na een verlies, regels in `engine.log`): Release-build, app dicht, eigen profielmap, de gesimuleerde WLED van 100 LED's op Scherm met de hoofdmonitor, 30 fps, het scherm meestal stil; één minuut, daarna het opnameproces hard gestopt en na de herstart nog een minuut. Geen vergelijking met de rijen hierboven: één monitor en andere apparaten. Per beeld is er niets bij gekomen | Engine 0,44 en na de herstart 0,16 % van één kern, opnameproces 0,08 en 0,13 % | Engine 30,2 en 32,5 MB working set, 14,1 en 13,8 MB private; opnameproces 52,7 en 52,5 MB, 23,6 en 23,4 MB private |
| Engine en opnameproces | **Ontwikkel-pc**, de editor voor de indeling (`schermsync-indeling`): Release-build, app dicht, eigen profielmap, 30 fps, 15 s opwarmen en dan 60 s meten, om en om met `schermsync` (98c441ab). Regenboog op de gesimuleerde apparaten (drie paren) en Scherm op de gesimuleerde WLED van 100 LED's met de hoofdmonitor, het scherm meestal stil (zes paren). Per beeld komt er niets bij: de plekken van de LED's worden één keer per indeling berekend. LED 1 laten oplichten zelf is niet gemeten; het duurt hooguit 15 s | Engine met Regenboog 0,21–0,39 % van één kern, basis 0,26–0,42 %; met Scherm 0,39–0,73 % (gemiddeld 0,63), basis 0,47–0,91 % (gemiddeld 0,65): geen verschil buiten de ruis | Engine met Regenboog 27,2–28,7 MB working set en 11,9–12,1 MB private, basis 27,2–28,4 en 11,8–11,9 MB; met Scherm 29,1–32,0 en 13,7–15,7 MB, basis 29,2–33,7 en 12,4–15,9 MB |
| App (testproces, Release) | Losse LED's en letters op de toetsen (`ctrl-klik-selectie`): de engine verandert niet. Gemeten is `OnRender` van het voorbeeld van het gesimuleerde toetsenbord (104 toetsen, 900 px breed, 10 LED's gekozen, elke frame andere kleuren), in een tijdelijke testklasse (daarna weg) in Release, 20.000 beelden opwarmen en 5 × 40.000 beelden, drie keer om en om met de build van `toetsenbord-laag` (plus een eerdere run van vóór) (`artifacts\ctrl-klik-selectie\meting.md` in de werkruimte). Na: met letters op de toetsen. Zonder de 92 `DrawDrawing`-aanroepen (een proef) is het weer 18.352 B en ~13–16 µs: de view zelf maakt per beeld niets aan, de extra bytes zijn de opnames van WPF zelf. Bij 20 beelden per seconde is dat ~0,2 ms CPU en ~270 KB extra per seconde, alleen zolang het toetsenbord open in beeld is | Vóór 13,4–32,6 µs (beste 13,4), na 22,2–33,1 µs (beste 22,2) per beeld; de pc was niet stil, dus de ruis is groot | Vóór 18.352 B, na 31.864 B per beeld (WPF) |
| App (Release, zichtbaar) | Op Lampen, regenboog | ~5,0 % van één kern (was 10,2 % vóór de begrenzing van het voorbeeld) | 166 MB working set, 83 MB private |
| App (Release, zichtbaar) | Op Kleur met "Hele huis", regenboog | ~3,2 % van één kern (was 3,8 %) | 179 MB working set, 88 MB private |
| App (Release, zichtbaar) | Op Scènes, of geminimaliseerd, regenboog | 0,0–0,2 % (was 1,7 en 0,6 %): geen beelden | 182–191 MB working set, 89–97 MB private |
| App (Debug, Windows vergrendeld) | Lampen of Kleur, regenboog | ~2,1–2,4 % van één kern | 113–133 MB working set, 39–43 MB private |
| App (Release, Windows vergrendeld) | Contrastthema (#95): de kleuren van de templates als `DynamicResource`, zonder contrastthema; op Apparaten met het voorbeeld, regenboog op 30 fps, `pauseOnLockAndSleep` uit, zonder OpenRGB, venster 1240 × 820; drie rondes van 60 s om en om met de basis (`contrast-invoer`), na 15 s opwarmen. Vergrendeld tekent WPF niets, dus het tekenen zelf zit er niet in | 0,96–1,61 % van één kern, basis 0,96–1,90 %: geen verschil buiten de ruis. De LED's en de gloed lopen niet via `DynamicResource` | 116,9–117,6 MB working set, 39,9–42,1 MB private (basis 116,7–117,7 en 39,8–42,1 MB) |
| App (Release, Windows vergrendeld) | Contrastthema (#95), het opbouwen van een pagina: een `DynamicResource` kost iets bij het opbouwen van een template en bij een wissel, niet per beeld, dus dat is hier gemeten. Kleur (één apparaat gekozen) en Apparaten met 24 apparaten, elk 40 keer van nieuw tot en met de layout in een venster van 1240 × 820 buiten beeld, na 10 keer opwarmen, met een `Stopwatch` in een testklasse in een `git archive` van elke branch buiten de repo; zes rondes om en om met de basis (`contrast-invoer`), de volgorde per ronde omgedraaid, zonder contrastthema. Daarnaast op deze branch 40 wissels met een nep-contrastthema op een pagina die open is. Wat Apparaten, Kleur, Scènes en Instellingen tekenen (per element de plek, kleuren en doorzichtigheid) is zonder contrastthema gelijk aan de basis. Vergrendeld tekent WPF niets: het tekenen zelf is niet gemeten (openstaand punt, zie `docs/ideas.md`) | Kleur: mediaan per ronde 157–186 ms (gemiddeld 172,8), basis 171–191 ms (175,3); Apparaten: 32–39 ms (37,3), basis 34–36 ms (36,8): geen verschil buiten de ruis. Tot de dispatcher stil is, komt er bij beide 9 ms (Kleur) en 2 ms (Apparaten) bij. Een wissel tot de dispatcher stil is: Kleur ~18 ms aan en ~19 ms uit, Apparaten ~7 ms | Niet apart gemeten; het geheugen met een open venster staat in de rij hierboven |
| App (Release, Windows vergrendeld) | LED's die uit staan zichtbaar (`led-uit-zichtbaar`): op Apparaten met het voorbeeld, regenboog op 30 fps, `pauseOnLockAndSleep` uit, zonder OpenRGB, venster 1240 × 820; drie rondes van 60 s om en om met de basis (`contrastthema`, #95), na 15 s opwarmen. Vergrendeld tekent WPF niets, dus het tekenen zelf zit er niet in; dat staat in de rij hieronder | 1,09–1,43 % van één kern, basis 1,32–1,56 %: geen verschil buiten de ruis | 117,2–117,8 MB working set, 40,2–41,9 MB private (basis 117,0–123,2 en 39,8–42,6 MB) |
| App (Release, Windows vergrendeld) | LED's die uit staan zichtbaar (`led-uit-zichtbaar`), het tekenen van de LED's: `OnRender` met de layout, 2.000 beelden achter elkaar na 200 om op te warmen, met het thema van de app in een venster buiten beeld, met een `Stopwatch` in een testklasse in een `git archive` van elke branch buiten de repo; zes rondes om en om met de basis (`contrastthema`, #95), de volgorde per ronde omgedraaid. Een toetsenbord van 104 toetsen helemaal zwart (met de ring) en in een regenboog (zonder), en 30 bolletjes die uit staan. Vergrendeld tekent WPF de lijnen zelf niet: dat is niet gemeten (openstaand punt, zie `docs/ideas.md`) | Per beeld, zonder de eerste ronde van elk: 104 zwarte toetsen 47,4–49,0 µs, basis 44,7–46,0 µs; in een regenboog 46,4–47,2 µs, basis 43,3–47,8 µs; 30 bolletjes uit 80,9–86,8 µs, basis 69,9–73,7 µs, dus ~0,4 µs per bolletje voor de ring. Met beide 20 keer per seconde opnieuw getekend is dat samen ~0,3 ms per seconde | Toetsen 18.510 bytes per beeld, gelijk aan de basis (een toets had al een omtrek); 30 bolletjes uit 13.611 tegen 12.171 bytes, 48 bytes per bolletje die WPF bij de tekenopdracht met een lijn vastlegt. De ring zelf is één bevroren pen voor alle LED's en beelden: geen pen per beeld |
| App (Release, Windows vergrendeld) | Tekstgrootte (#97), het opbouwen van een pagina: de lettermaten als `DynamicResource`, en breedtes in em met een binding op de lettermaat, bij 100 %. Gemeten zoals bij het contrastthema (#95): Kleur en Apparaten met 24 apparaten, elk 40 keer van nieuw tot en met de layout in een venster van 1240 × 820 buiten beeld, na 10 keer opwarmen, in een `git archive` van elke branch buiten de repo; zes rondes om en om met de basis (`led-uit-zichtbaar`), de volgorde per ronde omgedraaid. In de vijfde ronde van de basis liep er een build naast (Kleur 206 ms). Daarnaast op deze branch 40 wissels met een nep-tekstgrootte naar 200 % en terug op een pagina die open is. Wat Apparaten, Kleur, Scènes en Instellingen bij 100 % tekenen, is gelijk aan de basis (per element de plek, kleuren en doorzichtigheid; alleen de volgorde van de titel en de keuze op Kleur in de boom is anders). Het tekenen zelf is niet gemeten (zie `docs/ideas.md`) | Kleur: mediaan per ronde 161–189 ms (gemiddeld 175,2), basis 172–206 ms (186,7); Apparaten: 31–37 ms (35,0), basis 31–42 ms (34,8): geen verschil buiten de ruis. Tot de dispatcher stil is, komt er bij beide ~9 ms (Kleur) en ~2 ms (Apparaten) bij. Een wissel tot de dispatcher stil is: Kleur ~28 ms naar 200 % en ~28 ms terug, Apparaten ~11 en ~10 ms | Niet apart gemeten. Bij 100 % laadt `TextSizes` niets; pas bij een andere factor leest hij één keer de maten uit `Tokens.xaml` en maakt een woordenboek van 14 getallen |
| App (Release, Windows vergrendeld) | LED-klikdoel (`led-klikdoel`, #98), het zoeken van de LED bij een klik of muisbeweging: `LedLayout.NearestLed` over de vakken van een toetsenbord van 104 toetsen (22 kolommen) en een strip van 300 LED's, op 10.000 willekeurige punten over de view en 12 px eromheen, 100 keer na 20 keer opwarmen, in een consoleprogramma buiten de repo; tegen de opzoeking per cel van eerst. Bij een muisbeweging loopt hij twee keer (`HitTestCore` en de tooltip). Daarnaast `OnRender` met de layout zoals bij `led-uit-zichtbaar`, 2.000 beelden na 200, vier rondes om en om met de basis (`tekstgrootte`, #97), nu met het onzichtbare raakvlak. Het opnieuw tekenen van het grotere vlak door WPF is niet gemeten: vergrendeld tekent WPF niets | `NearestLed` ~0,18 µs per punt bij 104 toetsen en ~0,38 µs bij 300 LED's (de opzoeking per cel ~4,5 ns); per muisbeweging dus hooguit ~0,8 µs. `OnRender`: 104 toetsen 44,1–44,7 µs, basis 44,2–48,6 µs; strip van 60 26,4–27,0 µs, basis 26,0–26,5 µs | `NearestLed` 0 bytes; `OnRender` 18.512–18.514 bytes per beeld bij 104 toetsen en 9.756 bij 60 bolletjes, gelijk aan de basis. Alleen een punt net buiten de view, waar `YieldsAt` naar de elementen erboven kijkt, maakt de hit test van WPF voor die elementen |
| App (Release, zichtbaar via Extern bureaublad) | Eén keer compileren (#100): tiered compilation uit, en ReadyToRun bij het publiceren. 12 gesimuleerde apparaten, Regenboog op 30 fps, `pauseOnLockAndSleep` uit, zonder OpenRGB, venster 1240 × 820; per start 30 s op Apparaten en daarna 30 s op Kleur met "Hele huis" (elk na 15 s opwarmen, de pagina gekozen via UI Automation), om en om met de basis (`minder-beweging`, #99), de volgorde per ronde omgedraaid: drie rondes met een gewone Release-build (een vierde viel weg: de sessie werd tussendoor losgekoppeld) en vier met een publicatie zoals de installer (`-r win-x64 --self-contained`). Over Extern bureaublad tekent WPF zonder videokaart en staan de animaties van Windows uit, dus het voorbeeld liep via "Laten lopen". Wat het tekenen op de videokaart met een venster op het eigen scherm kost (het stuurprogramma en de buffers van DirectX), is niet gemeten; .NET compileert daar dezelfde code, dus de winst hoort daar ook te gelden (openstaand punt, zie `docs/ideas.md`) | Gewone build: Apparaten 5,0–6,2 % van één kern (gemiddeld 5,7), basis 4,2–5,1 % (4,6); Kleur 2,8–3,6 % (3,3), basis 1,8–3,5 % (2,5). Publicatie: Apparaten 4,1–6,9 % (5,1), basis 3,8–4,6 % (4,3); Kleur 2,7–3,6 % (3,1), basis 2,4–3,2 % (2,7). Gemiddeld ~0,4–1,1 procentpunt meer, binnen de spreiding maar steeds dezelfde kant op: de code wordt één keer geoptimaliseerd, zonder wat .NET tijdens het draaien over de vaak gebruikte methodes leert (PGO), en de vooraf gecompileerde code (ReadyToRun) van .NET, WPF en de app, die minder geoptimaliseerd is, wordt nooit meer door volledig geoptimaliseerde code vervangen. Van de start tot de navigatie bruikbaar is (verbonden met de engine): publicatie 968–1.019 ms, basis 925–1.005 ms; gewone build 1.161–1.678 ms, basis 909–966 ms | Gewone build: Apparaten 122,1–123,6 MB working set, 43,5–45,2 MB private (basis 130,1–131,4 en 46,0–47,4 MB); Kleur 132,3–133,3 en 52,8–53,8 MB (basis 145,4–146,0 en 53,4–55,5 MB). Publicatie: Apparaten 121,8–123,1 en 44,3–45,9 MB (basis 129,9–131,7 en 45,9–47,5 MB); Kleur 132,3–132,6 en 54,2–54,4 MB (basis 145,3–149,1 en 54,1–58,3 MB). Dus 8 MB minder op Apparaten en 12–17 MB op Kleur. Op Kleur per soort geheugen (`QueryWorkingSetEx`): de gecompileerde code van .NET 20,9–22,1 MB (basis 32,1–32,4), DLL's 66,2–67,0 MB (basis 68,5–68,7), privé 44,1–45,3 MB (basis 44,6–48,5). De publicatie was 6,1 MB groter (177,7 → 183,8 MB, alle DLL's van de app met hun ReadyToRun-code); sinds alleen de app zelf die code krijgt, nog 0,7 MB (178,4 MB, zie de rij hieronder) |
| App (Release, zichtbaar via Extern bureaublad) | Eén keer compileren, de DLL's van de engine buiten ReadyToRun (#100, na de review): alleen `BuurmansRgb.UI.dll` en `CommunityToolkit.Mvvm.dll` krijgen ReadyToRun-code (`KeepSharedAssembliesIL`). Engine en app gepubliceerd zoals `installer\build.ps1` het doet (eerst de engine, dan de app, `-r win-x64 --self-contained`, `-o` naar één map buiten de repo), voor de basis (`minder-beweging`, #99), de vorige stand van deze branch (alle DLL's ReadyToRun) en de nieuwe, alle drie uit dezelfde map met broncode, zodat dezelfde DLL's byte voor byte gelijk zijn. Daarna gemeten zoals in de rij hierboven: vier rondes om en om, de volgorde per ronde omgedraaid; de eerste start van de vorige en de nieuwe stand (1.770 en 2.138 ms) en één uitschieter van de basis in ronde 2 (2.076 ms) tellen niet mee. Daarna nog zes rondes alleen de start | Apparaten gemiddeld 6,3 % van één kern, vorige stand 5,5 %, basis 5,6 %: binnen de spreiding (5,2–7,8 %, basis 5,3–5,9 %). Kleur 3,3 % (2,5–4,2 %), vorige 2,9 %, basis 2,2 % (1,8–2,3 %): ~1 procentpunt meer, steeds hoger dan de basis. Van de start tot de navigatie bruikbaar is: 1.047–1.096 ms, vorige stand 941–986 ms, basis 905–968 ms. Het venster zelf staat er na 548–582 ms (vorige 544–580, basis 530–575). De app is dus ~0,1 s later bruikbaar dan met alle DLL's ReadyToRun: StreamJsonRpc, MessagePack en Contracts, die hij bij het verbinden met de engine nodig heeft, compileert .NET nu zonder tiering in één keer volledig. Wat ReadyToRun op die DLL's met de engine doet, is niet gemeten (zie `docs/ideas.md`) | Gelijk aan de vorige stand: Apparaten 122,2–123,6 MB working set en 43,9–45,8 MB private (vorige 121,8–123,6 en 44,3–46,6 MB, basis 130,2–136,1 en 45,9–47,8 MB); Kleur 132,5–132,8 en 53,4–54,0 MB (vorige 132,0–132,5 en 53,9–54,4 MB, basis 145,8–148,5 en 54,6–55,3 MB). De publicatie: tegen de basis zijn alleen `BuurmansRgb.UI.dll` (1.078.784 → 1.683.456 bytes), `CommunityToolkit.Mvvm.dll` (146.760 → 299.008) en `BuurmansRgb.UI.runtimeconfig.json` anders (SHA-256); de andere 524 bestanden, ook `BuurmansRgb.Core.dll` (33.792 bytes), `BuurmansRgb.Contracts.dll` (476.672), StreamJsonRpc en MessagePack, zijn gelijk. In de vorige stand waren die 81.920 en 1.155.072 bytes, en ook 11 DLL's van pakketten anders. Samen 177,7 MB, vorige stand 183,8 MB, nu 178,4 MB. Sinds ReadyToRun alleen bij publiceren aanstaat (na de tweede review) opnieuw gecontroleerd in een verse `git archive` met een eigen lege NuGet-cache: een gewone build haalt geen pakketten voor ReadyToRun, en de publicatie is hetzelfde (dezelfde drie bestanden anders, 178,4 MB). Zonder `-r` (`installatie.md`) hebben ook alleen `BuurmansRgb.UI.dll` en `CommunityToolkit.Mvvm.dll` ReadyToRun-code en zijn de DLL's van de engine gelijk aan de basis; daar zijn ook `BuurmansRgb.UI.deps.json` en `BuurmansRgb.UI.pdb` anders, omdat de app voor ReadyToRun voor win-x64 gebouwd wordt |
| App (Release, buiten beeld, sessie actief) | Kleur in lagen (`kleur-lagen`): Kleur met "Hele huis" en negen apparaten zoals de mock van § 9 (374 LED's), regenboog op 30 beelden per seconde van de nep-engine van de UI-tests (geen echte engine), venster 1240 × 820 buiten beeld met het thema van de app; een tijdelijke testklasse in een `git archive` van main (a15ac87) en van de branch, 10 s opwarmen en 30 s meten, drie rondes met de volgorde per ronde omgedraaid. Het testproces maakt de beelden zelf (~0,35 MB/s in elke stand). De kleine strip van een kaart als twaalf losse `LedBulb`s kostte bij alles open 9–13 % en 4,8 MB/s; als één `SmallLedStrip` per kaart is het onderstaande | Alle kaarten dicht (zo begint "Hele huis") 1,9–2,2 % van één kern, main 5,8–7,0 %; alles open 7,1–7,9 %: de kleine strips en de chips komen bovenop het voorbeeld van nu. Allocaties dicht 1,52, main 2,39, open 3,56 MB/s | Dicht 134,6–138,1 MB working set, 65,5–66,4 MB private; main 136,5–137,0 en 67,8–68,0 MB; open 142,6–143,1 en 72,8–74,1 MB |
| App (Release, buiten beeld, sessie actief) | Kleur in de volgorde van het effect (`kleur-volgorde`): dezelfde testklasse en opzet als de rij hierboven, in een `git archive` van vóór (`kleur-lagen`, ca5f36e) en na, de nep-engine meldt Statisch, het voorbeeld loopt in regenboogbeelden, drie rondes met de volgorde per ronde anders | Alle kaarten dicht 2,2–2,6 % van één kern, vóór 2,3–2,6 %; alles open 7,4–7,7 %, vóór 7,1–9,4 %. Allocaties gelijk: dicht 1,54, open 3,57 MB/s. De effecttegels tekenen niets per beeld | Dicht 151,6–154,2 MB working set en 68,0–69,2 MB private, vóór 150,6–156,9 en 67,3–69,1 MB; open 159,4–159,6 en 75,4–75,6 MB, vóór 163,8–164,3 en 80,7–81,1 MB (~5 MB minder). Ongeveer 15 MB working set meer dan in de rij hierboven, voor vóór en na gelijk: een andere sessie |

De engine is gemeten in Release met de gesimuleerde apparaten en zonder OpenRGB (dan probeert hij
elke 5 seconden te verbinden; dat is het grootste deel van de CPU bij een statische kleur).
Wil je je eigen `settings.json` niet aanraken, start de engine dan met `USERPROFILE` en `APPDATA`
naar een lege map (bijv. via `ProcessStartInfo.Environment`): de engine schrijft dan zijn
instellingen en log daar, en een Release-build met `-p:AppOutputRoot=<map>\` komt buiten de repo.
Zo'n eigen map scheidt alleen de bestanden: de mutex en de events `Local\BuurmansRgb.Engine.*`
hangen aan de Windows-sessie. Een `--exit` van een andere `BuurmansRgb.Engine.exe` in dezelfde
sessie stopt dus ook de engine die je meet, en een start elders opent bij hem de instellingen-app;
start of stop tijdens een meting geen andere engine.
Meet allocaties met de app dicht, bijvoorbeeld met
`dotnet tool install -g dotnet-counters` en daarna
`dotnet-counters collect -p <pid van de engine> --counters System.Runtime --refresh-interval 60 --duration 00:05:00 --format csv`.
Vergelijk `dotnet.gc.heap.total_allocated` met een animatie en met een statische kleur: de teller
loopt in stappen van ongeveer 8 KB, dus een minuut per meetpunt zegt meer dan 5 seconden. De
app is gemeten met 12 gesimuleerde apparaten, 30 s per pagina, in een venster van 1240 × 820; met
Windows vergrendeld tekent WPF niets, dus die oudere meting mist het tekenen zelf (ook van de
gloed). Met een zichtbaar venster zit de app boven het budget van 150 MB working set; minder
beelden scheelt CPU, maar geen geheugen. Over Extern bureaublad tekent WPF zonder videokaart en
staan de animaties van Windows uit, zodat het voorbeeld stilstaat tot je "Laten lopen" kiest
(knop `StatusLineAction` in de statusregel, voor UI Automation); kijk tijdens een meting ook of de sessie
verbonden blijft (`query user`), want losgekoppeld tekent WPF niets meer. Private bytes tellen
de gecompileerde code van .NET niet mee: die staat sinds W^X twee keer in gedeeld geheugen, dus
vergelijk de working set. Waar die uit bestaat (DLL's, die code, privé), zie je per pagina met
`VirtualQueryEx` en `QueryWorkingSetEx` in een klein meetprogramma buiten de repo.

Waar het geheugen van de app zit (Release, zichtbaar venster, regenboog, gemeten met
`dotnet-counters`; de rijen vanaf "Waar de working set uit bestaat" over Extern bureaublad):

| Wat | Uitkomst |
| --- | --- |
| .NET-heap | ~8 MB levend, 23 MB vastgelegd; de rest van de 85–98 MB private is native: WPF met DirectX, de geladen DLL's en gecompileerde code |
| Tekenen zonder videokaart (`RenderMode.SoftwareOnly`, als proef) | 130–143 MB working set en 55–60 MB private (35–40 MB minder), maar op Lampen ~10,5 % van één kern tegen ~5–7 % |
| ReadyToRun bij het publiceren | Met tiered compilation aan geen verschil (85 tegen 85 MB private): private bytes tellen de code niet mee, en .NET compileert de methodes die vaak lopen toch opnieuw. Met tiered compilation uit (#100) zorgt het dat de app maar ~0,15 s later bruikbaar is in plaats van 0,2–0,7 s; alleen voor de DLL van de app en `CommunityToolkit.Mvvm`, want de andere deelt hij met de engine |
| Waar de working set uit bestaat (#100, Kleur met "Hele huis", vóór deze uitbreiding) | 145 MB: 68,5 MB DLL's (alleen gelezen, met andere programma's gedeeld), 32 MB gecompileerde code en stubs van .NET, 45 MB privé (de .NET-heap ~12 MB levend volgens `dotnet-gcdump`; de rest native: WPF, het tekenen, heaps). Met tiered compilation uit 21–22 MB code en 66–67 MB DLL's (minder van de JIT); privé gelijk |
| Tiered compilation uit (#100) | 8 MB minder op Apparaten, 12–17 MB op Kleur (zie de rij in de tabel hierboven). Als proef met omgevingsvariabelen: alleen `TieredPGO` uit scheelde 5–6 MB op Kleur |
| Kleur met "Hele huis", Windows vergrendeld (#100, als proef) | Kleur 134–137 MB working set tegen Apparaten 120 MB; de .NET-heap 12,2 tegen 5,7 MB (`dotnet-gcdump`). Zonder de voorbeeldkaarten scheelde Kleur 3–7 MB, zonder de verborgen delen per zone (Tellen en de lengte, die per zone ook verborgen gemaakt worden) 0–3 MB: de kaarten pas maken als ze in beeld komen kan dus hooguit een paar MB schelen (zie `docs/ideas.md`) |
| De kleinste gen0 van de GC (#100, als proef, `DOTNET_GCgen0size=400000`) | Apparaten 4–8 MB minder, Kleur 0–6 MB. Met `System.GC.Gen0Size` in `runtimeconfig.json` geen verschil; alleen de omgevingsvariabele werkte (zie `docs/ideas.md`) |
| Alleen de gekozen lamp op Kleur (`SetFrameDevicesAsync`) | Geen verschil in geheugen; allocaties van de app 860 → 805 KB/s met het toetsenbord gekozen |
| Allocaties op Lampen | ~2,2 MB/s: elke `LedBulb` maakte bij elke kleur een nieuwe gloed (`RadialGradientBrush`). Sinds #45 komen de gloeden uit een cache (kleur afgerond op 5 bits per kanaal): 1,64 MB/s, CPU en geheugen gelijk. Een masker per maat (`PushOpacityMask`) gaf 1,8 MB/s maar twee keer zoveel CPU |

De CPU van de app schommelt tussen metingen van 30 s flink (dezelfde build: 0,6 en 2,7 % op Kleur),
dus vergelijk allocaties of meet meer keren.

## Installer bouwen en testen

```powershell
powershell -ExecutionPolicy Bypass -File .\installer\build.ps1 -Version 1.2.3
```

`installer\build.ps1` bouwt `artifacts\installer\out\BuurmansRgb-setup.exe` (Inno Setup 7.1,
ongeveer 77 MB): engine en instellingen-app self-contained, de MSI van OpenRGB 1.1 (installeert
de service `OpenRGB`) en de setup van PawnIO 2.2.0. Het script controleert de SHA-256 van beide
downloads en haalt de Inno Setup-compiler van NuGet; met `-Iscc <pad>` gebruik je een eigen
`ISCC.exe`. Zonder `-Version` is de versie 1.0.0. Alles komt in `artifacts\installer`, dat git
negeert. Hoe het werkt en waarom: [openrgb-meeleveren.md](openrgb-meeleveren.md).

Het script publiceert eerst de engine, dan het opnameproces (`BuurmansRgb.Capture.exe`) en dan de
instellingen-app naar dezelfde map; ze delen de .NET-runtime, dus het opnameproces voegt er 1,4 MB
aan toe. De setup stopt het opnameproces bij een update en bij verwijderen samen met de engine. De
laatste publicatie compileert de app vooraf met ReadyToRun (zie "Bouwen, starten en testen"), net als elke
andere `dotnet publish` van de app. Wat `dotnet publish` daarvoor de eerste keer van nuget.org
haalt: met `-r win-x64 --self-contained`, zoals het script, haalt de engine al de runtime voor
win-x64 (`microsoft.netcore.app.runtime.win-x64`, `microsoft.windowsdesktop.app.runtime.win-x64`
en `microsoft.aspnetcore.app.runtime.win-x64`) en de app daarna alleen de compiler
`microsoft.netcore.app.crossgen2.win-x64`; zonder `-r` (zie `installatie.md`) haalt de app alle
vier, want ReadyToRun compileert tegen die runtime, al blijft de app afhankelijk van de
geïnstalleerde .NET. Een gewone build of test haalt geen van vier. De DLL's die de engine ook
laadt, laat de app daarbij zoals ze zijn (target `KeepSharedAssembliesIL` in
`BuurmansRgb.UI.csproj`).

Omdat ReadyToRun alleen aanstaat als `dotnet publish` loopt, publiceer je de app met
`dotnet publish` zonder `--no-restore`: na een gewone build mist het assets-bestand het target
`net10.0-windows/win-x64` en faalt de publish met NETSDK1047. Een publicatie uit Visual Studio of
met `msbuild -t:Publish` of `dotnet build -t:Publish` zet `_IsPublishing` niet en krijgt dus geen
ReadyToRun; de app is dan 0,2–0,7 s later bruikbaar (niet getest).

- **Na installeren** start de installer de engine als de gewone gebruiker met `--first-run`,
  na elke installatie, ook een update; de installer weet niet welke van de twee het is. De engine
  zet "Starten met Windows" dan aan als het uit staat en de gebruiker het nog nooit zelf aan- of
  uitzette (`autoStartChosen` in `settings.json`, gezet door `AutoStartSwitch.Chosen`, dus door
  het tray-item en de schakelaar bij Instellingen; `EngineHost.StartAutoStart`). Een
  `settings.json` zonder het veld (1.5.0 of eerder) krijgt het bij het starten uit de
  Run-sleutel: uit telt als keuze, want die installer zette het aan; een Run-sleutel die niet te
  lezen is, geeft geen keuze. De engine schrijft dat niet apart weg maar met de eerstvolgende
  opslag: apart opslaan zou een `settings.json` die bij het starten niet te lezen was
  (vergrendeld, geen toegang) met de standaardinstellingen overschrijven. Een engine met
  `--first-run` schrijft de echte Run-sleutel, dus niet zo starten met een eigen profiel op je
  eigen pc; de tests gebruiken `FakeAutoStart`.
- **Update testen in Windows Sandbox** (met de hand, de `.wsb` hieronder doet het niet): installeer,
  zet "Starten met Windows" uit in het tray-menu, draai dezelfde setup nog een keer en kijk of het
  vinkje uit blijft en `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` geen `BuurmansRgb`
  heeft; `settings.json` zegt `"autoStartChosen": true`.
- **Engine stoppen** in een script: `BuurmansRgb.Engine.exe --exit` (een tweede start geeft het
  signaal `Local\BuurmansRgb.Engine.Exit` en stopt meteen; de engine zelf is binnen een paar
  tienden van een seconde weg, wacht daarop met `Wait-Process BuurmansRgb.Engine`). De installer
  gebruikt bij een update nog `taskkill /F`, omdat een engine van 1.0.0 `--exit` niet kent; de
  uninstaller hoort bij de geïnstalleerde engine en gebruikt het wel.
- **Scène of alles aan/uit** in een script: `BuurmansRgb.Engine.exe --scene "<naam>"`,
  `--all-on` of `--all-off`; de exitcode zegt hoe het ging (zie "Scènes van buitenaf" bij "Hoe
  de engine werkt"). Net als `--exit` bereikt het de engine van je eigen Windows-sessie, ook als
  je hem met een eigen `APPDATA` startte.
- **Verwijderen** stopt de engine, haalt de autostart weg en vraagt dan of OpenRGB en PawnIO
  ook weg moeten (alleen als deze installer ze heeft geïnstalleerd), en of je instellingen weg
  moeten. Stil verwijderen (`/VERYSILENT /SUPPRESSMSGBOXES`) beantwoordt alles met "Nee"; alle
  parameters voor stil installeren en verwijderen staan in `installatie.md`.
  Alles geldt alleen voor de gebruiker die het verwijderen startte (`verwijderen-netjes`):
  - Inno Setup draait de uninstaller twee keer: de eerste kopie als de gebruiker, die een
    verhoogde tweede start en daarop wacht. Beantwoordt een andere beheerder de UAC-vraag, dan
    draait de tweede als die beheerder, met diens `HKCU`, `{userappdata}` en `{username}`.
    `ExecAsOriginalUser` werkt niet in Uninstall. `InitializeUninstall` leest daarom via WMI
    (`Win32_Process`, `GetOwnerSid` en `GetOwner`) de eigenaar van zijn ouderproces, de eerste
    kopie; een ouder die later startte dan hijzelf is een ander proces met hetzelfde id.
  - Dezelfde gebruiker: `BuurmansRgb.Engine.exe --exit`, tot 10 s wachten tot zijn engine weg is
    (WMI, per SID), dan `taskkill /F /FI "USERNAME eq DOMEIN\naam"` voor engine, opnameproces en
    instellingen-app als vangnet; autostart uit `HKCU`, instellingen uit `{userappdata}`.
  - Een andere beheerder: geen `--exit` (de signalen `Local\BuurmansRgb.Engine*` hebben de
    standaard-DACL van de gebruiker, dus een proces van een ander account opent ze niet), meteen
    `taskkill` met de filter; autostart uit `HKU\<SID>\...\Run`, instellingen uit `AppData` van
    `HKU\<SID>\...\User Shell Folders` (`%USERPROFILE%` uit `ProfileList`) of anders `Shell
    Folders`, maar alleen als die map onder `ProfileImagePath` uit `HKLM\...\ProfileList` ligt
    (de gebruiker kan zijn eigen `Shell Folders` overal heen laten wijzen, ook naar de `AppData`
    van de beheerder); anders blijven de instellingen staan met een regel in het log.
  - Niet vast te stellen: toch `--exit` (het bereikt alleen de engine van wie de uninstaller
    draait), een vaste 3 s wachten (een bewuste vereenvoudiging: de SID van wie de uninstaller
    draait is meestal wel te lezen, maar voor dit zeldzame geval is volgen per SID niet nodig),
    dan `taskkill` alleen voor `{username}`; autostart en instellingen van niemand weg.
  - Wat er gebeurde staat in het verwijderlog (`Uninstall started by`, `The engine exited after
    --exit`, `Removed ...`). `InstallerScriptTests` (Engine.Tests) controleert de tekst van het
    script: geen `[UninstallRun]`, elke `taskkill` na `InitializeUninstall` met de filter, `--exit`
    vóór de eerste `taskkill` en gelijk aan `EngineOptions.ExitArgument`, geen `DelTree` op
    `{userappdata}`, en `AppData` van een andere gebruiker alleen binnen zijn
    `ProfileImagePath`. Ook dat de namen bij de engine passen: `AppName` gelijk aan
    `DataFolder.Name` (de map in `%AppData%` en, via `RegistryAutoStart.ValueName`, de waarde in de
    Run-sleutel die de uninstaller weghaalt) en `FirstRunArgument` gelijk aan
    `EngineOptions.FirstRunArgument` en gebruikt op de `[Run]`-regel.
- **Verwijderen als gewone gebruiker met het wachtwoord van een andere beheerder** (met de hand
  in Windows Sandbox, nadat de `.wsb` hieronder klaar is of in een eigen Sandbox met
  `artifacts\installer\out` gekoppeld; nooit op je eigen pc):
  1. Installeer stil als de beheerder van de Sandbox en sluit diens engine af met
     `& "C:\Program Files\BuurmansRgb\BuurmansRgb.Engine.exe" --exit` (één engine per sessie).
  2. Maak twee accounts: `net user Gewoon Test123! /add` en `net user Beheer Test123! /add`,
     `net localgroup Administrators Beheer /add`.
  3. Start als Gewoon de engine, zodat Gewoon een autostart en `%AppData%\BuurmansRgb` krijgt:
     `runas /user:Gewoon "\"C:\Program Files\BuurmansRgb\BuurmansRgb.Engine.exe\" --first-run"`.
  4. Start als Gewoon het verwijderen:
     `runas /user:Gewoon "\"C:\Program Files\BuurmansRgb\unins000.exe\" /LOG=C:\Users\Public\uninstall.log"`,
     en beantwoord de UAC-vraag
     met Beheer en zijn wachtwoord; zeg "Ja" op de vraag over de instellingen.
  5. Controleer: de engine van Gewoon is weg (`Get-Process BuurmansRgb.Engine -IncludeUserName`),
     de `BuurmansRgb`-waarde onder `HKU\<SID van Gewoon>\Software\Microsoft\Windows\CurrentVersion\Run`
     is weg (SID met `(New-Object Security.Principal.NTAccount Gewoon).Translate([Security.Principal.SecurityIdentifier])`),
     `C:\Users\Gewoon\AppData\Roaming\BuurmansRgb` is weg, en de autostart en
     `%AppData%\BuurmansRgb` van de beheerder van de Sandbox (`WDAGUtilityAccount`) en van Beheer
     staan er nog. `C:\Users\Public\uninstall.log` zegt
     `Uninstall started by ...\Gewoon (...), elevated as Beheer` en `Engine --exit skipped`.
- **Testen in Windows Sandbox**, zonder iets op je eigen pc te installeren:
  1. Zet eenmalig Windows Sandbox aan (Windows-onderdelen → "Windows Sandbox", vraagt een
     herstart).
  2. Draai `installer\build.ps1` en dubbelklik daarna op
     `artifacts\installer\BuurmansRgb-test.wsb`.
  3. De Sandbox installeert stil, controleert de service, poort 6742, de engine, de autostart
     en de verbinding, verwijdert weer en controleert opnieuw. De uitkomst staat in
     `artifacts\installer\sandbox-results\result.json`, met `setup.log`, `uninstall.log` en
     `transcript.txt` erbij. In de Sandbox is er geen RGB-hardware, dus 0 apparaten via
     OpenRGB is normaal.

## Een release maken

`.github/workflows/release.yml` bouwt en test de solution op een Windows-runner van GitHub, bouwt
de installer met `installer\build.ps1` en zet `BuurmansRgb-setup.exe` met zijn SHA-256 als
download bij een GitHub Release, met een korte installatie-uitleg en de wijzigingen sinds de
vorige release. Starten kan op twee manieren:

- een tag pushen (de versie is de tag zonder `v`):

  ```bash
  git tag v1.1.0
  git push origin v1.1.0
  ```

- of op GitHub bij **Actions → Release → Run workflow** een versie invullen (bijv. `1.1.0`); de
  workflow maakt de tag `v1.1.0` dan zelf, op de commit waarop hij draait.

Een versie moet de vorm `1.2.3` hebben. Faalt de build, een test of het downloaden van OpenRGB
of PawnIO, dan komt er geen release. De installer is niet ondertekend, dus SmartScreen
waarschuwt nog (zie `ideas.md`). Is de repository privé, dan kunnen alleen mensen met toegang
de release zien en downloaden.

## Zelf testen op echte hardware

Vergrendelen, slaapstand en echte apparaten zijn niet na te bootsen in de tests; deze stappen
doe je zelf. Noteer wat werkt in [hardware.md](hardware.md).

### Voor elk apparaattype

1. Sluit de software van de fabrikant af, start OpenRGB als administrator met de SDK-server
   aan, daarna de engine en de instellingen-app.
2. Vergelijk per apparaat het aantal LED's en de zones met OpenRGB.
3. Kies een statische kleur, verander de helderheid en kies "Regenboog". Kies daarna
   "Fonkelen", "Komeet", "Scanner" en "Vuur": lopen ze op het apparaat zelf even vloeiend als
   in het voorbeeld (kies het apparaat bij Kleur, of klap bij "Hele huis" zijn kaart open), en gaat de komeet bij een fan netjes rond (OpenRGB zegt niet waar LED 1
   zit, dus hij kan de andere kant op draaien)?
4. Zet de pc in slaapstand, maak hem wakker en wacht 10 seconden: de kleuren horen terug te
   zijn.
5. Noteer in `docs/hardware.md` wat werkt, en bij een videokaart of hij een "Direct"-modus
   heeft.

### OpenRGB-status en gesimuleerde apparaten

1. Start de engine en de app met de OpenRGB-service uit, met een `settings.json` zonder
   `hadRealDevices`: rechtsboven staat "Nog geen echte apparaten gevonden" (de technische status
   "OpenRGB: niet bereikbaar" met de tip in de tooltip en bij Instellingen), zonder "Herstarten"
   en zonder statusregel, en de gesimuleerde apparaten staan er. Start de service: binnen 5
   seconden staat er "5 apparaten verbonden" (het aantal), verschijnen de echte en verdwijnen de
   gesimuleerde, en staat er `"hadRealDevices": true` in `settings.json`. Stop de service: de
   gesimuleerde komen niet terug, rechtsboven staat "Geen verbinding met je apparaten" met
   "Herstarten", de statusregel bovenaan Apparaten en Kleur zegt dat de verbinding weg is, met
   "Opnieuw verbinden", en in de lijst zegt de kaart van Apparaten "Hier komen je apparaten zodra
   de verbinding terug is" met de verwijzing naar Herstarten, zonder eigen knop. Pauzeer via het
   tray-menu: de pauze staat onder "Details" van de statusregel, met "Hervatten". Klik op "Opnieuw
   verbinden" terwijl de service uit is: die knop en "Verversen" zeggen "Zoeken…" en daarna staat
   de melding dat OpenRGB niet bereikbaar is; start de service: de echte apparaten komen terug,
   de kaart en de statusregel zijn weg. Herstart de engine terwijl de service uit is: geen gesimuleerde
   apparaten en dezelfde kaart. Zet `hadRealDevices` in `settings.json` met de hand op `false`:
   binnen een seconde staan de gesimuleerde apparaten er weer. Kijk of de tooltip van het
   tray-icoon steeds hetzelfde zegt als de technische status in de tooltip van de app en bij
   Instellingen.
2. Kies "Altijd" en "Nooit" en kijk of de apparaten meteen meeveranderen; herstart de engine en
   kijk of de keuze bewaard is.
3. Heeft een apparaat geen "Direct"-modus, kijk dan of het de waarschuwing krijgt, en noteer
   of het de kleur toch volgt.

### Verversen

1. Geef een koptelefoon (of een ander USB-apparaat) een eigen kleur. Zet hem uit, wacht tot hij
   uit de lijst bij Apparaten verdwijnt (of niet), en zet hem weer aan. Komt hij niet vanzelf
   terug, klik dan op "Verversen": binnen enkele seconden staat hij er weer en krijgt hij zijn
   eigen kleur.
2. Kijk in `engine.log` of er "OpenRGB sent no new device list" staat. Dan nam OpenRGB pakket 140
   niet aan van de watcher (die alleen `SetClientName` stuurt en geen protocolversie afspreekt),
   en verbond de engine opnieuw; noteer de versie van OpenRGB in `docs/hardware.md`.
3. Klik op "Verversen" terwijl de OpenRGB-service gestopt is: de melding "OpenRGB is niet
   bereikbaar" verschijnt. Start de service weer: zodra de engine verbonden is, verdwijnt de
   melding.
4. Kijk bij een echte rescan of de lijst bij Apparaten even leeg wordt of maar een deel toont.
   De engine antwoordt na de eerste nieuwe lijst van OpenRGB, en OpenRGB vult zijn lijst mogelijk
   stapsgewijs, dus de knop kan al "Verversen" zeggen voordat alle apparaten terug zijn. Noteer
   wat je ziet in `docs/hardware.md`.
5. Start G HUB en Gigabyte Control Center (of andere fabrikantsoftware) en kies "Verversen".
   In `engine.log` mag nu geen "Lost the connection to OpenRGB" meer staan zolang OpenRGB draait;
   duurt het zoeken langer dan 5 s, dan staat er "OpenRGB has sent no device list after 5 s; it
   may still be searching…". Noteer hoe lang het duurde (de tijd tussen "Other RGB software
   checked" en de volgende "Connected"-statusregel of het einde van "Zoeken…") en welke
   apparaten terugkwamen. Staat er "OpenRGB sent no device list within 30 s", kijk dan of de app
   de melding "OpenRGB heeft gezocht, maar gaf zijn apparaten niet op tijd door." geeft met de
   namen van G HUB en Control Center, en of de apparaten daarna vanzelf terugkomen.
6. Sluit G HUB en Control Center af en kies weer "Verversen": komen alle apparaten terug, ook de
   headset? Zo niet, herstart OpenRGB ("Herstarten" in het tray-menu) en kijk opnieuw. Noteer in
   `docs/hardware.md` of de headset met G HUB open wegblijft en zonder G HUB terugkomt.
7. Stop de OpenRGB-service terwijl "Zoeken…" nog loopt (met G HUB open, zodat het zoeken lang
   duurt): binnen een paar seconden "Lost the connection to OpenRGB" in `engine.log`, niet pas
   na 30 s.
8. Ga bij een "Verversen" met G HUB en Control Center open in `engine.log` na hoeveel seconden de
   lijst kwam: van "OpenRGB has sent no device list after 5 s" tot de volgende regel over de
   apparaten, of tot "OpenRGB sent no device list within 30 s". Was dat steeds ~30 s, dan hing
   de leesactie waarschijnlijk (OpenRGB antwoordde niet voor een apparaat dat bij het zoeken
   verdween) en zocht OpenRGB niet alleen langer. Noteer het in `docs/hardware.md`; zie ook het
   idee over een nieuwe `DeviceListUpdated` na 5 s in `docs/ideas.md`.

### Fans, case-LED en ARGB-strips

1. Stel bij een ARGB-header of -kanaal het aantal LED's in met + of de schuif en controleer
   dat de hele strip (en niet meer) oplicht, en pas na het loslaten verandert. Herstart OpenRGB
   (of de pc) en kijk of de strip na het verbinden weer de goede lengte heeft, zonder te
   blijven knipperen of herladen.
2. Geef de zones van een controller met meer kanalen elk eigen kleuren (per LED), herstart
   OpenRGB en kijk of elke zone zijn eigen kleuren terugkrijgt.
3. Klik bij een fan met meer ringen op de naam van een ring en geef alleen die ring een kleur.
4. Geef LED 1 van een fan-ring een kleur en kijk waar die op de echte fan zit en welke kant
   LED 2 op gaat.
5. Pas met OpenRGB verbonden bij `zoneLengths` in `%AppData%\BuurmansRgb\settings.json` de
   lengte van een ARGB-kanaal aan en sla op: binnen een seconde heeft de strip de nieuwe lengte
   (ook in de app), zonder te blijven knipperen of herladen. Zet de oude lengte terug en sla
   weer op.
6. Noteer welke controller het is, hoeveel LED's er per kanaal zitten, of het type klopt, waar
   LED 1 van een ring zit en of OpenRGB de lengte na een herstart vergat.

### LED's tellen

1. Kies bij Kleur het moederbord en klik naast een ARGB-header met een fan of strip op
   "Tellen": de header hoort naar zijn grootste aantal LED's te gaan (OpenRGB herlaadt dan even)
   en elke seconde één LED meer aan te zetten, de nieuwste groen, de rest van het moederbord
   met zijn eigen effect. Kijk of het tellen na dat herladen doorgaat en niet opnieuw begint.
2. Kies Pauze zodra de groene LED niet meer aangaat, ga met − terug tot de laatste LED van de
   fan of strip groen is en kies "Dit is de laatste": de hele fan of strip, en niet meer, hoort
   te branden. Herstart OpenRGB en kijk of de lengte blijft.
3. Tel nog eens en kies "Stoppen", sluit de app, vergrendel Windows en kies Verversen tijdens het
   tellen: elke keer hoort de header zijn oude lengte terug te krijgen. Probeer ook 5 per seconde.

### settings.json met de hand

1. Open `%AppData%\BuurmansRgb\settings.json` in Kladblok terwijl de engine en de app met
   OpenRGB verbonden draaien. Zet `color` op `"#FF0000"` en `framesPerSecond` op 10 en sla op:
   binnen een seconde zijn de echte apparaten rood en staat "Vloeiendheid" op 10. Het bestand
   blijft zoals je het schreef.
2. Doe hetzelfde in VS Code (dat slaat anders op dan Kladblok), met bijv. `"brightness": 0.3`
   en een effect, en sla twee keer kort na elkaar op: de apparaten volgen de laatste keer, en VS
   Code meldt niet dat het bestand van buitenaf veranderde.
3. Wijzig in de app een kleur en sla binnen een seconde in de editor een andere op: de kleur
   uit het bestand blijft staan, op de apparaten en in de app.

### Toetsenbord, muis en headset

1. Kies bij Kleur het toetsenbord (of klap bij "Hele huis" zijn kaart open), klik in het
   voorbeeld op bijv. Esc, W, A, S, D en de spatiebalk, geef ze een kleur en
   controleer dat precies die toetsen oplichten. Kijk of de tooltip de goede naam geeft en of
   de brede toetsen niet over een andere toets heen lopen.
2. Loop met Tab en de pijltjes door de toetsen van het echte toetsenbord in het voorbeeld en
   kijk of ↑ en ↓ naar de toets erboven en eronder gaan, ook bij de spatiebalk, Enter en het
   numerieke blok. Kies een toets met Spatie en een reeks met Shift+→, geef ze een kleur en
   controleer dat precies die toetsen oplichten.
3. Geef bij de muis één zone een eigen kleur en controleer dat alleen die zone verandert.
4. Kies "Regenboog" en zet bij de muis (bijv. de Logitech G502 met "Primary Zone" en "Logo
   Zone" van één LED) "Zones gelijk" aan: beide LED's hebben op de muis zelf steeds dezelfde
   kleur, ook na een herstart van de engine. Zet hem uit: ze lopen weer uit elkaar. Klik bij een
   van de zones op "Knipperen": alleen die zone knippert. Doe hetzelfde bij een fan met meer
   ringen of een videokaart met een lichtbalk en een logo, en kijk of het uitrekken er goed
   uitziet.
5. Kies "Regenboog" bij het toetsenbord en sleep "Richting" naar 0°, 90° en 45°: de kleuren lopen
   op het toetsenbord zelf van links naar rechts, van boven naar beneden en schuin, net als in het
   voorbeeld, ook over de spatiebalk en het numerieke blok. Doe hetzelfde bij een fan: noteer in
   `docs/hardware.md` waar LED 1 echt zit en welke kant de fan op telt (het voorbeeld neemt
   bovenaan en met de klok mee aan), want daarvan hangt af welke hoek "van boven naar beneden" is.
6. Staat de headset niet in OpenRGB, noteer dan het model.
7. Geef een muis of toetsenbord zonder serienummer (in OpenRGB is "Serial" bij het apparaat dan
   leeg) een eigen kleur en een paar per-LED-kleuren, steek het in een andere USB-poort en klik zo
   nodig op "Verversen": houdt het zijn instellingen? Het id in `settings.json`
   (`openrgb-<naam>-<code>`) komt uit de naam, de locatie en het serienummer
   (`OpenRgbDeviceMapper.CreateId`), en de locatie is bij een USB-apparaat het HID-pad dat OpenRGB
   van Windows krijgt. Zonder serienummer zet Windows in dat pad een nummer dat van de hub en de
   poort afhangt, dus in een andere poort is het waarschijnlijk een nieuw apparaat met de kleur van
   "Hele huis", terwijl de oude instellingen onder het oude id blijven staan (zie het idee over
   opruimen bij "Zones en zonelengtes"); met een serienummer hoort het id gelijk te blijven. Neem
   als controle ook een apparaat mét serienummer mee en noteer beide uitkomsten in
   `docs/hardware.md`: welke apparaten hun instellingen verliezen en welke ze houden (testpanel
   1-11-2026, Mo).

### Knipperen en plek

1. Open elk apparaat en kijk of precies dat apparaat knippert en daarna zijn eigen kleur
   terugkrijgt, ook bij een bewegend effect.
2. Pauzeer de effecten in het tray-menu en open een apparaat: er hoort niets te knipperen.
3. Kijk of de RAM-sticks (en eventueel twee dezelfde videokaarten) een verschillend adres of
   een verschillende bus tonen, en zoek met "Knipperen" bij het apparaat uit welke welke is. Noteer wat
   OpenRGB als locatie geeft (tooltip).
4. Zet bij een ARGB-header met 0 LED's het aantal LED's en controleer met "Knipperen" bij het apparaat dat
   de hele fan of strip oplicht.
5. Klik bij het moederbord (of een hub met meer kanalen) naast elke zone op "Knipperen": alleen
   de fan of strip op die header hoort te knipperen, de rest van het apparaat houdt zijn kleur
   of effect, en daarna krijgt de zone zijn eigen kleur terug. Noteer welke header welke fan of
   strip is. Kijk ook bij een zone van één LED (een 12V-header): die knippert als geheel.
6. Verander de lengte van een header terwijl hij knippert: het knipperen stopt en het apparaat
   krijgt zijn eigen kleuren terug; met "Knipperen" daarna knippert de nieuwe lengte. Klik ook
   meteen na + of − op "Knipperen": de app stuurt dan eerst de nieuwe lengte. Kijk of de nieuwe
   lengte knippert, of dat het knipperen kort is doordat OpenRGB zijn apparaten herlaadt.
7. Zet Verteller aan (Ctrl+Win+Enter) en ga met Tab langs de knoppen per zone van een
   moederbord met zones als `ARGB_V2_1` en `LED_C` (zoals de Gigabyte B850 AORUS ELITE WIFI7):
   Verteller hoort "Zone ARGB_V2_1 van … laten knipperen", "LED's van zone ARGB_V2_1 van …
   tellen" en "Aantal LED's van … – ARGB_V2_1 verlagen" en "verhogen" te zeggen, met de `_`
   ("ARGB liggend streepje V2…", afhankelijk van de interpunctie-instelling van Verteller), niet
   "ARGBV2_1" of "LEDC". Doe hetzelfde met Knipperen bij het apparaat, Toepassen, "Alles
   selecteren" bij een apparaat met één zone, en tijdens Tellen met de teller.

### Aan en uit

1. Zet een apparaat uit en weer aan, en alles uit en aan; kijk of de apparaten echt zwart worden en
   daarna hun eigen kleur en effect terugkrijgen.
2. Zet alles uit, herstart de engine en kijk of ze uit blijven. Kijk of een apparaat zonder
   "Direct"-modus ook uit gaat.
3. Sluit de instellingen-app, klik in een ander programma (bijv. de browser of een spel in
   venstermodus) en druk Ctrl+Alt+Shift+U en daarna Ctrl+Alt+Shift+A: alle apparaten gaan uit en
   weer aan, zoals met "Alles uit" en "Alles aan" in het tray-menu. Kijk of de toetsen in het
   menu naast die items staan. Probeer het ook in een spel op volledig scherm.
4. Zet bij Instellingen "Sneltoetsen voor alles aan en uit" uit: de toetsen doen niets meer en
   het programma met de focus krijgt ze weer. Herstart de engine: ze blijven uit. Zet ze weer
   aan zonder herstart: ze werken meteen.
5. Gebruikt een andere app (bijv. een overlay of macro-tool) een van de toetsen, start dan de
   engine: het icoon meldt welke toets niet werkt en `engine.log` noemt hem; de andere toets
   werkt. Noteer welke app het was.
6. Zet een apparaat uit, kies het bij Kleur en zet er een andere kleur op: het gaat aan, meteen in
   de nieuwe kleur, zonder eerst even de oude te tonen. Doe hetzelfde met één LED in het
   voorbeeld.

### Kleurenloop en kleuren van een effect

1. Kies bij Kleur een apparaat met de Kleurenloop, klik op een kleur van de loop en sleep een
   schuif heen en weer: het echte apparaat loopt vloeiend mee, zonder achter te blijven of na het
   loslaten nog na te ijlen, en eindigt in de kleur waar je losliet. Doe hetzelfde met een reeks
   LED's van een ARGB-strip of fan. Zet het apparaat eerst uit: het gaat aan zodra je schuift, en
   knippert of flikkert daarbij niet.
2. Geef een fan Komeet met drie kleuren en een strip Scanner met twee: de komeet wisselt van
   kleur waar de ronde begint, de scanner aan het eind, zonder flits. Zet Vuur op blauw
   (donkerblauw, blauw, lichtblauw, wit) en op één kleur, en kijk of de donkerste kleur op de
   echte LED's nog zichtbaar gloeit en niet uit lijkt. Fonkelen met een paar kleuren op een
   toetsenbord: elke fonkeling houdt zijn kleur.
3. Geef een strip of fan een kleurenloop van twaalf kleuren, verdeeld en daarna alle LED's
   tegelijk: hij loopt vloeiend door alle twaalf, ook op een korte zone van minder LED's dan
   kleuren. Doe hetzelfde met Komeet en Vuur van twaalf kleuren.

### Laag boven het effect

1. Kies bij een toetsenbord het effect "Regenboog". Klik in zijn kaart op de toets W, kies onder
   "Waar komt de kleur?" **Als laag boven het effect** en daarna rood; doe hetzelfde met A, S en D.
   Op het toetsenbord zelf horen W, A, S en D rood te blijven terwijl de regenboog eromheen loopt,
   zonder flikkeren, ook bij 60 fps (Vloeiendheid op Instellingen). Komt de rode toets op de
   plek van de toets in het voorbeeld? (OpenRGB geeft de volgorde van de LED's; bij een ander
   model kan die anders zijn.)
2. Kies een ander effect (Golf, Vuur): WASD blijft rood. Zet de helderheid laag: de rode toetsen
   dimmen mee.
3. Doe hetzelfde bij een ander apparaattype, zoals een fan of een ARGB-strip: een paar LED's een
   vaste kleur boven Regenboog.
4. Kies "Alles uit" (tray-menu of Ctrl+Alt+Shift+U): ook de laag gaat uit; "Alles aan" brengt hem
   terug. Laat het toetsenbord knipperen (Knipperen): het knippert helemaal, daarna is de laag
   terug.
5. Bewaar de verlichting als scène ("Bewaar als scène"), haal de laag weg (Ctrl+A in de kaart en
   **Laag weghalen**) en zet de scène weer aan: de laag komt terug, met een zachte overgang als
   "Overgang naar een scène" niet op Direct staat.
6. Zet de pc in slaapstand en maak hem wakker: na 10 seconden horen effect en laag terug te zijn.

### Losse LED's en letters op de toetsen

1. Klap bij Kleur het echte toetsenbord open en klik op W; Ctrl+klik daarna op A, S en D en kies
   rood: alleen W, A, S en D lichten rood op, de toetsen ertussen houden hun kleur. Ctrl+klik nog
   eens op S: S is niet meer gekozen. Kies dan, met W, A en D nog gekozen, een scène uit het
   systeemvak en meng daarna groen: alleen W, A en D worden groen, de toetsen ertussen houden de
   kleur van de scène. Doe hetzelfde met Als laag boven het effect en Regenboog.
2. Doe hetzelfde alleen met het toetsenbord: ga met Tab naar de toetsen, loop met Ctrl+→ en
   Ctrl+↓ (de keuze blijft staan) en zet toetsen erbij of eruit met Ctrl+Spatie.
3. Kijk of de letters in het voorbeeld kloppen met de toetsen van het echte toetsenbord (ook bij
   een niet-Amerikaanse indeling: OpenRGB geeft Amerikaanse namen, dus op een AZERTY- of
   Duits toetsenbord kan het voorbeeld `Q` zeggen waar de toets `A` is; noteer het in
   `docs/hardware.md`), en of de letters leesbaar blijven terwijl Regenboog eroverheen loopt.
4. Zet Verteller aan (Ctrl+Win+Enter) en ga met Tab naar de toetsen: Verteller noemt de toets
   ("W (LED 40)"), zijn kleur en of hij geselecteerd is; na Ctrl+Spatie zegt hij "geselecteerd"
   of "niet geselecteerd". Doe hetzelfde met NVDA.
5. Zet een contrastthema van Windows aan (Instellingen > Toegankelijkheid > Contrastthema's,
   bijv. Woestijn en Nachtelijke hemel): de letters hebben de tekstkleur van het thema met een rand
   in de vensterkleur en zijn op elke toetskleur leesbaar. Zet het thema daarna terug.
6. Zet de tekstgrootte van Windows op 200 % (Instellingen > Toegankelijkheid > Tekengrootte):
   het toetsenbord is breder en past zonder horizontale schuifbalk, ook in het kleinste venster;
   lange woorden vallen weg, letters en cijfers blijven. Zet de tekstgrootte daarna terug.
7. Kies met Ctrl+klik veel losse toetsen (bijv. elke tweede toets van de bovenste rij) en sleep
   met veel losse toetsen de schuif Rood heen en weer: let op haperen of stukken die na elkaar
   oplichten. Elk aaneengesloten stuk is een eigen aanroep met een eigen beeld van de engine;
   zie je het, noteer dan hoeveel stukken het waren.

### Eigen effecten

1. Maak een zwaailicht (rood en blauw, 0,3 s blijven staan, 0 s overlopen) en zet het op het
   moederbord, de GPU en een fan: de wissels zijn scherp en lopen op de apparaten gelijk, zonder
   flikkering of een tussenkleur.
2. Maak een effect met lang overlopen (bijv. oranje en donkerblauw, elk 1 s blijven staan en 5 s
   overlopen): het overlopen is op de echte LED's vloeiend, ook bij lage helderheid, zonder
   zichtbare stapjes.
3. Kleur bij Per LED het toetsenbord in een verloop, neem het over in een stap en zet het effect
   op "Hele huis": op het toetsenbord staat het patroon zoals je het kleurde, op een fan en een
   ARGB-strip uitgerekt over hun LED's.
4. Sleep de schuif "Overlopen" heen en weer terwijl het effect op een echt apparaat staat: het
   apparaat loopt mee zonder te haperen, en de engine blijft onder 1 % van één kern.

### Herstarten

Op een pc met OpenRGB als service en PawnIO (zoals de installer ze zet):

1. De driver van PawnIO heet `PawnIO` ("PawnIO Service") en start handmatig (`DEMAND_START`);
   dat is op de pc thuis nagekeken (24-11-2026, zie "Starttype" in `docs/installatie.md` en
   `docs/hardware.md`). Op een andere pc of met een nieuwere PawnIO: kijk met
   `sc query type= driver | findstr /i pawn` en `sc qc PawnIO` in een opdrachtprompt. Wijkt de
   naam of het starttype af, pas dan `ServiceRestarter.PawnIoService`, deze tekst en
   `docs/installatie.md` aan; `sc qc OpenRGB` en `netstat -ano | findstr :6742` bevestigen daar
   automatisch starten, LocalSystem en `127.0.0.1:6742`.
2. Kies "Herstarten" in het tray-menu en keur de UAC-vraag goed. De tooltip zegt
   "buurmansRgb – herstarten…", het icoon verdwijnt even en komt terug, en de melding zegt
   "buurmansRgb is herstart.", "OpenRGB is herstart." en "PawnIO is herstart.". Controleer met
   `netstat -ano | findstr 6742` dat OpenRGB weer luistert op `127.0.0.1:6742`, en dat de
   apparaten bij Apparaten terugkomen en hun kleur krijgen.
3. Doe het nog een keer met de instellingen-app open: die gaat dicht en weer open en verbindt
   met de nieuwe engine.
4. Kies "Herstarten" en weiger de UAC-vraag: alleen buurmansRgb herstart, met de melding dat
   OpenRGB en PawnIO niet herstart zijn; OpenRGB blijft verbonden.
5. Start FanControl of LibreHardwareMonitor (die PawnIO gebruiken) en kies "Herstarten": PawnIO
   wordt overgeslagen met een melding, OpenRGB herstart wel. Noteer in `docs/hardware.md` wat er
   gebeurde, ook of PawnIO daarna nog werkt als je dat programma sluit.
6. Stop de OpenRGB-service en klik in de instellingen-app op "Herstarten" naast de status
   rechtsboven op Apparaten (en een keer bij Instellingen): onderaan staat "buurmansRgb herstart:
   de app gaat zo dicht en komt vanzelf terug.", Windows vraagt om toestemming (UAC), de app
   gaat dicht en komt terug bij de nieuwe engine, de apparaten komen terug met hun kleur en de
   knop is weg. Weiger de UAC-vraag een keer: alleen buurmansRgb herstart, de app komt terug,
   OpenRGB staat nog uit en "Herstarten" staat er weer.

Zonder OpenRGB en PawnIO (zoals op een ontwikkel-pc) vraagt "Herstarten" geen UAC en herstart
het alleen buurmansRgb, met "OpenRGB staat niet als service op deze pc." en "PawnIO is niet
gevonden.".

### Scènes

1. Maak scènes "Werk", "Nacht" en "Gamen" en wissel via het tray-menu en met een klik op hun
   kaart; kijk of alle apparaten meegaan.
2. Geef "Nacht" een tijd een paar minuten verder en wacht. Zet daarna een tijd, laat de pc
   erover heen slapen en kijk dat de scène na het ontwaken niet alsnog komt ("Gemiste tijden
   inhalen" uit, zoals standaard).
3. Geef "Gamen" de naam van je spel, start het spel en sluit het weer: de verlichting van
   daarvoor hoort terug te komen. Verander tijdens het spel iets en kijk dat dat blijft.
4. Start een spel dat als administrator draait of anti-cheat heeft, en kijk of de engine het
   ziet.
5. Sluit de engine af (tray, "Afsluiten") terwijl het spel draait: de verlichting van daarvoor
   hoort terug te komen. Start de engine weer: de scène van het spel komt terug, en na het
   sluiten van het spel weer de verlichting van daarvoor.
6. Zet bij Instellingen "Gemiste tijden inhalen" aan, geef "Nacht" een tijd een paar minuten
   verder en laat de pc erover heen slapen: zo'n 2 seconden na het ontwaken hoort "Nacht" aan te
   gaan, ook op apparaten die na de slaap hun eigen effect tonen. Slaap daarna kort zonder dat er
   een tijd voorbij komt: de verlichting blijft zoals hij was, ook als je vlak daarvoor de klok
   van Windows over een tijd heen zette. Sluit de engine af, laat een tijd voorbijgaan en start
   hem weer: de scène van die tijd gaat aan; met het spel van stap 3 open alleen die van het
   spel, en de scène van de tijd pas als je het spel sluit.
7. Geef "Werk" twee tijden een paar minuten na elkaar, de tweede alleen op vandaag, en zet
   tussendoor een andere kleur: bij beide tijden hoort "Werk" aan te gaan. Een `profiles.json`
   van vóór de meer tijden per scène (met alleen `loadAt` en `loadOn`) werkt zonder iets te
   doen.
8. Geef "Film" een programma dat je open laat staan (bijv. `vlc.exe` of `notepad.exe`) met het
   vinkje "Alleen als het op de voorgrond staat", en "Gamen" je spel zonder vinkje. Klik op het
   programma en wissel met Alt+Tab weg en terug: de scène hoort meteen aan te gaan en de
   verlichting van daarvoor meteen terug te komen. Kijk dat de taakbalk, het Alt+Tab-venster
   zelf, het startmenu (Windows-toets, dan Esc), het overloopvak van het systeemvak (het pijltje
   naast de klok) en het tray-menu van BuurmansRgb de scène laten staan. Geef een tweede
   programma ook het vinkje en wissel tussen de twee: de apparaten horen rechtstreeks van de ene
   scène naar de andere te gaan, zonder flits van de verlichting van daarvoor. Start het spel
   terwijl "Film" vooraan staat, wissel naar het spel en weer terug. Vergrendel met Win+L
   terwijl "Film" vooraan staat: de scène blijft; ontgrendel en wissel weg. Sluit het programma
   terwijl het vooraan staat, wacht een paar seconden en open het weer via het startmenu of de
   taakbalk: de scène hoort weer aan te gaan. Een spel in volledig scherm (exclusive fullscreen)
   en een programma dat als administrator draait, horen ook te tellen.
9. Open een paar programma's (Outlook, een spel, Kladblok, de Instellingen van Windows) en klap
   bij een scène "Kies uit wat nu draait" open: elk programma staat er met een naam die je
   herkent en de exe-naam erachter ("Microsoft Outlook (olk.exe)"), op alfabet, zonder
   `TextInputHost.exe` en `ApplicationFrameHost.exe`, en de lijst klapt zonder haperen open, ook
   de eerste keer niet leeg. Markeer met de pijltjes een item terwijl hij open is: draait er
   niets nieuws, dan blijft dat gemarkeerd en meldt Verteller geen nieuwe lijst. Kies er een: in
   het veld komt alleen de exe-naam. Een programma dat als administrator draait
   hoort er ook bij te staan, met zijn naam of anders zijn venstertitel. Met Verteller (Ctrl+
   Windows-toets+Enter) hoort elk item als "Microsoft Outlook (olk.exe)" voorgelezen te worden.
10. Van buitenaf (`scene-commandline`), met je eigen engine, in PowerShell in de map van de
    engine: `.\BuurmansRgb.Engine.exe --scene "gamen" | Out-Null; $LASTEXITCODE` hoort "Gamen"
    aan te zetten en `0` te geven (`| Out-Null` laat PowerShell op het einde wachten, anders is
    `$LASTEXITCODE` leeg). `--all-off` en `--all-on` horen alles uit en aan te zetten, zoals het
    tray-menu; `--scene "Bestaat niet"` geeft `2`, verandert niets en zet "Command line: there
    is no scene 'Bestaat niet'." in `engine.log`. Sluit de engine af en start hem met
    `--scene "Nacht"`: het tray-icoon komt en "Nacht" gaat aan zodra de opgeslagen verlichting
    staat; met een onbekende scène start hij niet (`2`, met de regel in het log). Probeer
    dezelfde knoppen met een Stream Deck en, als je het gebruikt, Home Assistant (zie
    "Van buitenaf bedienen" in `handleiding.md`).
11. Uit om en Aan om (`uit-om`), met je eigen engine: zet op Apparaten "Uit om" twee minuten
    verder en "Aan om" twee minuten daarna, met een regenboog aan. Alle echte apparaten horen uit
    te gaan en daarna met de regenboog terug te komen, ook apparaten die na het uitgaan hun eigen
    effect tonen. Zet ook eens alles uit met het tray-menu vóór "Aan om": dan gaat alles aan met
    de kleur van daarvoor. Zet daarna "Uit om" en "Aan om" weer uit.
12. Scènes delen (`scene-delen`), met je eigen engine en echte apparaten: kies een scène met een
    eigen effect en een paar apparaten met een eigen kleur, kies "Code kopiëren" en plak de code
    in Kladblok: één regel die met `brgb1:` begint. Kopieer hem weer en kies "Code plakken": er
    komt "<naam> (2)" bij met dezelfde verlichting op dezelfde apparaten. Doe hetzelfde met
    "Exporteren…" en "Importeren…", en met een eigen effect op Kleur. Probeer het als het kan op
    een tweede pc met andere apparaten: wat hetzelfde type en dezelfde naam heeft, hoort mee te
    doen, en de melding noemt wat niet paste. Met Verteller horen de knoppen en de melding
    voorgelezen te worden.
13. Overgang naar een scène (`scene-overgang`), met je eigen engine en echte apparaten: wissel
    met de standaard "Normaal (0,5 seconde)" tussen "Rustig wit" en "Regenboog" (tray-menu en
    kaart): de kleuren horen in een halve seconde zacht over te lopen, op alle apparaten tegelijk
    en zonder schokken of flitsen. Kies "Langzaam (2 seconden)" en wissel halverwege een overgang
    nog eens: de nieuwe overgang hoort te beginnen bij de kleuren van dat moment, zonder sprong.
    Doe "Alles uit" en "Alles aan" (tray-menu, Ctrl+Alt+Shift+U en A, **Hele huis** op Apparaten,
    `--all-off`): ook zacht. Zet één apparaat op "Regenboog" en kies een scène van alleen een
    ander apparaat: de regenboog hoort gewoon door te lopen, zonder even stil te staan of dof te
    worden. Kies "Direct": alles wisselt meteen, zoals vroeger. Let op apparaten
    die traag of in stappen bijwerken (het geheugen, een toetsenbord over USB): bij een te lage
    vloeiendheid of een trage verbinding kan een overgang haperen; noteer welk apparaat. Met
    "Langzaam": zet tijdens een overgang de pc in slaapstand, vergrendel met Win+L, zet het scherm
    uit, kies "Pauzeren" in het tray-menu, sluit de engine af en stop de OpenRGB-service (of de
    SDK-server): elk hoort meteen te gebeuren, zonder op de overgang te wachten, en de apparaten
    horen niet halverwege te blijven staan. Kijk in Taakbeheer dat de engine na een overgang met
    "Rustig wit" (statisch) weer op ~0 % CPU staat.

### Pauzeren

Stappen 1–9 gaan uit van "Laten branden" bij "Als de pc slaapt of vergrendeld is" (bovenaan
Instellingen); een nieuwe installatie begint met "Uitzetten", kies dus eerst "Laten branden".

0. Begin met een map zonder `settings.json` (een eigen `APPDATA`, niet je eigen instellingen):
   bij Instellingen staat "Uitzetten" en in `settings.json` `"pausedLights": "off"`. Zet een
   `settings.json` zonder `pausedLights` neer en start de engine opnieuw: er staat "Laten
   branden".
1. Kies "Regenboog" en vergrendel Windows (Windows-toets+L): de apparaten blijven op één frame
   staan. Ontgrendel: de regenboog loopt weer. Kijk in Taakbeheer (Details, kolom CPU-tijd)
   dat de CPU-tijd van `BuurmansRgb.Engine.exe` tijdens het vergrendelen niet oploopt.
2. Pauzeer in het tray-menu, vergrendel en ontgrendel: de effecten blijven gepauzeerd en het
   vinkje blijft staan. Hervat in de app: het vinkje verdwijnt.
3. Zet de pc in slaapstand en maak hem wakker: op het vergrendelscherm horen de kleuren binnen
   10 seconden terug te zijn (stilstaand), na het ontgrendelen loopt de animatie weer.
4. Wissel van gebruiker en kom terug, of verbind met Extern bureaublad en verbreek: de animatie
   stopt en loopt daarna weer.
5. Zet bij Instellingen "Pauzeren bij vergrendelen, slaapstand en scherm uit" uit en vergrendel:
   de regenboog loopt door.
6. Laat die schakelaar uit en geef een scène het programma `timeout.exe`. Typ in een terminal
   `timeout /t 30`: de scène gaat aan. Vergrendel meteen en wacht tot de 30 seconden om zijn: de
   scène blijft staan. Ontgrendel: meteen daarna komt de verlichting van daarvoor terug.
7. Zet de schakelaar weer aan, kies "Regenboog" en zet bij Windows Instellingen, Systeem,
   Energiebeheer de time-out van het scherm op 1 minuut, zonder vergrendelen na het uitgaan
   (bij Accounts, Aanmeldingsopties: "Nooit" voor opnieuw aanmelden). Wacht zonder muis of
   toetsenbord tot het scherm uitgaat: de apparaten blijven op één frame staan en de CPU-tijd
   loopt niet op. Beweeg de muis: de regenboog loopt meteen weer, zonder ontgrendelen. Het
   dimmen vlak voor het uitgaan (op een laptop) pauzeert niet.
8. Vergrendel met Windows-toets+L en wacht tot het scherm op het vergrendelscherm uitgaat.
   Beweeg de muis: de regenboog blijft stilstaan tot je ontgrendelt. Laat daarna het scherm
   uitgaan en de pc in slaapstand gaan (of zet hem erin), en maak hem wakker: na het
   ontgrendelen loopt de regenboog weer.
9. Geef een scène het programma `timeout.exe` (zoals bij 6) en typ `timeout /t 120`; laat het
   scherm uitgaan zonder vergrendelen. Na de 120 seconden komt de verlichting van daarvoor
   terug terwijl het scherm nog uit is: bij alleen scherm uit kijkt de engine wel naar
   programma's.
10. Kies bij Instellingen "Als de pc slaapt of vergrendeld is" "Uitzetten" en "Regenboog", en vergrendel: alle
    apparaten gaan uit. Ontgrendel: de regenboog loopt weer op alle apparaten. Doe hetzelfde met
    "Dimmen": de apparaten houden het laatste beeld op ongeveer een vijfde van de helderheid.
11. Laat "Uitzetten" staan, zet de pc in slaapstand en kijk of apparaten die stroom houden (bijv. van een
    voeding met standby-stroom of een USB-controller) uitgaan vóórdat de pc slaapt. Maak hem
    wakker: op het vergrendelscherm blijven de apparaten uit, ook na de 10 seconden van het
    herstellen; na het ontgrendelen komen de kleuren en de regenboog terug, ook op apparaten die
    na de slaap hun eigen effect lieten zien.
12. Laat het scherm uitgaan zonder vergrendelen (zoals bij 7): de apparaten gaan uit; beweeg de
    muis: de regenboog komt meteen terug.
13. Pauzeer in het tray-menu en vergrendel: de apparaten blijven zoals ze waren. Ontgrendel en
    hervat: de regenboog loopt weer.
14. Wissel met "Uitzetten" van gebruiker naar iemand met een eigen engine: de apparaten krijgen na het
    wisselen de kleuren van de tweede gebruiker en niet het zwart van de eerste.
15. Kies "Regenboog" en "Laten branden", en zet bij Windows een schermbeveiliging aan
    (Instellingen, Persoonlijke instellingen, Vergrendelingsscherm, Schermbeveiliging), bijv.
    "Linten", met een wachttijd van 1 minuut en zonder het vinkje voor het aanmeldingsscherm bij
    hervatten. Zet de time-out van het scherm langer dan dat. Wacht zonder muis of toetsenbord:
    zodra de schermbeveiliging begint, staan de apparaten op één frame stil en loopt de CPU-tijd
    niet op; in de instellingen-app (als die open was) staat de melding van de schermbeveiliging.
    Beweeg de muis: de regenboog loopt meteen weer, zonder ontgrendelen. Klik in hetzelfde
    venster op "Voorbeeld": de regenboog loopt door, ook na een seconde, en in het logboek van de
    engine staat de exe-naam (bijv. `Ribbons.scr`) met dat Windows geen schermbeveiliging meldt.
    Staat daar bij de echte schermbeveiliging dat Windows het "a second later" toch zegt, noteer
    dat dan. Zet daarna de schermbeveiliging terug zoals hij was.
16. Doe hetzelfde met het vinkje voor het aanmeldingsscherm bij hervatten aan: na de muisbeweging
    staat het vergrendelscherm en blijft de regenboog stil tot je ontgrendelt. Met "Dimmen" of
    "Uitzetten" bij "Als de pc slaapt of vergrendeld is" dimmen de apparaten of gaan ze uit zodra de
    schermbeveiliging begint, en blijven ze gedimd of uit als het vergrendelscherm komt, zonder
    tussendoor even fel te worden; pas na het ontgrendelen loopt de regenboog weer.
17. Geef een scène het programma van een venster dat je open laat (bijv. `notepad.exe`) met het
    vinkje "Alleen op de voorgrond", zet Kladblok vooraan en wacht op de schermbeveiliging: de
    scène blijft staan (de schermbeveiliging telt niet als wegwisselen), ook na de muisbeweging.
    Met de schakelaar "Pauzeren bij vergrendelen, slaapstand en scherm uit" uit loopt de
    regenboog tijdens de schermbeveiliging door.
18. Verbind via Extern bureaublad met de pc (de monitor aan de pc is dan uit) en start de engine
    daar, met "Regenboog": de regenboog loopt, in de app staat geen melding over het scherm, en
    Knipperen en Tellen zijn niet grijs. In `engine.log` staat geen "Effects paused (screen
    off)." bij het starten. Wissel terug naar de pc zelf (`ConsoleConnect`) en weer naar Extern
    bureaublad: in het log staat bij elke wissel "asking Windows again whether it is off", en
    de regenboog loopt na de wissel.
19. Laat op de pc zelf het scherm uitgaan (zoals bij 7): de apparaten staan stil, zoals voorheen,
    en in `engine.log` staat "Effects paused (screen off)."; beweeg de muis: "Pause ended
    (screen off); effects run again.". Vergrendel en ontgrendel: "Effects paused (locked)." en
    "Pause ended (locked); effects run again."; pauzeer in het tray-menu: "Effects paused (tray
    menu).".
20. Start een spel in exclusive fullscreen: de regenboog loopt door en er komt geen pauze in het
    log.

### Andere RGB-software

1. Heb je SignalRGB, iCUE, Synapse, Armoury Crate, Mystic Light, Gigabyte Control Center, RGB
   Fusion of Logitech G HUB: start de engine terwijl het draait. Op Apparaten staat "… draait ook
   en kan je kleuren overschrijven.", en in `engine.log` "Other RGB software checked in … ms: …".
   Noteer in `docs/hardware.md` welke proces- en servicenamen je in **Taakbeheer → Details**
   ziet, vooral bij SignalRGB (alleen de service is officieel bekend), Synapse 4, Armoury Crate
   en RGB Fusion (helemaal onbekend; nu staat er alleen de gok `RGBFusion.exe`). Een naam die
   ontbreekt, hoort in `OtherRgbSoftwareList`.
2. Sluit het programma en zijn service, en kies "Verversen": de melding is weg. Start het weer,
   zet de pc in de slaapstand en maak hem wakker: na een paar seconden is de melding terug zonder
   iets te doen.
3. Open met de service OpenRGB aan het OpenRGB-venster (de snelkoppeling in het Startmenu) en
   kies "Verversen": "Er draait nog een OpenRGB naast de service…". Sluit het venster en kies
   weer "Verversen": weg. Stop de service, start OpenRGB zelf met `--server` en herstart de
   engine: geen melding, want dat OpenRGB is nu de server.
4. Kies "Niet meer melden", herstart de engine en de pc: de melding over dat programma komt niet
   terug. Haal het id uit `dismissedOtherRgbSoftware` in `settings.json`: hij is er meteen weer.
5. G HUB en Control Center (gezien op de pc thuis, `docs/hardware.md`): start G HUB en Gigabyte
   Control Center (dat als administrator draait) en kies "Verversen". Er staan twee meldingen:
   "Gigabyte Control Center / RGB Fusion draait ook…" en "Logitech G HUB draait ook…" (de tweede
   onder Details), en `engine.log` zegt "Other RGB software checked in … ms: Gigabyte Control
   Center / RGB Fusion, Logitech G HUB.". Sluit G HUB af via het icoon naast de klok (agent en
   tray weg; `lghub_updater` en `logi_lamparray_service` blijven) en kies "Verversen": alleen
   Control Center blijft. Sluit Control Center (kijk in **Taakbeheer → Details** dat `GCC.exe`
   weg is) en kies "Verversen": geen melding, en "…: none." in het log. Had je eerder bij een
   oudere versie RGB Fusion op Niet meer melden gezet (`rgbfusion` in `settings.json`), dan komt
   ook Control Center niet. Zie je bij het openen van het G HUB-venster een eigen proces naast
   de agent (`lghub.exe`?), noteer het in `docs/hardware.md`.

### WLED

Met de WLED's achter de monitoren (`docs/hardware.md`, "WLED"). Zet in de WLED zelf een eigen
effect aan, zodat je ziet wanneer hij teruggaat.

1. Kies op Apparaten "WLED toevoegen" en typ het IP-adres van de eerste WLED: hij staat onder
   "WLED" met zijn naam en LED-aantal, en het venster zegt "WLED-Bureau, 120 LED's – erbij
   gezet." Typ daarna zijn hostnaam (`<naam>.local`): "… stond er al.", en er blijft één kaart.
   Typ het adres van je router of van een pc: "Op dat adres antwoordt wel iets, maar het is geen
   WLED.", en een adres waar niets is: "Op dat adres antwoordt niets. …".
2. Kies Statisch, een kleur, de helderheid en Aan/Uit op de kaart, en daarna Regenboog en
   Knipperen: de strip doet mee. Laat hem een paar minuten op één kleur staan: hij blijft die
   kleur en gaat niet terug naar zijn eigen effect. Heeft een strip meer dan 489 LED's, kijk dan
   of het einde van de strip ook meedoet.
3. Zet de WLED uit op zijn kaart en kies daarna "Alles uit" bovenin: de strip wordt zwart en
   blijft zwart, ook na een minuut.
4. Sluit de engine af via het tray-icoon: binnen een paar seconden speelt de WLED weer zijn eigen
   effect.
5. Haal de stekker van de WLED eruit: binnen ongeveer 2 min (de vraag van elke 2 min plus de 5 s
   die een vraag mag duren) staat er een grijze kaart "Niet bereikbaar"
   onder Apparaten, en bij "Hele huis" telt hij niet mee. Stop de stekker terug: binnen 30 s nadat
   de WLED weer op het netwerk is, is hij terug, zonder herstart. Zet de pc in slaapstand, haal de
   stekker eruit en maak de pc wakker: binnen ongeveer 40 s is de kaart grijs. Geef hem
   in de router een ander IP-adres en voeg dat adres toe: "… stond er al", en `wledDevices` in
   `settings.json` heeft het nieuwe adres en geen tweede regel.
6. Kies Weghalen op de kaart van een WLED, en op een grijze kaart: de kaart is weg en de regel
   in `wledDevices` ook. De WLED gaat na een paar seconden terug naar zijn eigen effect.
7. Voeg de tweede WLED toe en geef elk een andere kleur: elke strip krijgt zijn eigen kleur.
8. **Helderheid:** zet de helderheid in de WLED-app of de webpagina van de WLED op 50 % en in
   BuurmansRgb de kleur wit op 100 %. Is de strip vol (BuurmansRgb gaat boven de WLED-helderheid)
   of half (de WLED-helderheid geldt ook voor wat BuurmansRgb stuurt)? Noteer het in
   `docs/hardware.md` bij "WLED". Is hij half, dan hoort er in een volgende stap `bri` bij
   (`docs/bouwplan.md`, V13 en V17).
9. **Zoeken:** haal beide WLED's weg, kies "WLED toevoegen" en klik op Zoeken: binnen ongeveer 3 s
   staan ze allebei in de lijst. Voeg de eerste toe met Naam en de tweede met IP-adres, elk met één
   klik. Noteer in `docs/hardware.md` hoe lang Toevoegen met Naam duurt: de engine zoekt de naam twee
   keer op. Lukt het met Naam niet, dan zegt het venster "Op die naam antwoordt niets. Kies bij
   Bewaren met voor IP-adres …"; noteer dat ook en kies IP-adres. Klik nog eens op Zoeken: "Geen
   nieuwe WLED's gevonden. Wat antwoordde, stond er al." Vraagt Windows bij het zoeken iets over de
   firewall, noteer dan wat er staat; verwacht wordt dat er geen vraag komt.

### Scherm

Met twee WLED's achter twee monitoren, in SDR. Kies op Kleur per WLED de tegel **Scherm** en stel
eerst de indeling in, het liefst zonder de handleiding erbij (dat is het open criterium van deel 4):

- **Monitoren herkennen:** op elke monitor staat 4 seconden een groot nummer, linksonder en even
  groot ten opzichte van het scherm, ook als de monitoren een verschillende schaal hebben (bijv.
  100 % en 150 %). Het is het nummer voor de naam in de lijst. Typ intussen door in een ander
  programma: dat houdt de focus.
- **LED 1 laten oplichten:** de eerste LED is wit en de rest donker, daarna loopt er een LED langs de
  strip. Kies de hoek en de richting die je ziet. Sluit de app tijdens het lopen: de strip gaat toch
  vanzelf terug naar zijn kleuren.
- **LED's per kant:** zet ze goed tot er "Alle … LED's zijn ingedeeld." staat, en schuif met Diepte
  en Vloeiing: de strip verandert meteen mee. Start de engine opnieuw: de indeling staat er nog.

Loop daarna dit na:

1. Zet een rood venster op monitor 1 en een blauw op monitor 2, tegen een zijkant: elke strip
   kleurt alleen voor zijn eigen monitor, aan de kant van het venster.
2. Zet beide WLED's op dezelfde monitor: ze doen hetzelfde, en Taakbeheer toont één
   `BuurmansRgb.Capture`.
3. Speel een gewone video af: de strip gaat vloeiend mee en flikkert niet in donkere stukken.
4. Laat een UAC-vraag komen en annuleer hem, wissel de resolutie, start en stop een spel op volledig
   scherm, en zet een monitor uit en aan. De strip gaat telkens binnen een paar seconden vanzelf
   verder. Haal een monitor los: de strip wordt zwart en Kleur zegt "Monitor '…' niet gevonden".
5. Vergrendel de pc (Win+L): `BuurmansRgb.Capture` verdwijnt uit Taakbeheer, en na het ontgrendelen
   komt hij terug. Zet beide WLED's uit: hij verdwijnt ook.
6. Sluit de engine af in Taakbeheer (Taak beëindigen): `BuurmansRgb.Capture` verdwijnt mee.
7. Bewaar een scène met beide WLED's op Scherm, kies een andere scène en ga terug: beide strips
   volgen weer hun eigen monitor.
8. Speel een beschermde video af (bijv. Netflix) en noteer of de strip zwart wordt.
9. Draai de meting: kopieer de map `meting` van het proefprogramma en start `Start-meting.cmd`
   (uitleg in `LEESMIJ.txt`). De uitkomst bevestigt of verandert de keuze voor een eigen proces.
10. Meet het geheugen van de engine met beide WLED's op dezelfde monitor, 30 fps en de
    instellingen-app open: in Taakbeheer, tabblad Details, de kolom "Werkset (geheugen)" van
    `BuurmansRgb.Engine.exe`. Dat moet onder de 60 MB blijven; op de ontwikkel-pc was het 59,8 MB.

Volgt een strip zijn monitor niet, kijk dan in `engine.log` naar de regels met "capture process" en
"Monitor": of het proces startte, of er een eerste beeld kwam en welke fout Windows gaf.

## Mappen en documenten

- `src/` – de projecten; `tests/` – de tests, zonder hardware
- `installer/` – `build.ps1`, `BuurmansRgb.iss`, de Sandbox-test en `THIRD-PARTY-NOTICES.txt`
- `design/` – het ontwerppakket van de instellingen-app (`DESIGN.md`, icoon, referentieschermen)
- `docs/images/` – de schermafbeeldingen in `README.md`, gemaakt met de gesimuleerde apparaten
- [installatie.md](installatie.md) – installeren, bijwerken en verwijderen in het kort
- [handleiding.md](handleiding.md) – "Snel aan de slag" voor gewone gebruikers, de
  instellingen-app (met toegankelijkheid), het tray-icoon, de
  instellingenbestanden en per apparaattype
- [bouwplan.md](bouwplan.md) – architectuur, fasering, taken en uitbreidingen
- [openrgb-meeleveren.md](openrgb-meeleveren.md) – waarom de installer OpenRGB en PawnIO zo
  meelevert
- [hardware.md](hardware.md) – jouw hardware en wat werkt
- [ideas.md](ideas.md) – ideeën voor later
- [prompts.md](prompts.md) – kant-en-klare opdrachten voor agents
- `AGENTS.md` – werkafspraken voor agents
