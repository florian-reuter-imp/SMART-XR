# Module: ein Feature mitnehmen, mit oder ohne Lehrinhalt

Stand: 18.10.2026

Das Ziel ist konkret: Wer sich aus SMART-XR **ein** logisches Feature holen
will — sagen wir das Nachgiebigkeitsellipsoid oder die Roboterbibliothek —
soll das können, ohne das ganze Projekt zu übernehmen. Und zwar in zwei
Stufen: nur die Funktion, oder die Funktion samt Kurskapiteln dazu.

Das ist der eigentliche Mehrwert gegenüber den üblichen
Alles-oder-nichts-Lösungen, und das Lehrinhaltssystem ist dafür schon
gebaut: Kapitel sind Dateien, keine Assets.

## Die eine Regel, an der alles hängt

**Ein Feature muss in einem Prefab stecken und sich selbst anmelden — nicht
in einer Szene verdrahtet sein.**

Der Grund ist unspektakulär und unerbittlich: Unity-Szenen lassen sich nicht
zusammenführen. Wer ein Feature in eine Szene einbaut, hat es dort
eingebaut und nirgends sonst. Ein Prefab dagegen zieht man in eine fremde
Szene, und wenn es sich beim Start selbst in der `FeatureRegistry` einträgt,
erscheint es auch in der Übersicht, ohne dass jemand etwas verkabelt.

Alles andere in diesem Dokument folgt daraus.

## Die zweite Regel: wie gross ein Modul sein muss

Die erste Regel sagt, *wie* ein Modul gebaut ist. Sie sagt nicht, *was* eines
ist — und daran ist der erste Zuschnitt gescheitert: Die Karte zaehlte
Skriptordner und kam auf neunzehn Module, von denen mehrere aus einer
einzigen Datei bestanden.

Ein Modul aus einer Datei ist aber kein Modul. Es ist eine Funktion, die
jemand verpackt hat, und der Empfaenger merkt das sofort: Er laedt ein Paket,
bekommt ein Skript und muss sich alles andere selbst dazudenken.

Woran erkennt man die richtige Groesse? Steifigkeit war das Muster, und es
hat vier Facetten:

| Facette | Bei Steifigkeit |
|---|---|
| **rechnen** | kartesische Nachgiebigkeit aus der Jacobi-Matrix |
| **zeigen** | das Ellipsoid, in zwei Lesarten |
| **bedienen** | — |
| **erklaeren** | das Kapitel `stiffness`, zwei Sprachen |

Daraus die Regel:

> **Ein Modul muss mindestens drei der vier Facetten fuellen: rechnen,
> zeigen, bedienen, erklaeren.**

Die Probe an dem, was fertig ist:

| Modul | rechnen | zeigen | bedienen | erklaeren | |
|---|---|---|---|---|---|
| Steifigkeit | ✓ | ✓ | — | ✓ | 3/4 ✓ |
| Jacobi | ✓ | ✓ | — | ✓ | 3/4 ✓ |
| Verhaltensbaeume | ✓ | ✓ | ✓ | ✓ | 4/4 ✓ |
| Arbeitsraum | ✓ | ✓ | (ein/aus) | ✓ | 3/4 ✓ |
| ~~Koordinatensysteme~~ | — | ✓ | (blaettern) | — | **1,5/4 ✗** |
| ~~URDF gegen DH~~ | — | ✓ | — | — | **1/4 ✗** |
| ~~Gelenkwinkelanzeige~~ | — | ✓ | — | — | **1/4 ✗** |

Die Regel trifft genau das Richtige: Die vier fertigen Module gehen durch,
die Einzelskripte fallen. Und sie sagt auch, wohin die Durchgefallenen
gehoeren — **als Facette in ein groesseres Modul**, nicht in die Tonne.

**Dass drei der vier fertigen Module die Facette „bedienen" nicht fuellen,
ist kein Zufall, sondern ein Befund.** Es fehlt die gemeinsame
Feature-Registry, mit der ein Modul Eingabefokus zugeteilt bekommt. Solange
die nicht in `SmartXR.Interaction` steht, muss jedes Modul Eingaben selbst
greifen — und tut es deshalb lieber nicht.

## Die Modulkarte

Was heute an logisch abgrenzbaren Features im Projekt steckt. „Stand"
bedeutet: **Modul** = fertig nach dem Katalog, mit `modul.json`, Prefab,
Kapitel und Tests, beide Prüfstufen grün; *Paket* = schon herauslösbar;
*Ordner* = Code liegt zusammen, aber noch nicht als Modul; *verstreut* = Code
und Szeneninhalt gehören noch nicht sichtbar zusammen.

| Modul | Code | TCS-Kapitel | Braucht | Stand |
|---|---|---|---|---|
| **Kinematik** | Paket `robotkinematics` (rechnen, zeichnen, beschriften, ansteuern) | — (Grundlage) | nur Unity | Grundlage |
| **Lehrinhaltssystem** | Paket `tcs` | trägt die Kapitel | nur Unity | Grundlage |
| **Eingabe und Bedienung** | Paket `xrcontrols` (`SmartXR.Input`, `SmartXR.Interaction`) | — (Grundlage) | XRI, OpenXR, Kinematik | Grundlage |
| **Steifigkeit** | `SmartXR.Module.Compliance` (+`.Tcs`) | `stiffness` | Kinematik, optional TCS | **Modul** |
| **Jacobi und Singularitäten** | `SmartXR.Module.Jacobian` (+`.Tcs`) | `jacobian`, `singularities` | Kinematik, optional TCS | **Modul** |
| **Verhaltensbäume** | `SmartXR.Module.BehaviorTrees` (+`.Ros`, +`.Realvirtual`, +`.Tcs`), ROS-Paket `smartxr_bt` | `behavior_trees` | nichts zwingend | **Modul** |
| **Arbeitsraum** | `SmartXR.Module.Workspace` (+`.Tcs`) | `workspace` | Kinematik, optional TCS | **Modul** |
| **Vorwärtstransformation** | `SmartXR.Module.ForwardKinematics` (+`.Bedienung`, +`.Tcs`) | `forward_kinematics`, `conventions` | Kinematik, Labels, optional Registry und TCS | **Modul** |
| **Konfigurationen** | `Features/IKBranches` (2); die Interpolationswahl (`ChangingInterpolation`, 2) liegt seit 24.11. in `SmartXR.Module.PathPlanning` | 2, *fehlen noch* | Kinematik, Registry | Ordner |
| **Bahnplanung** | `SmartXR.Module.PathPlanning` (Kevins Bahnbau, 9 Skripte, `Target.prefab`, eigene Assembly, seit 24.11.); noch draussen: `Features/PathPlanning` (4), `TrajectoryVisualizer` (2) | `pbd`, `programming_basics`, `code_generation`, `robot_selection_workflow` | Kinematik, Eingabe, XRI | Ordner (`modul.json`, dicht; ohne Kapitel und Tests im Ordner) |
| **ROS-Anbindung** | `SmartXR.Module.Ros` (5 Skripte aus `ROS Interface` und `UrdfJointNames`, eigene Assembly, seit 24.11.); noch draussen: `RosArticulationStateReceiver` | *fehlt* (`ROS-Stapel.md` ist der Rohstoff) | Kinematik, Eingabe, ROS-TCP-Connector | Ordner (`modul.json`, dicht) |
| **Sicherheit** | `SmartXR.Module.Safety` (+`.Bedienung`, +`.Tcs`) | `safety_zones` | Kinematik samt Antriebe, optional Registry und TCS | **Modul** |
| **Roboterbibliothek** | `RobotLibrary`, `RobotImport`, `Robots` (14), 229 Roboter in `Assets/Robots` | `welcome_robot_catalog`, `robot_types`, `interactive_exploration`, `behind_the_scenes_library` | Kinematik, URDF-Importer | verstreut |
| **Fünfachser SO-101** | `LeRobot/*`, `lerobot_description`, ROS-Stapel | `five_axis_arm` | Kinematik, ROS | verstreut |
| **realvirtual-Zelle** | Zellen-Prefabs | `RealvirtualAndRobot`, `RealvirtualCNC` | **realvirtual** | nicht exportierbar |

**Elf Module, davon sechs fertig** und zwei als Ordner mit `modul.json`
(Bahnplanung und ROS-Anbindung, seit 24.11.), dazu drei Grundlagen und eine
Zeile, die nicht geht.

Seit dem 24.11. ist `Assets/00-work-here` **lokaler Altbestand**: Was der
Versand daraus brauchte, ist in diese beiden Module umgezogen (und
`UIXRPointerBridge` nach `Assets/SmartXR/Scripts`), mit unveraenderten GUIDs.
Der Ordner kommt nicht ins oeffentliche Repo; Einzelheiten in
`Release-Beta.md` (intern).

Der Zuschnitt vom 18.10. kam auf neunzehn Module, weil er Skriptordner
zaehlte. Sechs davon fielen durch die Vier-Facetten-Probe und sind jetzt
Facetten:

| war ein „Modul" | ist jetzt Facette von |
|---|---|
| Koordinatensysteme (1 Skript) | Vorwärtstransformation |
| URDF gegen DH (1) | Vorwärtstransformation |
| Gelenkwinkelanzeige (4) | Vorwärtstransformation |
| IK-Zweige (2) | Konfigurationen |
| Interpolation (2) | Konfigurationen |
| Bahnvisualisierung (2) | Bahnplanung |

Zwei dieser Zusammenlegungen traegt ein Lehrsatz und nicht Ordnungsliebe:

- **Vorwärtstransformation** ist der Bogen Achswinkel → Rahmen → Pose, mit
  der Pointe am Ende: *die Rahmen haengen an einer Konvention, und URDF und
  DH sind sich nicht einig.* Drei Einzelskripte, ein Gedanke.
- **Konfigurationen** ist der Bogen *eine Pose bestimmt nicht die Stellung*
  (acht IK-Zweige) *und zwei Posen bestimmen nicht den Weg*
  (Interpolationsarten). Dieselbe Einsicht, zweimal.

Die letzte Zeile ist bewusst dabei: Sie geht nicht, und das soll man sehen.

## Zwei Beobachtungen aus dieser Karte

**Die Kinematik ist die Grundlage von sieben der zehn Module.** Dass sie
zuerst ein Paket geworden ist, war also kein Zufall, sondern die richtige
Reihenfolge.

**Die Grundlagen blockieren mehr als die Module.** Vorwärtstransformation und
Konfigurationen warten beide auf dieselben drei Dinge: die Feature-Registry,
die Zeichenhilfen mit Schrift und das Auflösen von `KR10Kinematics`. Deshalb
kommt die Grundlagenarbeit vor dem fünften Modul und nicht danach.

## Wie die Dinge heissen

Bezeichner englisch, sichtbare Texte deutsch, Kommentare deutsch und neutral.
Die Regel, die Fallen beim Umbenennen und das vollstaendige Glossar stehen in
[Namen.md](Namen.md) -- darunter die geplanten englischen Namen fuer die
Modulordner und ihre Assemblies, die noch nicht ausgefuehrt sind.

## Die Paketkarte

Fünf Pakete, und nur sie werden ins Projektmanifest eingetragen. Module sind
Ordner, die kopiert werden; Pakete sind Abhängigkeiten, die aufgelöst werden.
Das ist der Unterschied, auf den es beim Portieren ankommt.

| Paket | Fassung | Assemblies | Wofür | Code? |
|---|---|---|---|---|
| `com.github.hka-imp.robotkinematics` | 0.6.0 | `SmartXR.Kinematics`, `.Visuals`, `.Labels`, `.Panels`, `.Drives`, `.Drives.Realvirtual` | rechnen, zeichnen, beschriften, ansteuern | ja |
| `com.github.hka-imp.tcs` | 0.1.0 | `TeachingContentSystem` (+Editor) | Lehrinhalte, Kapitel, Übungen | ja |
| `com.github.hka-imp.xrcontrols` | 0.2.0 | `SmartXR.Input`, `SmartXR.Interaction` | Eingabe, Greifen, Zeigen | ja |
| `com.github.hka-imp.showcase` | 0.1.0 | `SmartXR.Showcase` (+Editor, +Tests) | Ring, Podeste, Tafeln, Knöpfe | ja |
| `com.github.hka-imp.robotmodels` | 0.1.0 | — | KR 10 und SO-101 samt Netzen | nein, nur Assets |

Die Reihenfolge der Abhängigkeiten ist strikt: `robotkinematics` kennt keines
der anderen, `xrcontrols` kennt die Kinematik, `showcase` kennt Kinematik und
Modelle, `tcs` kennt keines. **Kein Paket kennt ein Modul**, und das ist
keine Nachlässigkeit, sondern notwendig: Module liegen unter `Assets/`, und
ein Paket darf nicht auf `Assets/` zeigen.

## Stand, Modul, Paket: wer was besitzt

Die Schau hat heute vierzehn Stände, und keiner von ihnen nennt ein Modul.
Gemessen: `grep` über das Paket `showcase` und über die Integrationsschicht
findet **keinen einzigen Verweis** auf `SmartXR.ForwardKinematics`,
`SmartXR.Jacobian`, `SmartXR.Compliance`, `SmartXR.Workspace` oder
`SmartXR.Safety`.

| # | Stand | Gehört inhaltlich zu | Modul da? | Heute gezeichnet von |
|---|---|---|---|---|
| 0 | Vorwärtstransformation | Vorwärtstransformation | **ja: `FrameView`** | `ShowcaseChain` im Paket |
| 1 | Rückwärtstransformation | Kinematik (Grundlage) | — | `ShowcaseChain` im Paket |
| 2 | Acht Konfigurationen | Konfigurationen | nein | `ShowcaseChain` im Paket |
| 3 | Jacobi und Manipulierbarkeit | Jacobi | **ja: `VelocityEllipsoidView`** | eigener Nachbau |
| 4 | Kartesische Nachgiebigkeit | Steifigkeit | **ja: `ComplianceEllipsoidView`** | eigener Nachbau |
| 5 | Singularitäten | Jacobi | **ja: `SingularityExplorationAction`** | eigener Nachbau |
| 6 | Arbeitsraum | Arbeitsraum | **ja: `WorkspaceHullBaker`** | eigene Punktwolke |
| 7 | Fünfachser | Fünfachser SO-101 | nein | `ShowcaseChain` im Paket |
| 8 | Matrixtafel | Vorwärtstransformation (Facette) | — | `MatrixDisplayPanel` aus dem Paket |
| 9 | Vektoren mit Spur | Kinematik (Grundlage) | — | `VectorDrawer` aus dem Paket |
| 10 | URDF gegen DH | Vorwärtstransformation | **ja: `ConventionView`** | eigener Nachbau, 11.11. |
| 11 | Roboterbibliothek | Roboterbibliothek | nein | Integrationsschicht |
| 12 | Bahnplanung | Bahnplanung | nein | Integrationsschicht |
| 13 | ROS-Schnittstelle | **zu entscheiden** | nein | Integrationsschicht |

**Sechs Stände zeichnen etwas, das ein Modul schon zeichnet**: 0, 3, 4, 5, 6
und 10. Stand 8 ist der Gegenbeweis, dass es auch anders geht: Er benutzt
`MatrixDisplayPanel` aus dem Kinematikpaket, statt sich eine Matrixtafel zu
bauen, und deshalb steht er in keiner Spalte doppelt. Das ist
gemeint mit „die Schau steht neben den Modulen": Nicht die Rechnung ist
doppelt, die kommt bei beiden aus dem Kinematikpaket. Doppelt ist die
**Darstellung**, und mit ihr jede Entscheidung darüber, welche Farbe eine
Achse hat, wie lang ein Dreibein ist und was auf der Tafel steht.

Der teuerste Beleg ist Stand 10. `ConventionView` liegt seit dem 20.10. im
Modul Vorwärtstransformation, mit derselben Aussage und einer Pointe mehr:
dass sich die beiden Beschreibungen um genau **zwei feste
Transformationen** unterscheiden, eine am Fuß und eine am Werkzeug, und nicht
um etwas je Gelenk. Am 11.11. ist derselbe Stand im Paket neu gebaut worden,
ohne das Modul zu kennen. Zwei Dateien, ein Lehrsatz, und ab jetzt zwei
Stellen, an denen eine Korrektur passieren muss.

### Die drei Wege, und warum einer davon schon gebaut ist

**A: Es bleibt so.** Die Schau ist in sich geschlossen und läuft mit nur zwei
Paketen. Preis: sechs doppelte Darstellungen, dauerhaft.

**B: Die Stände ziehen in die Integrationsschicht.** Dort dürfen sie Module
nennen, weil sie unter `Assets/` liegen. Preis: Das Paket `showcase` zeigt
allein fast nichts mehr.

**C: Die Schau wird eine Schicht des Moduls.** Jedes Modul bekommt neben
`Course/` einen Ordner `Showcase/` mit eigener Assembly, abschaltbar über
`defineConstraints` wie die Kursanbindung heute über `SMARTXR_TCS`. Diese
Assembly meldet den Stand bei der Schau an und füttert ihn mit der Ansicht,
die das Modul ohnehin hat.

> **So entschieden am 11.11., und einmal gebaut.** Das Muster steht am Modul
> Vorwärtstransformation: `Showcase/SmartXR.ForwardKinematics.Showcase`,
> angemeldet in `modul.json`, vom Modulprüfer bestätigt, `StandUrdfGegenDh`
> aus dem Paket entfernt. Der Hergang samt Messung steht in
> dem internen Projektprotokoll, Abschnitt „Das Muster steht".
>
> Zwei Grundlagen mussten dafür nachgezogen werden, beide im Kinematikpaket:
> `RobotController` setzt jetzt `IKinematicState` um (vier Module brauchten
> den Vertrag, umgesetzt hatte ihn niemand), und `FrameDrawer` lässt sich für
> VR einstellen.

Der Haken an C ist nicht vorhanden: **Der Anmeldeweg existiert.**
`FeatureShowcase.Extend` ist genau dieser Haken, und die drei Stände der
Integrationsschicht benutzen ihn seit dem 09.11. Ein Modul kann sich dort
eintragen, ohne dass das Paket das Modul kennt. Die Abhängigkeit zeigt in die
richtige Richtung: vom Modul auf das Paket.

Was C bedeutet, wenn es gilt:

- Das Paket `showcase` besitzt **die Hülle**: Ring, Podest, Tafel, Rollfläche,
  Knöpfe, Skelett, Modellaufstellung, Schlafen und Wecken. Dazu die Stände,
  deren Inhalt die Kinematik selbst ist und kein Modul: Rückwärts, Vektoren.
- Jedes Modul besitzt **seinen Stand**. Wer das Modul kopiert, bringt seinen
  Stand mit; wer es weglässt, verliert genau diesen einen.
- Die Schau zeigt damit immer das, was im Projekt wirklich liegt. Sie ist
  dann auch ein Prüfstand: Ein Modul, dessen Stand leer bleibt, ist falsch
  eingebaut.
- Doppelte Darstellung verschwindet an sechs Ständen.

### Fünf Schichten, nicht vier

Mit C hat ein Modul fünf Schichten, und jede ist einzeln weglassbar, ohne
dass der Rest bricht:

```
Assets/SmartXR.Module.<Name>/
  modul.json                      die Stückliste
  SmartXR.<Name>.asmdef           Kern: rechnen und zeigen
  *.cs
  <Name>.prefab
  Controls/                      optional: bedienen
    SmartXR.<Name>.Bedienung.asmdef
  Course/                  optional: erklären, braucht tcs
    SmartXR.<Name>.Tcs.asmdef
  Showcase/                          optional: vorführen, braucht showcase
    SmartXR.<Name>.Schau.asmdef
  Tests/
    SmartXR.<Name>.Tests.asmdef
  tcs/
    <kapitel>.json
```

Der Kern bleibt Stufe 0 oder 1 und XR-frei. `Controls/` und `Showcase/` sind
die beiden Schichten, die etwas voraussetzen, das ein fremdes Projekt nicht
haben muss, und beide verschwinden über `defineConstraints`. Das ist dasselbe
Muster, das die Kursanbindung seit dem 19.10. benutzt, nur ein viertes Mal
angewendet.

## Die vier offenen Module, vordefiniert

Damit neue Inhalte dort entstehen, wo sie hingehören, und nicht noch einmal
im Paket. Jedes dieser vier hat heute einen Stand in der Schau und keinen
Ordner unter `Assets/SmartXR.Module.`; der Zuschnitt steht hier **vor** der
Arbeit.

### Konfigurationen

*Eine Pose bestimmt nicht die Stellung, und zwei Posen bestimmen nicht den
Weg.* Dieselbe Einsicht zweimal: acht Rückwärtslösungen zu einer Pose,
mehrere Interpolationsarten zwischen zwei Posen.

| Facette | Was | Woher |
|---|---|---|
| rechnen | `OpwRobot.SolveAll`, Zweigwahl, Grenzprüfung über Vielfache von 360 Grad | Paket Kinematik, teils noch im Schaustand |
| zeigen | acht Stellungen zugleich, fahrbare von nicht fahrbaren getrennt | neu, heute im Schaustand |
| bedienen | Zweig wählen, Interpolationsart wählen | `Features/IKBranches`, `ChangingInterpolation` |
| erklären | zwei Kapitel, **fehlen noch** | neu |

Braucht: Kinematik. Stand 2.

**Ein Befund für die Verlegung:** `AufGrenzenBringen` aus dem Schaustand
gehört nicht in das Modul, sondern ins Kinematikpaket. Dass eine Lösung von
`SolveAll` um ein Vielfaches von 360 Grad verschoben in die Achsgrenzen
passt, ist keine Eigenschaft dieses Lehrinhalts, sondern eine der
Rückwärtsrechnung. Jeder, der `SolveAll` benutzt, braucht das.

### Bahnplanung

Zielpunkte setzen, greifen, verschieben, Bewegungsart wählen, Bahn abfahren.

**Stand 24.11.:** Die Bedienschicht liegt als `Assets/SmartXR.Module.PathPlanning`
mit Assembly `SmartXR.PathPlanning` und `modul.json` (Stufe 2, dicht). Sie
stammt von Kevin Maass; die README des Moduls nennt ihn. Das Prefab, das sie
verdrahtet (`IKManager`), liegt weiter bei der Schau.

| Facette | Was | Woher |
|---|---|---|
| rechnen | `IkPath`, `IkTarget`, `IkSolver` | **liegt schon im Paket** Kinematik, `Runtime.Drives` |
| zeigen | Zielpunktmarker, Bahnlinie, Erreichbarkeit | `PathConstruction`, Prefab `Target.prefab` |
| bedienen | Punktsetzer, Verschiebewerkzeug, Auswahl, Greifen | `RuntimeIKTargetPrefabSpawner`, `RuntimeMoveGizmo`, `RuntimeSelectable`, `XRGrabSelect` |
| erklären | vier Kapitel | vorhanden |

Braucht: Kinematik, `xrcontrols`. Stand 12.

Der Kern liegt also schon richtig, und das Modul ist im Wesentlichen die
Schicht `Controls/`. Mitzunehmen ist dabei **ein eigenes Zielpunkt-Prefab
mit einem Material, das es gibt**: Das heutige verweist ins Leere, und
`HealMaterials` ist ein Pflaster, kein Prefab.

### Roboterbibliothek

Durch Modelle blättern, eines aufstellen, seine Kette daran ablesen.

| Facette | Was | Woher |
|---|---|---|
| rechnen | Kette aus Articulation Bodies ableiten, Kennwerte bestimmen | Paket Kinematik |
| zeigen | Modell auf dem Podest, Ausdehnung, Gelenkzahl, Werkzeugpunkt | Integrationsschicht |
| bedienen | vor, zurück, auswählen | `RobotLibrary`, `RobotImport` |
| erklären | vier Kapitel | vorhanden |

Braucht: Kinematik, `robotmodels`. Der URDF-Importer **nur im Editor**.

**Die wichtigste Festlegung hier ist eine Verneinung: Das Modul ist die
Auswahl und die Vorführung, nicht der Katalog.** Die 229 Roboter unter
`Assets/Robots` sind ein fremder Datensatz, den die Lizenzprüfung nicht zur
Weiterverbreitung freigibt. Mitgeliefert werden die zwei Modelle aus
`robotmodels`; wie man mehr dazulegt, steht in
[Roboter-holen.md](Roboter-holen.md). Ein Modul, das 229 Roboter braucht, um
etwas zu zeigen, wäre nicht übernehmbar.

### Fünfachser SO-101

Was fehlt, wenn eine Achse fehlt: Die Orientierung ist nicht mehr frei
wählbar, und die Rückwärtsrechnung muss etwas fallen lassen.

| Facette | Was | Woher |
|---|---|---|
| rechnen | Fünfachs-Rückwärtsrechnung samt `DroppedYawDegrees` | **liegt schon im Paket**, `RobotController._fiveAxisIk` |
| zeigen | das Modell, Soll- und Istorientierung, der fallen gelassene Winkel | Stand 7 |
| bedienen | Werkzeugziel führen | Paket |
| erklären | `five_axis_arm` | vorhanden |

Braucht: Kinematik, `robotmodels`. Stand 7.

Der verworfene Gierwinkel ist der Lehrinhalt und steht schon als Zahl zur
Verfügung. Dass Stand 7 ihn heute nicht zeigt, ist die eigentliche Lücke.

### Und die ROS-Schnittstelle? Vorschlag: ein elftes Modul

Heute liegen sechs Skripte in `00-work-here/Florian/ROS Interface` und zwei
in der Integrationsschicht, und die Modulkarte vom 20.10. zählt die ROS-Seite
beim Fünfachser mit. Gemessen passt das nicht: Keines dieser Skripte ist
SO-101-spezifisch. `UnityWaypointSender`, `UnityPlanningTrigger`,
`UnityExecuteTrigger`, `UnityTrajectoryReceiver`,
`RosArticulationStateReceiver` und `RobotJointGoalSender` arbeiten über
Gelenknamen und Transforms, nicht über ein bestimmtes Modell.

Die Vier-Facetten-Probe geht auf: rechnen (Namenszuordnung, Einheiten,
Zeitstempel), zeigen (Wegpunkte, empfangene Trajektorie), bedienen (senden,
planen, ausführen), erklären (Kapitel fehlt, [ROS-Stapel.md](ROS-Stapel.md)
ist der Rohstoff). Das ist ein Modul und keine Facette.

Dagegen spricht ein Muster, das es schon gibt: Die Verhaltensbäume tragen
ihre ROS-Seite als Schicht `BehaviorTrees.Ros/` mit eigener Assembly. Beides
zusammen ergibt die Auflösung: **Das Modul ROS-Anbindung besitzt die Brücke,
und die `.Ros`-Schichten anderer Module benutzen sie**, statt jede ihre
eigene Verbindung aufzubauen.

Braucht: Kinematik und den ROS-TCP-Connector, also eine fremde
Abhängigkeit wie der URDF-Importer bei der Bibliothek. Stand 13.

**Damit elf Module statt zehn**, und `RobotJointGoalSender` mit seinem
`RuntimeInitializeOnLoadMethod` zieht in einen Ordner, in dem man ihn findet.

**Umgesetzt am 24.11.:** `Assets/SmartXR.Module.Ros`, Assembly `SmartXR.Ros`
(robotkinematics, `SmartXR.Input`, ROS-TCP-Connector), `modul.json` Stufe 1,
dicht. Darin die fünf Skripte aus `ROS Interface` und `UrdfJointNames`
(Namensraum jetzt `SmartXR.Ros`). `RosArticulationStateReceiver` und das
Kapitel fehlen noch.

## Wie ein Modul aussieht

Kein neues Paket je Feature — sechzehn Repositorien pflegt niemand.
Stattdessen ein Ordner mit festem Aufbau:

```
Assets/SmartXR.Module.<Name>/
  modul.json          was es ist, was es braucht, was es mitbringt
  SmartXR.<Name>.asmdef
  *.cs
  <Name>.prefab       das Feature, fertig verkabelt, selbstanmeldend
  tcs/
    <kapitel>.json
    <kapitel>.de.json
```

`modul.json` ist die Stückliste:

```json
{
  "name": "Steifigkeit",
  "beschreibung": "Nachgiebigkeitsellipsoid am Werkzeugpunkt.",
  "braucht": {
    "pakete": ["com.github.hka-imp.robotkinematics"],
    "assemblies": ["SmartXR.Kinematics"],
    "optional": []
  },
  "prefab": "Compliance.prefab",
  "tcs": ["tcs/stiffness.json", "tcs/stiffness.de.json"]
}
```

Übernehmen heißt dann: Ordner kopieren, die Pakete aus `braucht` eintragen,
Prefab in die Szene ziehen. Die Kapitel kopiert man dazu oder nicht — und
wer sie will, trägt eine Zeile in seine `course.json` ein. Das ist die
Zweistufigkeit, um die es geht.

## Was heute dagegen steht

Ehrlich gesagt: die meisten Features sind in Szenen verdrahtet, nicht in
Prefabs. Dazu liegt der Code unter `00-work-here/Florian/Features`, also in
einem persönlichen Arbeitsordner, und ohne eigene Assembly — er landet in
`Assembly-CSharp` und zieht damit alles mit, was dort sonst liegt,
einschließlich realvirtual.

Das ist die Arbeit, die vor der Modularität steht, und sie ist je Modul
klein: Assembly anlegen, Abhängigkeiten sichtbar machen, Feature in ein
Prefab heben, Kapitel daneben legen, `modul.json` schreiben.

Die Kriterien, nach denen ein Modul in ein fremdes Projekt passt —
Stufenmodell, Renderpipeline, Unity-Fassung, Eingaben, Inhaltsbindung — stehen
in [Modul-Vertraeglichkeit.md](Modul-Vertraeglichkeit.md). Diese Datei hier
beschreibt, welche Module es gibt und wie man eines mitnimmt.

## Das Muster steht: Steifigkeit

`Assets/SmartXR.Module.Compliance/` ist das erste fertige Modul und damit die
Vorlage für die übrigen. Es ist durch beide Stufen der Prüfung durch:

```
python tools/modul-pruefen.py SMARTXR-Unity/Assets/SmartXR.Module.Compliance --probe
   dicht: kein Verweis nach draussen.
   Tests: 60 von 60 bestanden
```

Was daran gelernt wurde, gilt für alle weiteren Module:

**Die Abhängigkeit zum Projekt wird eine Schnittstelle.** Die alte Fassung
(`ComplianceDemo` in `00-work-here/Florian/Stiffness`) greift auf
`SmartXR.Kinematics.Drives` zu und damit auf realvirtual — obwohl die
Mathematik davon nichts braucht. Im Modul steht deshalb `IKinematicState` mit
genau vier Angaben: Kette, Gelenkwerte, Lage des Kettenfusses, fertig-oder-nicht.
`ComplianceDemo` setzt die Schnittstelle jetzt um und bleibt im Arbeitsordner;
das Modul kennt sie nicht. Dieselbe Trennung ist bei jedem weiteren Modul die
erste Frage: *Was braucht die Sache wirklich?*

**Kein Material mitliefern.** Ein Material hängt an einem Shader und der an
einer Renderpipeline. Ein mitgeliefertes URP-Material macht das Modul von URP
abhängig, und beim Empfänger wäre das Ellipsoid magenta. `EllipsoidMaterial`
sucht den Shader deshalb zur Laufzeit über eine Namensliste ab, URP → HDRP →
Built-in.

**Die Festlegung gehört in den Code, in die Tests und ins Kapitel.** Beim
Ellipsoid ist „lange Achse = weich" eine Konvention, keine Tatsache (siehe
unten). Sie steht in `ComplianceEllipsoidShape` — ohne Unity-Abhängigkeit,
damit sie prüfbar ist —, in neun Tests, in der README des Moduls und auf den
Folien 4 bis 6 des Kapitels.

**`.meta`-Dateien von Hand erzeugen.** Module entstehen bei uns als Dateien
neben Unity, und dann fehlen die `.meta`-Dateien. Jeder Empfänger vergibt beim
ersten Import eigene GUIDs, und die Verweise *innerhalb* des Moduls zeigen
danach ins Leere — unterschiedlich bei jedem Empfänger. Dafür gibt es jetzt
`tools/meta-erzeugen.py`.

### Die Festlegung beim Ellipsoid

Aus einer Matrix ein Ellipsoid zu zeichnen ist auf vier Weisen vertretbar, und
zwei davon bedeuten das Gegenteil der anderen zwei. Mit der Nachgiebigkeit
C (m/N), der Steifigkeit K = C⁻¹ (N/m), Hauptwerten c_i und k_i = 1/c_i:

| | Bedingung | Halbachsen | Bedeutung |
|---|---|---|---|
| (1) | Bild der Kraftkugel unter C: δ = C·f, \|f\| = F₀ | ∝ c_i | **lang = weich** |
| (2) | Niveaumenge von K im Weg: δᵀKδ = const | ∝ √c_i | **lang = weich** |
| (3) | Niveaumenge von C in der Kraft: fᵀCf = const | ∝ 1/√c_i | lang = steif |
| (4) | Bild der Wegkugel unter K: f = K·δ, \|δ\| = 1 | ∝ k_i | lang = steif |

Die Frage „vᵀMv = 1 oder Einheitsvektor·M·v = Quadrat der Achse?" ist genau der
Unterschied zwischen Zeile (2) und Zeile (1): Die erste ist eine Niveaumenge,
die zweite ein Bild. Beide sind richtig, beide ergeben hier dieselbe
Bedeutung — aber nur, weil in (2) K und in (1) C steht. Vertauscht man das,
kippt die Aussage.

Der häufigste Denkfehler: „Wir zeichnen die Steifigkeitsmatrix, also ist die
lange Achse die steife." Falsch — eine **Niveaumenge** einer quadratischen Form
ist dort groß, wo die Form klein ist. Fall (2) zeichnet K und hat die lange
Achse in der weichen Richtung. Und man sieht es nicht: Das Bild sieht richtig
aus, nur die Aussage ist verdreht.

**Wir benutzen (1) und (2), also immer: lange Achse = weiche Richtung.**
Umgeschaltet wird nur zwischen zwei Lesarten derselben Festlegung —
`Deflection` (Halbachse ∝ c_i, direkt ablesbar) und `Energy`
(Halbachse ∝ √c_i, die Form aus der Literatur). Ein Verhältnis von 100 zwischen
weichster und steifster Richtung erscheint in der Energielesart als 10.

## Die dritte Regel: realvirtual ist ein Anbau, nie ein Fundament

realvirtual ist ein industrielles Asset und bringt echten Nutzen — die
Kinematisierung eines Robotermodells, Signale, PLC-Bausteine, eine fertige
Zelle. Es kann aber jederzeit Geld kosten oder die Lizenz wechseln, und dann
darf das Projekt davon nicht abhaengen.

Daraus die Regel, und sie ist maschinell pruefbar:

> **Keine Assembly ausser `*.Realvirtual` darf einen realvirtual-Typ nennen.**

### Drei erlaubte Techniken

| Technik | Wann | Beispiel | Preis |
|---|---|---|---|
| **Gegatete Anbau-Assembly** — eigene Assembly mit `defineConstraints: ["SMARTXR_REALVIRTUAL"]` und `versionDefines` auf `io.realvirtual.starter` | Wir brauchen echte Typen (`Drive`, `Signal`, PLC-Bausteine) | `SmartXR.Kinematics.Drives.Realvirtual`, `SmartXR.BehaviorTrees.Realvirtual` | Erst eine eigene Schnittstelle schreiben, die der Anbau umsetzt |
| **Reflexion ueber Typnamen** — `Type.GetType("realvirtual.X, realvirtual.base")` | Wir wollen etwas Fremdes abschalten oder ablesen, ohne seinen Typ zu brauchen | `DesktopNavigationGuard` schaltet `FirstPersonController` und `SceneMouseNavigation` ab | Kein Compilerschutz: Ein Tippfehler im Typnamen faellt erst zur Laufzeit auf |
| **gar nichts** | Alles andere, besonders Werkzeuge und Diagnose | gilt ueberall sonst | — |

Die erste Technik ist die Regel, die zweite die Ausnahme fuer den Fall
„wenn das da ist, mach es aus". Die dritte ist der Normalfall.

**Die Reihenfolge ist nicht verhandelbar: zuerst die eigene Schnittstelle,
dann der Anbau.** Wer den Anbau zuerst schreibt, hat keine Schnittstelle,
sondern eine Abhaengigkeit mit einem asmdef darum.

### Die gemessene Lage (20.10.2026)

**Code — fuenf Stellen:**

| Stelle | Technik | Beurteilung |
|---|---|---|
| `SmartXR/Kinematics.Drives.Realvirtual/DriveJointActuator.cs` | gegatete Assembly | richtig |
| `SmartXR.Module.BehaviorTrees/BehaviorTrees.Realvirtual/RealvirtualSignalBridge.cs` | gegatete Assembly | richtig |
| `SmartXR/Input/DesktopNavigationGuard.cs` | Reflexion | richtig |
| `Editor/SmartXrMaintenance.cs` | nur Kommentare | richtig |
| `Editor/SmartXrChainDiag.cs` | **harter Verweis** | **Verstoss** |

Der Verstoss sitzt an der schlechtesten moeglichen Stelle: `Assets/Editor/`
hat **kein asmdef**, liegt also in `Assembly-CSharp-Editor`. Ohne
realvirtual kompiliert nicht nur diese Datei nicht, sondern die ganze
Standard-Editor-Assembly und alles, was sonst darin liegt. Zwei Zeilen
Arbeit, aber der Unterschied zwischen „ein Werkzeug fehlt" und „das Projekt
oeffnet nicht".

**Inhalt — sechs Prefabs, keine Szene:**

- `00-work-here/Florian/DemoCellRobot.prefab`
- `00-work-here/Florian/LeRobot/so101.prefab`
- vier `*_IK.prefab` in `Kevin/KevinTest/Robots/RobotCatalog`

Und die gute Nachricht, die beim Nachmessen herauskam: **Die
Roboterbibliothek ist von Bauart aus frei.** `Assets/Robots` enthaelt 1817
Prefabs (229 Roboter samt Unter-Prefabs) mit **null** realvirtual-Verweisen;
ein Bibliotheks-Prefab steht auf `ArticulationBody`, nicht auf `Drive`. Die
sechs Prefabs oben sind nachtraeglich umgestellte Einzelstuecke, nicht der
Datensatz.

### Was noch fehlt

Genau ein Anbau: **`ISpeedGovernor`**. Die Sicherheitszonen verlangsamen
ueber `Drive.SpeedOverride`, und das hat bei Articulation Bodies keine
Entsprechung — dort muesste die Zielgeschwindigkeit oder die Sollwert-Rate
gedrosselt werden. Das ist der ganze Rest der Abhaengigkeit.

Fuer den Hauptfall — Gelenke antreiben — ist die Alternative schon da:
`ArticulationJointActuator` neben `DriveJointActuator`, beide hinter
`IJointActuator`.

Sollte realvirtual je Geld kosten, ist das also kein Umbau, sondern eine
Liste.

## Reihenfolge

1. ~~**Steifigkeit zuerst**, als Muster.~~ **Erledigt.** Code, Prefab, Kapitel
   in zwei Sprachen, Tests, README, `modul.json`; beide Prüfstufen grün.
2. ~~**Jacobi-Matrix und Singularitäten** hinterher.~~ **Erledigt** 19.10.
   Das erste Modul, das gegen den Verträglichkeitskatalog gebaut wurde statt
   davor. Dabei kamen `IKinematicState` und die Darstellungshilfen ins
   Kinematikpaket — das zweite Modul brauchte beide, und ein Modul darf nicht
   von einem anderen Modul abhängen.
3. ~~**Verhaltensbäume**: Code ist schon getrennt, es fehlt das Kapitel.~~
   **Erledigt** 20.10. Das billigste Modul, wie erwartet — der Code lag schon
   in vier Assemblies mit fertigem Gating. Zu tun war: vier Ordner unter einen
   Modulordner schieben, `modul.json` schreiben, Kapitel und README dazu, und
   eine Kursanbindung hinter `SMARTXR_TCS`. **Es ist das erste Modul ohne
   Pflichtabhängigkeit** — kein Paket, keine Assembly, nur Unity.
4. ~~**Arbeitsraumhülle**: 3 Skripte, braucht nur ein Kapitel.~~
   **Erledigt** 20.10. — und die Schätzung war falsch. Es fehlte nicht das
   Kapitel, sondern **der Algorithmus**: `WorkspaceHullBaker` hatte alle
   Parameter und keine `Bake()`-Methode. Die 23 gebackenen Hüllen im Projekt
   gibt es, der Code dahinter war weg.

   Daraus wurde das erste Modul, bei dem das Rechnende neu geschrieben
   werden musste: `ReachabilityEnvelope` und `TransformedKinematics` ins
   Kinematikpaket, mit 28 Tests. Zwei Befunde daraus stehen jetzt im
   Kapitel, weil sie beide überraschen:

   - **Die Suche muss von außen nach innen laufen.** Von innen nach außen
     findet sie den Rand des Innenhohlraums statt der Hülle — nahe der
     Hochachse ist das der Normalfall, nicht ein Randfall.
   - **Das Loch in der Mitte kommt aus den Achsgrenzen, nicht aus der
     Armgeometrie.** Ohne Grenzen liegt unter der Hülle kein unerreichbarer
     Punkt: Der Arm klappt durch, und von acht Konfigurationen genügt eine.
     Das war nicht meine Annahme — mein erster Test behauptete das
     Gegenteil und fiel durch.

Ab hier gilt der Zuschnitt vom 20.10., also die Vier-Facetten-Probe und die
Zehner-Karte. Die naechsten drei Schritte sind **Grundlagenarbeit und kein
Modul** — sie sind vorgezogen, weil zwei Module auf dieselben drei Dinge
warten und es billiger ist, sie einmal richtig zu machen als zweimal zu
umgehen.

5. **Feature-Registry nach `SmartXR.Interaction`.** `FeatureManager`,
   `FeatureController` und `IControllableFeature` aus `Features/`. Sie
   benutzen `SmartXR.Input` schon, liegen also am falschen Ort.

   Das ist der Schritt, der die Facette **bedienen** ueberhaupt erst
   verfuegbar macht. Drei der vier fertigen Module erreichen nur 3/4, weil
   es sie nicht gibt — ohne Registry muss jedes Modul Eingaben selbst
   greifen und tut es deshalb lieber nicht.

6. **`SmartXrChainDiag` entkoppeln.** Zwei Zeilen; verhindert, dass ohne
   realvirtual die ganze Standard-Editor-Assembly ausfaellt. Siehe die
   dritte Regel.

7. **`KR10Kinematics` aufloesen und die Zeichenhilfen einsortieren.**

   `KR10Kinematics` sind drei Dinge unter einem Namen, der nur zu einem
   passt:

   | Teil | Wohin |
   |---|---|
   | DH-Tabelle, Vorzeichen, Achsgrenzen des KR 10 | Datensatz in die Roboterbibliothek |
   | generische DH-Vorwaertskinematik | ist schon da: `SerialChain` |
   | 4x4-Hilfen (`Mul4`, `InverseRigid4`, `WrapToPi`, Unity-Umrechnung) | ins Paket zu `SmallMatrix` |

   Dazu die Zeichenhilfen aus `Features/Shared`, und hier entscheidet eine
   Messung die Ablage: **`FrameDrawer` und `MatrixDisplayPanel` brauchen
   TextMeshPro, `VectorDrawer` nicht.** Das Paket wirbt mit „reines C# ohne
   Abhaengigkeiten" — also nicht alles in denselben Topf:

   | Assembly | Stufe | Was kommt dazu | Braucht |
   |---|---|---|---|
   | `SmartXR.Kinematics` | 0 | `Rigid4`, `Angles` | nichts |
   | `SmartXR.Kinematics.Visuals` | 1 | `VectorDrawer`, `VisualMaterial` | nur Unity |
   | `SmartXR.Kinematics.Labels` **(neu)** | 1 | `FrameDrawer`, `MatrixDisplayPanel` | ugui + TMP, **gegatet** |

   **Erledigt am 20.10. mit Paket 0.4.0.** Die Labels-Assembly hängt hinter
   `defineConstraints: ["SMARTXR_TMP"]` — dieselbe Bauweise wie bei den
   realvirtual- und TCS-Anbauten. Das Paket *setzt* TextMeshPro nicht
   voraus, es *nutzt* es, wenn es da ist.

   Dabei kamen sechs Fehler heraus, die in `00-work-here` nie aufgefallen
   waren: `WrapToPi` zog 2π in einer Schleife ab und lief bei `NaN` endlos;
   `InverseRigid4` liefert bei Skalierung still Unsinn; `VectorDrawer` und
   `FrameDrawer` suchten hart den URP-Shader und brachen damit die Zusage
   „jede Renderpipeline" aus drei `modul.json`; die Pfeilspitze entartete
   bei senkrechten Vektoren; `FrameDrawer` legte sein Beschriftungsobjekt
   ohne Eltern an; und `MatrixDisplayPanel` rechnete die Zellhöhe mit einer
   Zahl, die nicht zu seinen Ankern passte.

   `EllipsoidMaterial` heißt jetzt `VisualMaterial`: Die Klasse war nie eine
   für Ellipsoide, und mit `VectorDrawer` kam ein Nutzer dazu, der ein
   deckendes Material braucht.

   Vier Assemblies in einem Paket, mit der Begruendung, die schon in
   `EllipsoidMaterial` steht: *wer nur rechnet, zieht keine Schrift mit.*

   `RobotMath` wandert nicht, sondern **geht in `RobotChainBuilder` auf**:
   Beide lesen eine Kette aus der Szene, und zwei Antworten auf dieselbe
   Frage sind eine zu viel.

8. **Fuenftes Modul: Vorwaertstransformation.** Achswinkelanzeige,
   Koordinatensysteme, Matrizen, URDF gegen DH. Danach ist die halbe
   `Features/Shared`-Schicht aufgeloest.

9. **`ISpeedGovernor`, dann sechstes Modul: Sicherheit.** Der letzte offene
   realvirtual-Anbau.

10. **Bahnplanung** — der groesste Brocken an Code (14 Skripte), aber vier
    Kapitel sind schon geschrieben.

11. **Roboterbibliothek** zuletzt: Sie ist das nuetzlichste Modul und das
    aufwendigste, weil der Datensatz geklont werden muss und die
    Vorschaubilder dazugehoeren.

12. **Fuenfachser SO-101** zum Schluss, weil daran der ROS-Stapel haengt.

## Ein Werkzeug, das dabei hilft

Geplant, noch nicht geschrieben: `tools/modul-exportieren.py <Name>` packt
einen Modulordner samt `modul.json` in ein Zip und prüft dabei das, was
beim Kopieren von Hand schiefgeht — fehlende `.meta`-Dateien, Verweise auf
Assets außerhalb des Moduls, Abhängigkeiten, die in `modul.json` fehlen.
Letzteres ist der wichtigste Teil: Ein Modul, das stillschweigend etwas aus
dem Projekt mitbenutzt, läuft beim Empfänger nicht, und er sieht nicht warum.

## Wann und wie wir Export und Import prüfen

Die ehrliche Antwort zuerst: **Der einzige Beweis ist der Einbau in ein
Projekt, das nicht dieses ist.** Alles andere prüft den Export gegen sich
selbst. Deshalb drei Stufen, und jede beantwortet eine andere Frage.

### Stufe 1: Dichtheit — ohne Unity, Sekunden

`python tools/modul-pruefen.py <ordner>`

Jede GUID, die das Modul referenziert, wird ihrem Lieferanten zugeordnet.
Kommt sie nicht aus dem Modul, nicht von Unity und nicht aus einer
angemeldeten Abhängigkeit, ist sie ein **Leck**. Dasselbe für
Assembly-Verweise. Dazu: fehlende `.meta`-Dateien, in `modul.json` genannte
Kapitel und Prefabs, die es nicht gibt, und Kapitel, die kein gültiges JSON
sind.

Das ist die Prüfung, die den typischen Unity-Fehler findet: Ein Verweis auf
ein Material oder eine Schrift ist nur eine Zahl, und solange die Datei im
eigenen Projekt liegt, fällt nichts auf.

**Sie hat beim ersten Lauf etwas gefunden**, und zwar genau so einen Fall:
Das TCS-Paket trug ein Material `black.mat`, das den URP-Unlit-Shader
benutzt — damit hing das Paket heimlich an der Universal Render Pipeline,
obwohl es sich als pipeline-unabhängig ausgibt. Benutzt hat es im Paket
niemand; zwei Prefabs im *Projekt* taten es. Das Material ist jetzt dort,
wo seine Benutzer sind, und beide Pakete melden „dicht".

**Wann:** bei jeder Änderung an einem Modul. Läuft ohne Unity und ohne
Lizenz, also auch in der CI — sobald ein Modul existiert, gehört die Prüfung
in den Workflow.

### Stufe 2: Einbau — mit Unity, Minuten

`python tools/modul-pruefen.py <ordner> --probe`

Legt ein **leeres** Unity-Projekt an, trägt die angemeldeten Abhängigkeiten
ein, legt das Modul hinein, übersetzt und lässt die Tests laufen. Ein Paket
kommt als `file:`-Abhängigkeit hinein, ein Modulordner wird nach `Assets`
kopiert.

Das ist die Prüfung, die zählt. Sie beweist, dass die Stückliste vollständig
ist — denn was nicht darin steht, ist im leeren Projekt auch nicht da.

**Sie hat sofort zugeschlagen.** Die Kinematik ging durch: leeres Projekt,
Modul als `file:`-Abhängigkeit, 52 von 52 Tests bestanden. Das TCS-Paket
dagegen **übersetzte nicht** — zwei Fehler in `RuntimeContentUI.cs`: der Typ
`SVGImage` fehlte. Er kommt aus `com.unity.vectorgraphics`, das im
*Projekt*-Manifest steht, aber nicht in dem des Pakets; die Assembly
verweist per GUID darauf, und damit übersetzt es genau hier und nirgends
sonst. Jetzt deklariert.

Bemerkenswert ist, wofür der Typ gebraucht wurde: für die Felder `hkaLogo`
und `impLogo`. Ein Paket, das anderen Hochschulen angeboten werden soll, trug
zwei fest benannte Logoplätze unserer Einrichtung — und holte dafür eine
Abhängigkeit herein. Das war kein Übersetzungsfehler, sondern ein
Entwurfsfehler.

**Am 19.10. behoben, und zwar anders als zuerst gedacht.** Nicht umbenannt —
sondern die Abhängigkeit ganz entfernt. `SetBranding` nahm ohnehin schon
`Sprite`, also wurden aus den `SVGImage`-Feldern gewöhnliche `Image`-Felder;
die beiden echten `SVGImage`-Komponenten in `TCS.prefab` und `Library.prefab`
sind entfernt, der GUID-Verweis der Assembly auch. Bleibt ein Feld leer, wird
einfach kein Logo gezeigt — wer eigene will, legt ein Sprite hinein. Die
Vektorquelle des HKA/IMP-Logos liegt in `Branding~/`, einem Ordner, den Unity
nicht sieht und der deshalb keinen Importeur braucht.

Der Nebengewinn war der größere: `com.unity.vectorgraphics` ist ein
**Vorschaupaket** und verlangte Unity 6000.3.0a5 — die höchste Untergrenze im
ganzen Projekt, für zwei Logos. Vorschaupakete dürfen ihre API brechen; für
eine öffentliche Veröffentlichung ist das die falsche Art von Abhängigkeit.

**Offen dabei:** Damit erscheint das HKA/IMP-Logo nicht mehr. Ein PNG muss
hinein, und dafür fehlt auf diesem Rechner ein Rasterizer — noch offen.

Nach der Korrektur übersetzt das Paket im leeren Projekt — und meldet „0 von
0 Tests". Das ist der dritte Befund: **Das TCS-Paket hat keine eigenen
Tests.** Die Sprachtests (`TcsLanguageTests`) liegen im Projekt, nicht im
Paket. Damit beweist die Einbauprüfung dort nur, dass es übersetzt, nicht
dass es arbeitet. Regel fürs Modul: Die Tests eines Moduls gehören in das
Modul, sonst reisen sie nicht mit.

**Wann:** vor jeder Veröffentlichung eines Moduls und nach Eingriffen in
seine Abhängigkeiten. Nicht bei jedem Commit: Es kostet Minuten und braucht
eine Unity-Lizenz.

### Stufe 3: Ein Mensch, der es zum ersten Mal einbaut

Was keine der beiden Prüfungen findet: ob das Modul **benutzbar** ist. Dass
ein Prefab fehlt, eine Verdrahtung nicht offensichtlich oder eine Anleitung
unverständlich ist, merkt nur jemand, der es ohne Vorwissen versucht. Ein
Modul, das übersetzt und trotzdem niemand in Betrieb bekommt, ist nicht
modular.

**Wann:** einmal je Modul, bevor es öffentlich angeboten wird, und am besten
von jemandem, der nicht daran gebaut hat — eine studentische Arbeit ist dafür
der natürliche Anlass.

## Woran wir versionsgebunden sind

Gemessen, nicht geschätzt: gesucht wurde nach APIs mit bekanntem
Einführungszeitpunkt.

| Baugruppe | Unity mindestens | weil | Pakete |
|---|---|---|---|
| `SmartXR.Kinematics` | **2022.3** (angegeben), faktisch tiefer | nur Vektoren, Quaternionen, `Pose` | keine |
| TCS | **2022.3** | altes `FindObjectsOfType`, TMP | Newtonsoft, uGUI |
| `SmartXR.BehaviorTrees` | **2022.3** | UI Toolkit zur Laufzeit | keine |
| `SmartXR.BehaviorTrees.Ros` | 2022.3 | — | ROS-TCP-Connector **0.7.0** |
| `SmartXR.BehaviorTrees.Realvirtual` | **2023.1** | `FindObjectsByType` | realvirtual Starter |
| `SmartXR.Input` | **2023.1** | `FindObjectsByType` in vier Dateien | Input System, XRI, XR CoreUtils, TMP |
| `SmartXR.Interaction` | **2023.1** | `FindObjectsByType` | XRI |
| `SmartXR.Kinematics.Drives` | 2022.3 | UI Toolkit | realvirtual Starter |

Zwei Dinge daran sind bemerkenswert:

**Die beiden fertigen Pakete sind am wenigsten gebunden.** Die Kinematik
braucht nichts außer Unity und käme auch mit deutlich älteren Fassungen aus;
die angegebene 2022.3 ist eine vorsichtige Untergrenze, keine echte.

**Alles, was zur Szene gehört, ist auf 2023.1 gebunden** — wegen
`FindObjectsByType`, das die alte Form `FindObjectsOfType` ersetzt. Das ließe
sich mit Vorverarbeitungsschaltern senken, und ich halte das für den falschen
Handel: Das Projekt läuft auf 6000.3, Abnehmer werden auf 6000.x oder 2023.x
sein, und `#if`-Zweige für Fassungen, die niemand benutzt, kosten mehr als
sie bringen. Besser ehrlich angeben als künstlich senken.

### Renderpipeline

Keine Baugruppe hängt an URP — seit der Materialverschiebung von heute.
Das ist kein Zufall, sondern die Bedingung dafür, dass ein Modul in ein
fremdes Projekt passt: Wer ein Material mit URP-Shader mitliefert, verlangt
URP. Wer Farben im Code setzt oder UI Toolkit benutzt, verlangt nichts.

**Regel für neue Module:** kein mitgeliefertes Material mit
pipeline-gebundenem Shader. Wenn es eines braucht, gehört die Pipeline in die
Stückliste — und dann ist es kein pipeline-unabhängiges Modul mehr.

### Pakete: festgenagelt oder nicht

| Abhängigkeit | Angabe | Stand |
|---|---|---|
| ROS-TCP-Connector | `#v0.7.0` | Marke, fest |
| URDF-Importer | `#v0.5.2` | Marke, fest |
| Visualizations | ~~ohne Angabe~~ → `#v0.7.0` | heute festgenagelt |
| Flange | ~~`#upm`~~ → Commit `34040b32…` | heute festgenagelt |

Zwei der vier zeigten auf einen wandernden Stand: `visualizations` hatte
überhaupt keine Angabe, Flange zeigte auf einen **Zweig**, nicht auf eine
Marke. Beide liefern jetzt genau den Stand, der ohnehin installiert war —
inhaltlich ändert sich nichts, aber zwei Leute, die an verschiedenen Tagen
klonen, bekommen jetzt dasselbe.

Zur Einordnung: `packages-lock.json` ist versioniert und hielt die Commits
schon vorher fest. Die Reproduzierbarkeit hing damit an einer einzigen Datei;
wer sie löscht oder Unity neu auflösen lässt, bekam etwas anderes. Jetzt
steht die Absicht an beiden Stellen.

### Die ROS-Seite

| Was | Bindung |
|---|---|
| ROS-Fassung | `ROS_DISTRO` in `.env` — eine Stelle, Humble, Jazzy geprüft |
| BehaviorTree.CPP | **v4** — die v3-Schnittstelle ist anders, `Groot2Publisher` gibt es dort nicht |
| MoveIt-Parameter | fassungsgebunden, siehe `tools/roboter-nach-ros.py --distro` |
| `ros_tcp_endpoint` ↔ Unity-Connector | müssen **beide 0.7.0** sein, das Protokoll ist versioniert |

Das letzte Paar ist die engste Bindung im ganzen Projekt: Die Brücke zwischen
Unity und ROS besteht aus zwei Hälften, die zueinander passen müssen, und
beide sind seit Jahren nicht mehr veröffentlicht worden.
