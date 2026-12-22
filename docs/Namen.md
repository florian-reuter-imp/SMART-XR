# Namen

Wie Bezeichner, Texte und Kommentare in SMART-XR heissen, und warum nicht
alles in derselben Sprache steht.

## Die Regel

| Was | Sprache | Warum |
|---|---|---|
| Typen, Glieder, Methoden, Namensraeume, Assemblies, Ordner | **englisch** | Das liest, wer das Modul uebernimmt. Ein Aufruf `stand.Knopf(...)` ist fuer jemanden ohne Deutsch nicht ratbar. |
| Sichtbare Texte: Tafeln, Knopfbeschriftungen, Protokollzeilen | **deutsch** | Die Lehre ist deutsch. Eine Tafel „Werkzeug im Fussrahmen" ist Inhalt, kein Bezeichner. |
| Kommentare und Dokumentation | **deutsch, aber neutral** | Sie erklaeren Mechanik, nicht Projektgeschichte. Wer eine Entscheidung belegen will, belegt sie in `docs/`, nicht im Quelltext. |
| Testmethodennamen | **deutsch, Stufe 2** | Sie sind heute lesbare Verhaltenssaetze. Sie wandern mit, aber ohne Eile, weil sie keine Schnittstelle sind. |

Die Trennlinie ist nicht „Deutsch gegen Englisch", sondern **aufrufbar gegen
lesbar**. Was man tippt, heisst englisch. Was man liest, bleibt deutsch.

## Zwei Stufen

**Stufe 1, erledigt am 11.11.:** Typen und oeffentliche Glieder. Das ist, was
in der Autovervollstaendigung auftaucht und in einer Einbauanleitung steht.

**Stufe 2, offen:** Parameternamen, Rumpfvariablen, private Methoden,
Testmethodennamen, Dateinamen der Tests. Diese Namen sieht nur, wer die Datei
oeffnet. Sie wandern, wenn die Datei aus anderem Grund angefasst wird.

Dass eine Signatur dazwischen zweisprachig aussieht
(`NewStation(string titel, string erklaerung, ...)`), ist gewollt und
voruebergehend. Der Schnitt liegt dort, weil Stufe 1 die Schnittstelle
aendert und der Uebersetzer jeden Fehler meldet, waehrend Stufe 2 nur
Rumpfnamen beruehrt und deshalb warten kann.

## Zwei Fallen beim Umbenennen

**Dateiname und Metadatei wandern als Paar.** Unity haengt Prefabs und Szenen
an die GUID in der `.cs.meta`, nicht an den Dateinamen. Wer eine Datei
umbenennt und die Metadatei liegen laesst, bekommt eine neue GUID und damit
„missing script" in jedem Prefab, das daran hing. Bei `ShowcaseModell.cs` ->
`ShowcaseModel.cs` sind deshalb beide Dateien zusammen umbenannt worden.

**Serialisierte Feldnamen sind Daten.** Ein `public` Feld steht mit seinem
Namen in der Prefab- und Szenendatei. Umbenennen ohne
`[FormerlySerializedAs]` verliert den Wert still. Gemessen am 11.11.: Alle
serialisierten Feldnamen in Prefabs und Szenen dieses Projekts sind **schon
englisch**, einzige Ausnahme `FeatureShowcase.Tempo`, und das Wort stimmt in
beiden Sprachen. Beim Umbenennen der Schau ist deshalb kein Wert verloren
gegangen. Fuer kuenftige Umbenennungen gilt die Regel weiter.

## Was Prosa bleiben muss

Ein Suchen-und-Ersetzen ueber die ganze Datei trifft Code, Zeichenketten und
Kommentare gleichermassen. Bei einer deutschsprachigen Schau ist das falsch:
„Der Knopf bekommt die Beschriftung" ist Prosa, `"Werkzeug im Fussrahmen"`
ist eine Tafel, und nur `stand.Knopf(...)` ist Code.

Das Werkzeug fuer Stufe 1 zerlegt deshalb jede Zeile in Code, Zeichenketten
und Kommentare und ersetzt nur im Code, in den eingebetteten Ausdruecken
interpolierter Zeichenketten und in den Verweisen der
Dokumentationskommentare (`cref`, `paramref`, `<c>`). Wer Stufe 2 angeht,
nimmt dasselbe Verfahren.

## Glossar der Schau

Stufe 1, angewandt am 11.11. Links der alte Name, rechts der neue.

### Der Ring und der Stand (`ShowcaseStation`)

| alt | neu | alt | neu |
|---|---|---|---|
| `Unterkante` | `LowerEdge` | `Plaetze` | `Slots` |
| `Oberkante` | `UpperEdge` | `Platz` | `SlotPosition` |
| `TafelHoehe` | `BoardHeight` | `Blickrichtung` | `SlotFacing` |
| `TafelAbstand` | `BoardDistance` | `Wurzel` | `Root` |
| `TafelSeite` | `BoardSide` | `Buehne` | `Stage` |
| `TafelSchraege` | `BoardTilt` | `Knopf` | `AddButton` |
| `VorderseiteIstPlusZ` | `FrontIsPlusZ` | `Messwerte` | `Readout` |
| `Flaechendrehung` | `SurfaceRotation` | `Wach` | `Wake` |
| `InhaltHoehe` | `ContentHeight` | `BeimWecken` | `OnWake` |
| `Abstand` | `Spacing` | `Ruhend` | `Sleep` |

### Die Schau (`FeatureShowcase`)

| alt | neu | alt | neu |
|---|---|---|---|
| `Takt` | `Tick` | `Erweitern` | `Extend` |
| `Anschalten` | `Wake` | `NeuerStand` | `NewStation` |
| `Abschalten` | `Sleep` | `StandAusDerSzene` | `StationFromScene` |
| `Aktiv` | `Active` | `Zweigbahnsuche` | `BranchSearch` |
| `Angehalten` | `Paused` | `Hoehe` | `Height` |
| `Standzeit` | `DwellTime` | `Neigung` | `Tilt` |
| `Versatz` | `Offset` | `Rollwinkel` | `RollAngle` |
| `Zeit` | `LocalTime` | `Schlechteste` | `Worst` |
| `Umschalten` | `Toggle` | `Mittel` | `Mean` |

`Zeit` heisst nicht `Time`, weil `UnityEngine.Time` im selben Rumpf benutzt
wird und ein gleichnamiges Glied den Typnamen verdeckt haette.

### Kette und Modell (`ShowcaseChain`, `ShowcaseModel`)

| alt | neu | alt | neu |
|---|---|---|---|
| `ShowcaseModell` | `ShowcaseModel` | `Gelenkzahl` | `JointCount` |
| `ShowcaseSzenenInhalt` | `ShowcaseSceneContent` | `Werkzeugpunkt` | `ToolPoint` |
| `RoboterNachUnity` | `RobotToUnity` | `Werkzeug` | `Tool` |
| `Roboterrahmen` | `RobotFrame` | `Objekt` | `Instance` |
| `Loeserbasis` | `SolverBase` | `Wurzelpose` | `RootPose` |
| `Werkzeugrahmen` | `ToolFrame` | `Aufstellen` | `Place` |
| `RahmenZuruecksetzen` | `ResetFrames` | `Setzen` | `Set` |
| `RoboterPoseNachUnity` | `RobotPoseToUnity` | `SetzenGrad` | `SetDegrees` |
| `UnityPoseNachRoboter` | `UnityPoseToRobot` | `Gelenkpunkt` | `JointPoint` |
| `Basis` | `Base` | `Antrieb` | `Actuator` |
| `GelenkRahmen` | `JointFrame` | `Sichtbar` | `Visible` |
| `QBogen` | `QRadians` | `Nachziehen` | `Follow` |
| `SetzenBogenmass` | `SetRadians` | | |

`Objekt` heisst `Instance` und nicht `Object`, weil `Object.Destroy` im
selben Rumpf steht und ein Glied namens `Object` den Typ verdeckt haette.

### Modelle und Tafeln (`ShowcaseRobots`, `ShowcaseStyle`)

| alt | neu | alt | neu |
|---|---|---|---|
| `Ordner` | `Folder` | `EinheitProMeter` | `UnitsPerMeter` |
| `PlattformOrdner` | `PlatformFolder` | `PanelBreite` | `PanelWidth` |
| `Bereit` | `Ready` | `PanelHoehe` | `PanelHeight` |
| `Herkunft` | `Origin` | `PanelRand` | `PanelPadding` |
| `Namen` | `Names` | `SchriftUeberschrift` | `FontHeading` |
| `Geladen` | `Loaded` | `SchriftFliess` | `FontBody` |
| `Vorbild` | `Template` | `SchriftKlein` | `FontSmall` |
| `Laden` | `Load` | `KnopfHoehe` | `ButtonHeight` |
| `Stossverhalten` | `ColliderMode` | `KnopfBreite` | `ButtonWidth` |
| `Stossflaechen` | `Colliders` | `Hintergrund` | `Background` |
| `StossflaechenSetzen` | `SetColliders` | `Schrift` | `TextColor` |
| `Aus` / `NurAbfragbar` / `Voll` | `Off` / `QueryOnly` / `Full` | `Gedaempft` | `Dimmed` |
| `Verankern` | `Anchor` | `Akzent` | `Accent` |
| `FremdsteuerungEntfernen` | `RemoveForeignControllers` | `Flaeche` | `Surface` |
| `KetteAbleiten` | `DeriveChain` | `XriTyp` | `XriType` |
| `KennwerteAbleiten` | `DeriveParameters` | `FehlfarbeHeilen` | `HealMaterials` |
| `Titel` | `Title` | `Rollflaeche` | `ScrollArea` |
| `Erklaerung` | `Explanation` | `Knopf` | `MakeButton` |
| `Reihenfolge` | `Order` | `Fuellen` | `Fill` |
| `AnDieSchau` | `AttachTo` | `Anlegen` | `Create` |
| `KonventionenStand` | `ConventionStation` | `AnlegenUndBeenden` | `CreateAndQuit` |

`Knopf` gab es zweimal: als Fabrik am Stand und als Fabrik im Stil. Am Stand
heisst er jetzt `AddButton`, weil er dem Stand einen Knopf anhaengt; im Stil
`MakeButton`, weil er einen baut und zurueckgibt. Ein gemeinsames `Button`
waere mit dem Typ `UnityEngine.UI.Button` kollidiert.

## Eine deutsche Stelle im Kinematikpaket

`IKinematicState.Basis` war das einzige deutsche Glied in allen
Paketschnittstellen und ist zu `Base` geworden, zusammen mit
`RobotController.BasisPose` -> `BasePose`. Das ist eine brechende Aenderung
an `robotkinematics` und steht im CHANGELOG. Sie trifft 36 Dateien, darunter
alle vier Module, die den Vertrag benutzen.

Gefunden wurde sie erst beim zweiten Hinsehen: Schnittstellen- und
Aufzaehlungsglieder tragen keine Sichtbarkeit (`public`), und die erste
Messung hatte nach `public` gesucht. Wer kuenftig zaehlt, zaehlt auch ohne.

## Module: Ordner, Assemblies, Namensraeume

Ausgefuehrt am 11.11., 351 Ersetzungen im Text, 50 Dateien und 30 Ordner
umbenannt, in beiden Projekten.

| Ordner vorher | Ordner jetzt | Assembly jetzt |
|---|---|---|
| `SmartXR.Module.Vorwaertstransformation` | `SmartXR.Module.ForwardKinematics` | `SmartXR.ForwardKinematics` |
| `SmartXR.Module.Steifigkeit` | `SmartXR.Module.Compliance` | `SmartXR.Compliance` |
| `SmartXR.Module.Jacobi` | `SmartXR.Module.Jacobian` | `SmartXR.Jacobian` |
| `SmartXR.Module.Arbeitsraum` | `SmartXR.Module.Workspace` | `SmartXR.Workspace` |
| `SmartXR.Module.Sicherheit` | `SmartXR.Module.Safety` | `SmartXR.Safety` |
| `SmartXR.Module.Verhaltensbaeume` | `SmartXR.Module.BehaviorTrees` | `SmartXR.BehaviorTrees` (war schon so) |

Die Unterordner sind mitgewandert, und mit ihnen die Assemblynamen:

| vorher | jetzt | Assembly |
|---|---|---|
| `Kursanbindung/` | `Course/` | `...Tcs` (unveraendert, sie nennt das Paket) |
| `Bedienung/` | `Controls/` | `...Bedienung` -> `...Controls` |
| `Schau/` | `Showcase/` | `...Schau` -> `...Showcase` |
| `Tests/`, `Editor/` | unveraendert | |

Mitgewandert sind auch die Prefabs (`Steifigkeit.prefab` ->
`Compliance.prefab` und so fort), der Eintrag `prefab` in `modul.json` und
das Feld `name` darin: Es heisst jetzt wie der Ordner.

**In deutscher Prosa bleibt der Gegenstand deutsch.** Ein Satz wie „das Modul
Steifigkeit zeigt das Nachgiebigkeitsellipsoid" ist weiter richtig; umbenannt
ist der Ordner, nicht das Thema. Was umbenannt wird, steht in `docs/` deshalb
in Rueckstrichen: `SmartXR.Module.Compliance` ist ein Pfad,
Steifigkeit ist ein Lehrinhalt.

Was dabei im Altbereich `00-work-here` haengen blieb, ist mitgezogen: ein
`using SmartXR.Vorwaertstransformation;` in einem Testskript und drei
Kommentarpfade. Der Uebersetzer hat das erste gemeldet, die drei anderen
waeren still falsch geblieben.

Das Paket `com.github.hka-imp.tcs` behaelt seinen Namensraum
`TeachingContentSystem`. Es ist ein eigenes Erzeugnis mit eigenem Namen, und
die Kollisionsgefahr ist gering.

## Was in der Doku absichtlich alt bleibt

Das interne Projektprotokoll ist eine Mitschrift und keine Anleitung. Wo dort
`ShowcaseModell` oder `FehlfarbeHeilen` steht, beschreibt der Satz, was an
jenem Tag so hiess, und eine Umbenennung haette daraus einen Satz gemacht, der
die eigene Aenderung nicht mehr erzaehlen kann.

Die Dokumente, die den **heutigen Stand** beschreiben, nennen die neuen Namen.
Nachgezogen wurden dabei nur eindeutige Formen: zusammengesetzte Bezeichner
und solche mit ihrem Typ davor. Ein einzelnes Wort wie `Ordner` oder `Namen` in
Rueckstrichen ist in diesen Texten deutsche Prosa und kein Aufruf -- von 397
Fundstellen waren genau drei Bezeichner.
