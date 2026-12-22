# ROS-Stapel für den SO-101

Der Container unter `SMART-XR-Docker/v4` liefert die Steuerung, die Unity
sonst nachahmen müsste: echte Gelenkgrenzen, echte Bahninterpolation, echte
Reglerkette. Dieselbe Kette trägt später den wirklichen Roboter.

## Starten

```
cd SMART-XR-Docker/v4
docker compose build                 # Abbild samt Arbeitsbereich bauen
docker compose up -d                 # Simulation starten
docker compose logs -f sim           # mitlesen
docker compose --profile "*" down    # beenden
```

`sim` bietet den Unity-Endpunkt auf Port 10000 an. RViz über noVNC auf Port
6080 kommt mit `docker compose --profile gui up -d` dazu (Dienst
`test_gui`). Die Anleitung für Nutzer, auf Englisch, steht in
[Docker.md](Docker.md).

### Arbeitsbereich bauen

Seit dem 13.11. steckt der Arbeitsbereich im Abbild: Die Stufe `runtime` des
Dockerfiles kopiert `ws/src`, installiert die rosdep-Abhängigkeiten (ohne
`-r`, ein unbekannter Schlüssel bricht den Bau ab) und baut mit `colcon`.
Ein frischer Klon braucht also nur `docker compose build`. Das Basisabbild
ist mit Digest festgeschrieben.

Wer an den Paketen arbeitet, nimmt die Entwicklungsfassung mit
Bind-Mount: `docker compose -f compose.yaml -f compose.dev.yaml up`. Dort
baut `build_ws` den Arbeitsbereich `./ws` wie bisher neu und beendet sich,
danach startet `sim` aus diesem Bau.

Der frühere Schlüssel `ament_python` als `buildtool_depend` in drei
Paketmanifesten war kein rosdep-Schlüssel; er ist entfernt, und
`--skip-keys` ist damit überflüssig.

## Der Weg einer Bewegung

| Schritt | Thema / Aktion | Wer |
|---|---|---|
| Ziel aus der Szene | `/unity_waypoints` (`PoseArray`, Rahmen `base`) | `UnityWaypointSender` |
| Auslösen | `/unity_start_planning` (`Bool`) | `UnityPlanningTrigger` |
| Gelenkwinkel zum Ziel | `/compute_ik` | `unity_planner` → MoveIt |
| Bahn planen | `/move_action` | `unity_planner` → MoveGroup |
| Bahn veröffentlichen und anzeigen | `/unity_planned_trajectory` (`JointTrajectory`) | `unity_planner` → Unity und Executor |
| Ausführung anfordern | `/unity_execute_trajectory` (`Bool`) | `UnityExecuteTrigger` → `so101_trajectory_executor` |
| Bahn an Regler senden | `/arm_controller/follow_joint_trajectory` | Executor, erst nach Ausführungsanforderung |
| Rückmeldung | `/joint_states`, 10 Hz | `joint_state_broadcaster` → Unity |

## SO-101 in Unity anzeigen

In der Showcase-Szene verbindet sich `ROSConnection` mit `127.0.0.1:10000`.
Station 12 lädt `SO101Articulation` aus
`Assets/SmartXR.Showcase/Resources/SO101Articulation.prefab` und folgt den
Gelenkwerten aus `/joint_states`. Die Zuordnung erfolgt über die
URDF-Gelenknamen `1` bis `6`; ROS bleibt die Zustandsquelle, Unity stellt die
empfangenen Werte dar.

Diese Variante wurde frisch aus der V4-URDF importiert; das bisherige
`so101.prefab` bleibt unangetastet. Der Vergleich ergab dieselben sechs
beweglichen Gelenke, dieselben Gelenkgrenzen und 25 Meshes. Neu ist der feste
`tcp`-Frame unter dem Greifer. Damit umfasst die Kette bis zum TCP fünf
Gelenke; Gelenk 6 bewegt weiterhin den Greifer. Das neue Prefab enthält keine
realvirtual-Komponenten.

Für diese Darstellung werden die Unity-Articulation-Bodies direkt gestellt.
Die Articulation-Drives werden vor der ROS-Rückführung für Positionsregelung
vorbereitet. RViz läuft separat im Dienst `test_gui` unter
`http://localhost:6080/`.

In Station 12 lassen sich Wegpunktmarker setzen und mit dem XR-Controller
greifen. „Wegpunkte senden“ überträgt ihre Posen, „Planung anstoßen“ fordert
MoveIt an. Der Planer verwendet derzeit nur den **letzten** gesendeten
Wegpunkt als Ziel; mehrere Marker werden noch nicht als Zwischenpunkte einer
Bahn abgefahren. Eine empfangene Trajektorie wird zunächst nur angezeigt und
gespeichert. Erst „Trajektorie ausführen“ sendet `/unity_execute_trajectory`;
danach übergibt der Executor die gespeicherte Bahn an den Arm-Controller.
Die anschließenden `/joint_states` führen das Modell in Unity nach.

Nach Änderungen am Python-Executor muss der laufende `sim`-Prozess neu
gestartet werden, damit er den geänderten Code lädt.

## Was am 17.10. repariert wurde

Vorher kam keine Bewegung zustande; vier Dinge standen im Weg.

**Der Planer starb beim ersten Auftrag.** `unity_planner_node.py` rief
`rclpy.spin_until_future_complete` mitten in einem Subscription-Callback auf.
Der Executor wartete damit auf sich selbst: Nach „Calling IK for goal pose"
kam nichts mehr, auch kein weiterer Wegpunkt wurde noch angenommen. Die
IK läuft jetzt über einen Done-Callback, wie der MoveGroup-Aufruf daneben.
Dazu bekommt die Anfrage den aktuellen Gelenkzustand als Startwert — sonst
meldete MoveIt „Found empty JointState message".

**Es war kein Regler geladen.** Die Spawner für `arm_controller` und
`gripper_controller` hingen an `use_fake`, und `.env` setzt `true`.
`/arm_controller/follow_joint_trajectory` hatte dadurch null Server bei zwei
Clients. Die Regler starten jetzt immer; die Hardware dahinter ist ohnehin
nachgeahmt. `use_fake` bleibt als Argument für den späteren Umschalter auf
echte Hardware.

**Der Ausführer sprach den falschen Regler an** (`joint_trajectory_controller`
statt `arm_controller`) und wartete ohne Zeitgrenze im Callback — die erste
Bahn hätte ihn dauerhaft blockiert. Jetzt mit Zeitgrenze, Fehlermeldung und
Rückmeldung über Annahme und Abschluss. Außerdem hört er auf
`/unity_execute_trajectory`; dieses Thema hatte vorher keinen Empfänger.

**Unity schickte keine Ziele.** `UnityWaypointSender.cs` war vollständig
auskommentiert. Neu geschrieben, mit der Umrechnung Unity → Roboterfuß →
ROS-Konvention (`To<FLU>()`).

Die damalige Gegenprobe am laufenden Stapel ergab: Ziel senden, auslösen — IK
gelöst, Bahn mit 9 Punkten geplant, vom Regler angenommen, `error_code=0`,
Gelenke bewegt. Sie stammt noch aus dem Ablauf, in dem eine empfangene Bahn
sofort ausgeführt wurde. Die unten beschriebene Trennung zwischen Planung und
Ausführung muss nach Neustart des `sim`-Prozesses erneut geprüft werden.

## Die fünf Gelenke

| Gelenk | Achse | Wirkung |
|---|---|---|
| 1 | senkrecht | dreht die Arbeitsebene |
| 2, 3, 4 | waagerecht, zueinander parallel | Nicken in dieser Ebene |
| 5 | Werkzeugachse | Rollen |
| 6 | — | Greifer |

Daraus folgt: Erreichbar sind **Position (3) + Nicken (1) + Rollen (1)**. Die
Gierung des Werkzeugs lässt sich nicht frei wählen, sie ergibt sich aus der
Lage des Ziels, weil Gelenk 1 die ganze Ebene auf den Punkt ausrichtet.

Eine vollständige 6D-Pose ist deshalb nicht lösbar — KDL antwortete darauf
mit `-31` (keine Lösung). In `kinematics.yaml` steht jetzt
`position_only_ik: True`. Das macht die Kette lauffähig, lässt die
Ausrichtung des Greifers aber offen. Wer sie mitbestimmen will, rechnet die
Gelenkwinkel in Unity und schickt ein Gelenkziel statt einer Pose.

## Noch offen

- **Echte Hardware.** `so101_ros2_control.xacro` nutzt fest
  `fake_components/GenericSystem`. Für den wirklichen Arm fehlt eine
  Hardware-Schnittstelle zum Feetech-Servobus, eingebunden über eine
  Fallunterscheidung an `use_fake`.
- **Reglerfrequenz.** `update_rate: 10` Hz ist für flüssige Bewegung grob.
- **Beim Veröffentlichen beachten:** Ohne `VNC_PASSWORD` läuft der
  VNC-Zugang ohne Anmeldung. Compose bindet die Ports standardmäßig an
  `127.0.0.1`; wer `BIND` auf eine Netzwerkschnittstelle setzt, muss ein
  VNC-Passwort setzen. Der Unity-Endpunkt auf Port 10000 hat keine
  Authentifizierung und darf ebenfalls nicht ungeschützt ins Netz exponiert
  werden.

## Verhaltensbäume (neu am 18.10.)

Dem Stapel ist das Paket `smartxr_bt` hinzugekommen: ein Server, der Abläufe
mit BehaviorTree.CPP ausführt. Er startet mit `sim_bringup.launch.py` mit.

Was dabei zu wissen ist:

- Das Abbild braucht einen Neubau (`docker compose build`), weil
  `ros-humble-behaviortree-cpp` in den Dockerfile aufgenommen wurde.
- Port **1667** ist jetzt veröffentlicht. Darauf kann Groot2 einen laufenden
  Baum mitlesen; nötig ist es nicht.
- Der Bahnausführer veröffentlicht neu `/smartxr/motion_done` — damit weiß ein
  Bewegungsknoten im Baum, wann er fertig ist und ob es glückte. Vorher gab es
  keine Quittung; ein Ablauf hätte blind warten müssen.

Die vollständige Beschreibung steht in [Verhaltensbaeume.md](Verhaltensbaeume.md).

## Welche ROS-Fassung, und warum (18.10.2026)

Der Stapel läuft auf **Humble**. Im Projekt steht nirgends, warum — es war
die LTS-Fassung, als der Stapel entstand, und die Unity-Brücke ist darauf
ausgelegt. Das ist kein guter Grund mehr:

| Fassung | Erschienen | Ende der Pflege |
|---|---|---|
| Humble Hawksbill | Mai 2022 | **Mai 2027** |
| Jazzy Jalisco | Mai 2024 | Mai 2029 |
| Kilted Kaiju | Mai 2025 | Dezember 2026 |
| Lyrical Luth | Mai 2026 | Mai 2031 |

**Humble hat noch rund sieben Monate.** Für ein Projekt, dessen erklärtes
Ziel langfristige Weiterverwendbarkeit ist, ist das die falsche Grundlage —
wer den Stapel 2028 nachbaut, bekommt keine Pakete mehr.

### Die Entscheidung

**Ziel ist Jazzy**, nicht Lyrical. Jazzy ist seit zweieinhalb Jahren LTS,
MoveIt und ros2_control sind dort eingefahren, und die Pflege reicht bis
2029. Lyrical ist fünf Monate alt; für ein Lehrsystem, das verlässlich
laufen soll, ist das zu frisch.

**Aber nicht sofort.** Der Grund ist nicht Bequemlichkeit, sondern ein
konkretes Risiko: Die Verbindung zu Unity läuft über
`ros_tcp_endpoint` von Unity Technologies, hier in Fassung 0.7.0, und
dasselbe gilt für die Unity-Seite (`com.unity.robotics.ros-tcp-connector`
auf `v0.7.0`). Die letzte Veröffentlichung dieser Brücke liegt Jahre zurück,
und eine Unterstützung für Jazzy ist nirgends zugesagt. Wenn sie auf Jazzy
nicht läuft, steht die ganze Kopplung — und das ist der Teil, den niemand
sonst für uns baut.

Deshalb: **erst prüfen, dann umziehen**, und bis dahin so bauen, dass der
Umzug eine Variable ist und keine Suchaktion.

### Was dafür vorbereitet ist

- Die Fassung steht als `ROS_DISTRO` in `.env` und wird in den Dockerfile
  und die Dienste hineingegeben, statt an einem Dutzend Stellen als
  `ros-humble-…` zu stehen.
- `tools/roboter-nach-ros.py` kennt beide Fassungen (`--distro humble`
  oder `--distro jazzy`). Nötig, weil MoveIt die Planungsadapter umbenannt
  hat: Humble kennt `FixWorkspaceBounds` und `FixStartState…`, ab Jazzy
  heißen sie `ValidateWorkspaceBounds` und `CheckStartState…`, und
  `planning_plugin` wurde zur Liste `planning_plugins`. Genau daran ist die
  erste Fassung des Werkzeugs gescheitert — die Fehler stehen beim Start von
  `move_group`.
- Der Verhaltensbaum-Server braucht nichts Besonderes: `behaviortree_cpp`
  gibt es für beide Fassungen.

### Reihenfolge für den Umzug

1. `ROS_DISTRO=jazzy` in `.env`, Abbild bauen.
2. Prüfen, ob `ros_tcp_endpoint` baut und läuft. Das ist der Knackpunkt.
   Scheitert es, bleibt die Wahl zwischen einem Fork der Brücke und dem
   Verbleib auf Humble bis zu einem Ersatz.
3. MoveIt-Pakete mit `--distro jazzy` neu erzeugen.
4. `ros2 run smartxr_bt selbsttest.py` — er beantwortet die Frage, ob die
   ROS-Seite steht, ohne Unity.
5. Danach eine Fahrt aus der Szene heraus.

### Jazzy: geprüft, und es sieht gut aus

Am 18.10. in einem **eigenen** Abbild getestet, ohne den laufenden
Humble-Stand anzutasten (`docker build --build-arg ROS_DISTRO=jazzy`), und mit
getrennten Bauverzeichnissen (`--build-base build_jazzy --install-base
install_jazzy`), damit der Humble-Bau bestehen bleibt.

Ergebnis:

| Prüfung | Ergebnis |
|---|---|
| Alle `ros-jazzy-*`-Pakete auflösbar | ja — MoveIt, ros2_control, CycloneDDS, BehaviorTree.CPP, RViz, ros_gz |
| Abbild baut | ja, 7,14 GB |
| Alle acht Arbeitsbereichspakete bauen | ja, in 28 s |
| **`ros_tcp_endpoint` baut** | ja, mit einer Setuptools-Warnung |
| **`ros_tcp_endpoint` startet** | ja — *Starting server on 0.0.0.0:10000* |
| Verhaltensbaum-Server startet | ja |
| Selbsttest des Verhaltensbaums | **bestanden** |

Damit ist das Risiko, das den Umzug zurückgehalten hat, weitgehend
ausgeräumt: Die Unity-Brücke übersetzt und läuft auf Jazzy. Was noch
aussteht, ist kleiner, aber nicht nichts:

- **Ein Unity-Client, der sich wirklich verbindet.** Gebaut und gestartet ist
  nicht dasselbe wie Nachrichten austauschen. Dafür braucht es Unity gegen
  den laufenden Endpunkt.
- **Die handgeschriebene MoveIt-Konfiguration des SO-101** (`lerobot_moveit`)
  trägt Humble-Namen für die Planungsadapter. Auf Jazzy heißen sie anders —
  derselbe Fehler, den der Paketerzeuger heute schon gelernt hat. Eine
  Konfigurationsaufgabe, keine Umbauaufgabe.

Vorgehen bleibt: Humble bleibt stehen, bis beides geprüft ist. Der Umzug ist
dann `ROS_DISTRO=jazzy` in `.env` plus die beiden Punkte oben.
