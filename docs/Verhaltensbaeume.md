# Verhaltensbäume: Abläufe bauen und ausführen

Stand: 18.10.2026

Bis hierher konnte die Szene einzelne Befehle an ROS schicken: fahre dorthin,
führe die geplante Bahn aus. Ein **Ablauf** — „warte auf das Teil, greife,
lege ab, von vorn" — musste in Unity nachgebaut werden. Genau das wollten wir
nicht: ein nachgeahmtes Roboterprogramm, das nur in dieser Szene existiert.

Jetzt läuft stattdessen ein echter Verhaltensbaum in **BehaviorTree.CPP**, der
Bibliothek, mit der auch in der Industrie Roboter- und Serviceabläufe
beschrieben werden. Gebaut wird der Ablauf in der Szene, ausgeführt im
ROS-Stapel, und der Zustand jedes Schritts kommt zurück in die Anzeige.

## Die Lizenzfalle, und wie wir sie umgehen

**Groot2 ist der grafische Editor zu BehaviorTree.CPP — und kommerziell.**
Hätten wir ihn zur Voraussetzung gemacht, hätten wir dieselbe Abhängigkeit
wieder eingebaut, die wir bei realvirtual Professional gerade abgelegt haben.

Der Ausweg ist das Austauschformat. BehaviorTree.CPP liest und schreibt ein
offenes XML, und genau dieses XML erzeugt unsere Oberfläche. Damit gilt:

- Die Ausführung läuft in **BehaviorTree.CPP** (MIT-Lizenz), im Container.
- Bearbeitet wird in der **Unity-Oberfläche**, die zum Projekt gehört.
- **Groot2 ist Zuschauer**: Wer es hat, legt sich auf Port 1667 des Containers
  und liest den laufenden Baum live mit. Dieselben Dateien kann es öffnen und
  bearbeiten. Wer es nicht hat, merkt nichts davon.

Kein Zwang, aber Anschluss — und das Format ist der Teil, auf den es ankommt.

## Aufbau

```
  Unity-Szene                         ROS 2 im Container
  ┌───────────────────────┐           ┌──────────────────────────┐
  │ BtEditorPanel         │  XML      │ smartxr_bt/bt_server     │
  │  Bausteine anklicken  ├──────────►│  BehaviorTree.CPP        │
  │  Start / Stop         │ Befehle   │   MoveToJoints ──────────┼──► /unity_joint_goal
  │  Zustand je Schritt   │◄──────────┤   MoveToPose   ──────────┼──► /unity_waypoints
  └─────────┬─────────────┘  Zustand  │   CheckSignal / SetSignal│
            │                         └──────────┬───────────────┘
            │ Signale                            │ Monitor 1667
  ┌─────────▼─────────────┐                      ▼
  │ Sensoren in der Szene │                   Groot2 (optional)
  │  realvirtual-Sensor   │
  │  oder Auslösebereich  │
  └───────────────────────┘
```

Die Bewegungsknoten benutzen bewusst **die Topics, die der Stapel schon fahren
kann**. Der Baum fügt eine Ablaufebene hinzu, ohne die geprüfte
Bewegungskette (MoveIt, Bahnausführer, Controller) anzutasten.

## Ohne Docker, ohne realvirtual

Beides ist absichtlich nicht Voraussetzung:

| Fehlt | Was passiert |
|---|---|
| ROS-Stapel | Das Panel rechnet den Ablauf selbst (`LocalBtRunner`). Reihenfolge, Notnagel, Wiederholung, Bedingungen und Signale verhalten sich wie drüben. Nur Bewegungsknoten brauchen ein Ziel in der Szene. |
| realvirtual | Sensoren kommen über `BtColliderSignal` — ein Auslösebereich mit einem Namen. Mehr braucht es nicht. |
| beides | Der Ablauf läuft, die Anzeige arbeitet, Bewegungen scheitern mit Hinweis. Zum Lernen, wie ein Baum arbeitet, genügt das. |

Das Panel schaltet von selbst auf ROS um, sobald der Server sich meldet, und
zurück, wenn er wegbleibt. Von Hand geht es auch.

## Signale: der eine Begriff, der alles verbindet

Ein Ablauf kennt keine Sensoren, keine Antriebe, kein realvirtual. Er kennt
**Signale mit Namen**:

- `WaitForSignal signal="teil_da"` wartet, bis irgendwer `teil_da` auf wahr
  setzt.
- `SetSignal signal="greifer" value="true"` setzt ein Stellsignal.

Wer das Signal liefert, ist dem Ablauf gleichgültig:

| Quelle | Baustein | Richtung |
|---|---|---|
| realvirtual-Sensor (`Sensor.Occupied`) | `RealvirtualSignalBridge` | Anlage → Ablauf |
| realvirtual-Eingang (`PLCInputBool`) | `RealvirtualSignalBridge` | Anlage → Ablauf |
| realvirtual-Ausgang (`PLCOutputBool`) | `RealvirtualSignalBridge` | Ablauf → Anlage |
| Auslösebereich in Unity | `BtColliderSignal` | Szene → Ablauf |
| ROS (`/smartxr/signal/<name>`) | `RosBtBackend` | beide Richtungen |

Zur Richtung bei realvirtual: Im Ablauf ist der Verhaltensbaum die
**Steuerung**. Ein `PLCOutput` kommt von der Steuerung, ein `PLCInput` geht zu
ihr — wer das verwechselt, baut einen Ablauf, der sich selbst zuhört.

### Eine Falle: der Signalweg braucht einen Takt

Ein Signal geht über ein Topic. Wer **Signal setzen** und **Signal prüfen**
unmittelbar hintereinander in eine Reihenfolge hängt, bekommt beim ersten
Durchlauf einen Fehlschlag — die Meldung ist noch nicht zurück. Richtig ist
**Auf Signal warten**: Der Baustein wartet, bis der Wert ankommt.

Seit dem 13.11. abonniert der Server alle Signale, die der Baum nennt, schon
beim Laden und nicht erst beim ersten Lesen. Einen Wert, den Unity **vor**
dem Abonnement gesendet hat, bekommt er trotzdem nicht: Die Unity-Brücke
veröffentlicht immer flüchtig (volatile), und ein nachträglich zustellendes
Abonnement wäre damit nicht verträglich. Deshalb wiederholt `RosBtBackend`
alle Signale einmal je Sekunde.

Dasselbe gilt sinngemäß in Unity: Dort ist der Weg kürzer (`BtSignals` meldet
sofort), aber ein Ablauf, der sich auf die schnelle Variante verlässt, läuft
dann nur in Unity und nicht in ROS. Lieber von Anfang an warten.

## Bausteine

| Baustein | Art | Was er tut |
|---|---|---|
| Reihenfolge (`Sequence`) | Steuerung | Kinder von oben nach unten, Abbruch beim ersten Fehlschlag |
| Notnagel (`Fallback`) | Steuerung | Kinder der Reihe nach, bis eines gelingt |
| Wiederholen (`Repeat`) | Dekorator | Wiederholt sein Kind, `-1` heißt endlos |
| Umkehren (`Inverter`) | Dekorator | Dreht Erfolg und Fehlschlag um |
| Gelenkziel fahren (`MoveToJoints`) | Aktion | Alle Achsen auf Winkel, geplant in ROS |
| Pose anfahren (`MoveToPose`) | Aktion | Werkzeugpunkt auf eine Lage, Rückwärtsrechnung in MoveIt |
| Warten (`Wait`) | Aktion | Hält eine Zeit an |
| Auf Signal warten (`WaitForSignal`) | Aktion | Wartet auf einen Sensor, mit Abbruchzeit |
| Signal prüfen (`CheckSignal`) | Bedingung | Fragt ab, ohne zu warten |
| Signal setzen (`SetSignal`) | Aktion | Setzt ein Stellsignal |

Eigene Knoten kommen in `bt_server.cpp` dazu und werden in `BtCatalog`
nachgetragen; dann erscheinen sie in der Oberfläche.

## Schnittstelle

| Topic | Typ | Richtung |
|---|---|---|
| `/smartxr/bt_tree` | `std_msgs/String` | Unity → Server: XML, ersetzt den laufenden Baum |
| `/smartxr/bt_command` | `std_msgs/String` | Unity → Server: Befehle, siehe unten |
| `/smartxr/bt_status` | `std_msgs/String` | Server → Unity: JSON mit Zustand je Knoten, mindestens einmal je Sekunde |
| `/smartxr/motion_done` | `std_msgs/Bool` | Planer oder Bahnausführer → Server: fertig, und ob es glückte |
| `/smartxr/execute_trajectory` | `trajectory_msgs/JointTrajectory` | Server → Bahnausführer: die für einen Bewegungsknoten geplante Bahn, sofort ausführen |
| `/smartxr/cancel_motion` | `std_msgs/Bool` | Server → Bahnausführer und Planer: Bewegungsknoten angehalten, Auftrag abbrechen |
| `/smartxr/signal/<name>` | `std_msgs/Bool` | beide Richtungen |

Befehle auf `/smartxr/bt_command` (seit 13.11.):

| Befehl | Wirkung |
|---|---|
| `start` | laufen lassen; nach `pause` geht es an derselben Stelle weiter |
| `pause` | Takt anhalten, der Baum bleibt stehen, wo er ist |
| `tick` | genau ein Tick, danach pausiert (Knopf "Step" der Schau) |
| `tick_rate <hz>` | Takt ändern (Knopf "Slow ticks": 2 statt 20) |
| `stop` | anhalten und den Baum zurücksetzen (`haltTree`) |
| `reset` | wie `stop`, dazu alle Zustände leeren |
| `set_time <s>` | nur mit Parameter `test_clock:=true`: Uhr für Wartezeiten stellen (Prüfstand) |

Der Zustand trägt je Knoten `status` (jetzt) und `result` (`SUCCESS` oder
`FAILURE`, falls der Knoten in diesem Tick fertig wurde, sonst leer). Das
zweite Feld braucht es, weil BehaviorTree.CPP fertige Kinder oft im selben
Tick wieder auf `IDLE` setzt: Eine gescheiterte Bedingung vor einem
Ersatzweg wäre sonst nie zu sehen. Dazu kommen `paused` und
`motion_halts` (wie oft eine laufende Bewegung angehalten wurde).

Der Zustand ist absichtlich JSON in einem String und keine eigene Nachricht:
Eine eigene Nachrichtendefinition müsste für Unity übersetzt werden, und das
ist für eine Anzeige unverhältnismäßig.

Die Quittung `motion_done` trägt **zwei** Angaben in einem Bool: dass die
Bewegung beendet ist, und ob sie glückte. Dadurch scheitert ein Ablauf sofort,
wenn der Controller einen Auftrag ablehnt oder der Planer keine Bahn findet,
statt erst nach 30 Sekunden Zeitüberschreitung.

**Der Weg einer Bewegung aus dem Baum** (seit 13.11.): `MoveToJoints`
schickt das Ziel auf `/unity_joint_goal` und merkt sich, dass es auf eine
Bahn wartet. `unity_planner` plant (nur planen, `plan_only`) und
veröffentlicht die Bahn auf `/unity_planned_trajectory`. Der Server reicht
genau diese eine Bahn an `/smartxr/execute_trajectory` weiter, der
Bahnausführer fährt sie sofort und quittiert. Der Weg von Hand aus Unity
(Bahn ansehen, dann "Ausführen" auf `/unity_execute_trajectory`) bleibt
daneben unverändert.

Vorher fehlte das: Der Ausführer wartete auf `/unity_execute_trajectory`,
das der Baum nie schickte, und jede Bewegung scheiterte nach 30 Sekunden.
Dabei fiel ein zweiter Fehler auf: Der Planer schickte MoveIt einen Auftrag
"planen **und** ausführen". Der Arm fuhr also schon beim Planen, auch im
Ablauf von Hand vor dem Druck auf "Ausführen", und der Ausführer fuhr
dieselbe Bahn danach ein zweites Mal.

## Einrichten

**Im Container** kommt der Server mit dem Stapel hoch (`sim_bringup.launch.py`
startet `smartxr_bt/bt_server`). Das Abbild braucht einmal einen Neubau, weil
`ros-humble-behaviortree-cpp` dazugekommen ist:

```powershell
cd SMART-XR-Docker\v4
docker compose build
docker compose up -d
```

Einzelheiten in [Docker.md](Docker.md).

**In der Szene**: ein GameObject mit `UIDocument` (PanelSettings eintragen,
wie bei den übrigen Bedienfeldern) und `BtEditorPanel`. Für ROS zusätzlich
`RosBtBackend` irgendwo in die Szene. Für Bewegungen in Unity ohne ROS ein
`IBtMotionTarget` am Feld eintragen.

**Groot2** (optional): Verbindung auf den Host, Port 1667. Der Server legt den
Monitor automatisch an, sobald ein Baum geladen ist; fehlt die Bibliothek
dafür, läuft alles ohne Monitor weiter und sagt es im Protokoll.

## Was geprüft ist

- **ROS-Paket**: übersetzt und installiert im Container (`colcon build`,
  BehaviorTree.CPP v4 aus den Humble-Paketen).
- **Unity**: Tests zu XML-Erzeugung (Kopf, Verschachtelung, Attribute,
  Maskierung von Sonderzeichen, eindeutige Namen) und zu den Ablaufregeln des
  lokalen Läufers (Reihenfolge bricht ab, Notnagel nimmt den zweiten Weg,
  Umkehren dreht, Bewegung ohne Ziel scheitert mit Hinweis, unbekannter
  Baustein scheitert statt zu schweigen).

**Selbsttest**: `ros2 run smartxr_bt selbsttest.py` schickt bei laufendem
Stapel einen kleinen Baum, startet ihn und liest den Zustand mit — ohne Unity
und ohne Roboter. Läuft er durch, ist die ROS-Seite in Ordnung, und man kann
in Unity weitersuchen. Genau diese Frage stellt sich sonst jedes Mal zuerst.

Er läuft durch: Baum empfangen, gestartet, Signal gesetzt, Signal empfangen,
Ablauf erfolgreich beendet, fünf Zustandsmeldungen. Und er hat sich gleich
bezahlt gemacht — beim ersten Lauf stürzte der Server beim ersten Takt ab,
weil der gemeinsame Zusammenhang den Knotenzeiger nicht gesetzt bekam. Von
außen sah das aus wie „Unity sendet nicht": Der Baum kam an, der Zustand
blieb auf `idle`, `tick` auf 0. Ohne den Selbsttest hätte die Suche in der
Szene begonnen.

**Prüfstand gegen BehaviorTree.CPP** (13.11.): `smartxr_bt/test/equivalence.py`
spielt dieselben goldenen Spuren, mit denen die Unity-Tests den lokalen
Läufer prüfen (`BehaviorTrees.Tests/Equivalence/*.json`), gegen die echte
Bibliothek ab: Tick für Tick über den Befehl `tick`, mit gestellter Uhr,
Signalen vor jedem Tick und eingespielten Bewegungsquittungen statt MoveIt.
Ergebnis: alle sechs Fälle, 19 Ticks, ohne Abweichung. Dass der Prüfstand
Abweichungen auch findet, ist mit absichtlich falschen Erwartungen
gegengeprüft (Knotenzustand, Anhalten, Wartezeit). Aufruf aus
`SMART-XR-Docker/v4`, bei gebautem Abbild:

```
docker compose run --rm --no-deps -v "../../SMARTXR-Unity/Assets/SmartXR.Module.BehaviorTrees/BehaviorTrees.Tests/Equivalence:/cases:ro" sim bash -lc "source /ws/install/setup.bash && python3 /ws/src/smartxr_bt/test/equivalence.py /cases -q"
```

**Bewegung aus dem Baum, am laufenden Stapel**: `smartxr_bt/test/motion_check.py`
schickt zwei `MoveToJoints`, startet und prüft Ende und `/joint_states`.
Ergebnis: Erfolg nach 1,6 s, beide Ziele erreicht. Mit `--unreachable`
(Pose 5 m entfernt) scheitert der Baum nach 1,1 s, der Arm bleibt stehen.

**Noch nicht geprüft**: der Durchlauf aus der Szene in der Brille.

## Grenzen

- Die Oberfläche kennt eine Hierarchie, aber kein Ziehen und Fallen; sortiert
  wird mit den Pfeiltasten. Für einen Lehrablauf mit einem Dutzend Schritten
  reicht das, für mehr nimmt man die Datei und Groot2.
- Keine Blackboard-Variablen. Werte stehen direkt im Baustein. Das ist eine
  bewusste Vereinfachung — Blackboards sind der nächste Schritt, wenn Abläufe
  Ergebnisse weitergeben müssen.
- Ein Baum je Server. Mehrere parallele Abläufe sind nicht vorgesehen.
- `pause` (Knopf "Stop") hält nur den Takt an; eine laufende Bahn fährt dann
  zu Ende. Wird dagegen ein Bewegungsknoten **angehalten** (`stop`, `reset`,
  ein reaktiver Elternknoten), schickt der Server `/smartxr/cancel_motion`:
  Der Ausführer bricht den Auftrag am Regler ab, der Arm bleibt stehen und
  hält die Stellung, und weder Ausführer noch Planer melden für den
  abgebrochenen Auftrag noch etwas. Gemessen am 14.11.: Stillstand 0,1 s nach
  dem Anhalten, die nächste Bewegung gelingt (`motion_check.py --halt`).
