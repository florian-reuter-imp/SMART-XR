# Tastenbelegung — Gesamtübersicht

Stand: 21.09.2026. Erstellt, weil sich Bedienungen im XR-Simulator
überlagern.

> **Nachtrag:** Der XR-Simulator ist inzwischen aus allen drei Final-Szenen
> entfernt; die Simulator-Konflikte unten bestehen nur noch, wenn man ihn
> für Desktop-Tests wieder hereinholt. Außerdem liest realvirtual in
> Scene2 und Scene3 über seinen `FirstPersonController` Pfeile und WASD
> mit.

## Warum es überhaupt kollidiert

Im Projekt laufen **zwei Eingabesysteme gleichzeitig**
(`activeInputHandler: 2`, also „Both"):

| System | Wer nutzt es |
|---|---|
| Neues Input System | XR Interaction Simulator, XR Interaction Toolkit |
| Altes `Input.GetKey` | sämtlicher eigener Code (10 Skripte) |

Beide lesen dieselbe Tastatur, und **keines weiß vom anderen**. Drückt man
eine Pfeiltaste, bekommen sie beide den Tastendruck: Der Simulator dreht
die Kamera, und gleichzeitig bewegt unser Code sein Ziel. Genau der
beobachtete Effekt.

Es gibt keine Rangfolge und keine Fokusprüfung — das lässt sich nicht
konfigurieren, sondern nur durch eine der Maßnahmen weiter unten lösen.

## Woher der Simulator kommt

**Nicht aus den Projekteinstellungen.** In
`Assets/XRI/Settings/Resources/XRDeviceSimulatorSettings.asset` steht
`m_AutomaticallyInstantiateSimulatorPrefab: 0` — die automatische
Erzeugung ist aus.

Der Simulator liegt stattdessen **als Prefab-Instanz in jeder der drei
Final-Szenen**, unter dem Namen „XR Interaction Simulator" und aktiv. Das
ist ein zweiter, davon völlig unabhängiger Weg. Quelle ist das Sample
`XR Interaction Simulator` des XR Interaction Toolkit.

Zum Abschalten genügt es, das Objekt in der Szene zu deaktivieren oder zu
löschen. Die Projekteinstellung ändert daran nichts.

## Was der Simulator belegt

Aus den drei Aktionsdateien des Samples.

### Simulator-Steuerung

| Taste | Funktion |
|---|---|
| **Pfeiltasten** | Gerät/Kopf drehen |
| **W, S** | vor/zurück |
| **A, D** | links/rechts |
| **Q, E** | hoch/runter |
| **Umschalt** | linkes Gerät ansprechen |
| **Leertaste** | Schnellaktion ausführen |
| **Tab** | Gerät wechseln |
| **R** | zurücksetzen |
| **H** | Kopf steuern |
| **[ , ]** | linke/rechte Hand steuern |
| **X** | Aktionsmenü |
| **Y** | Auswahlmenü |
| **V, C, Z** | Achse festhalten (x, y, z) |
| **`** | Schnellaktion wechseln |
| **9, 0** | Achsenziel umschalten |
| Maus | Blick, Klick, Rad |

### Controller-Tasten

| Taste | Funktion |
|---|---|
| **1, 2** | Primär-/Sekundärtaste |
| **3, 4** | Achsklick |
| **5, 6, 7, 8** | Berührung |
| **I, J, K, L** | 2D-Achse |
| **G** | Griff |
| **T** | Auslöser |
| **M** | Menü |
| **Q, E** | ruhende Hand |

### Handgesten

| Taste | Geste |
|---|---|
| **P** | Faust |
| **K** | greifen |
| **O** | öffnen |
| **M** | Pinzette |
| **N** | tippen |
| **L** | Daumen |
| **-** | Ruhe |

## Was unser Code belegt

| Skript | Tasten |
|---|---|
| `FeatureController` | ~~A, D, W, S, Q, E, Pfeiltasten, Umschalt, Bild↑/↓, Leertaste, Tab, X~~ → Ziffernblock, Bild↑/↓, Eingabe, Punkt, Komma (Karte `Feature`) |
| `FeatureManager` | F1–F6 (Karte `Global`) |
| `FrameVisualizer` | ~~0–6~~ → über `FeatureController` |
| `IKBranchVisualizer` | ~~Pfeiltasten, B, Umschalt, Bild↑/↓~~ → über `FeatureController` |
| `JacobianVisualizer` | ~~1–6, R, T~~ → über `FeatureController` |
| `TargetPoseGizmo` | ~~I, J, K, L, O, U, Ziffernblock, Eingabe~~ → eigenes Feature F7 |
| `URDFvsDHVisualizer` | ~~1–6~~ → über `FeatureController` |
| `RuntimeRobotSpawner` | ~~G~~ → F9 |
| `RunTimeIKTargetPrefabSpawner` | keine — die Abfragen sind auskommentiert, die Bedienung läuft über XR |
| `RuntimeMoveGizmo` | ~~Esc, L~~ → Karte `Bahnbau` |

## Die Konflikte

Fast alles, was unser Code benutzt, ist auch vom Simulator belegt:

| Taste | Simulator | unser Code |
|---|---|---|
| **Pfeiltasten** | Gerät drehen | `FeatureController`, `IKBranchVisualizer` |
| **W, A, S, D** | bewegen | `FeatureController` |
| **Q, E** | hoch/runter | `FeatureController` |
| **Umschalt** | linkes Gerät | `FeatureController`, `IKBranchVisualizer`, `TargetPoseGizmo` |
| **Leertaste** | Schnellaktion | `FeatureController` |
| **Tab** | Gerät wechseln | `FeatureController` |
| **X** | Aktionsmenü | `FeatureController` |
| **1–6** | Controller-Tasten | `FrameVisualizer`, `JacobianVisualizer`, `URDFvsDHVisualizer` |
| **R** | zurücksetzen | `JacobianVisualizer`, `RunTimeIKTargetPrefabSpawner` |
| **T** | Auslöser | `JacobianVisualizer`, `RunTimeIKTargetPrefabSpawner` |
| **I, J, K, L** | 2D-Achse / Gesten | `TargetPoseGizmo`, `RuntimeMoveGizmo` |
| **O** | Hand öffnen | `TargetPoseGizmo`, `RunTimeIKTargetPrefabSpawner` |
| **P** | Faust | `RunTimeIKTargetPrefabSpawner` |
| **G** | Griff | `RuntimeRobotSpawner` |

**Konfliktfrei sind nur:** F1–F6, Bild↑/Bild↓, Ziffernblock, Eingabe,
Esc, B, U, 0.

Zusätzlich kollidieren zwei unserer eigenen Skripte miteinander:
`FeatureController` und `IKBranchVisualizer` lesen **beide** die
Pfeiltasten direkt. Der `FeatureController` hat eigentlich eine
Fokusverwaltung (`IControllableFeature`, nur das fokussierte Feature
bekommt Eingaben) — der `IKBranchVisualizer` umgeht sie.

## Was man dagegen tun kann

### A — Simulator aus den Szenen nehmen (empfohlen als Erstes)

Das Objekt „XR Interaction Simulator" aus den drei Final-Szenen löschen
und nur bei Bedarf wieder hereinziehen. Am elegantesten: die
Projekteinstellung `m_AutomaticallyInstantiateSimulatorPrefab` auf 1
setzen und `m_AutomaticallyInstantiateInEditorOnly` auf 1 lassen — dann
erzeugt Unity ihn nur im Editor und nur an einer Stelle konfigurierbar,
statt dreimal in Szenen verstreut.

Löst das Problem für den Betrieb mit echter Brille vollständig, denn dort
braucht man den Simulator ohnehin nicht.

### B — Eigene Eingaben hinter eine Zusatztaste legen

Alle eigenen Abfragen nur auswerten, wenn z. B. die linke Alt-Taste
gehalten wird. Wenig Aufwand (eine Abfrage je Skript), aber umständlich
zu bedienen.

### C — Eigene Eingaben ins neue Input System überführen

Eine `.inputactions`-Datei für unsere Funktionen, dann sind alle
Belegungen an einer Stelle sichtbar und umlegbar, und die Aktionskarte
des Simulators lässt sich abschalten, solange unsere aktiv ist. Das ist
die saubere Lösung und betrifft zehn Skripte.

### D — Fokusverwaltung durchsetzen

Der `IKBranchVisualizer` sollte die Pfeiltasten nicht direkt lesen,
sondern wie die anderen Features über `IControllableFeature.OnDirection`
vom `FeatureController` versorgt werden. Behebt den hausgemachten
Konflikt unabhängig vom Simulator.

## Hinweis zur Pflege

Diese Übersicht ist von Hand erstellt und veraltet, sobald jemand eine
Taste ändert. Sie ließe sich aus dem Quelltext erzeugen (ein
Editor-Werkzeug, das nach `KeyCode.` sucht und die Tabelle schreibt) —
sinnvoll, sobald die Belegung stabil ist.
