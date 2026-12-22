# Modul Verhaltensbäume

Abläufe als Verhaltensbaum bauen, ausführen und beim Laufen zusehen — in der
Szene, ohne externen Editor.

**Das Baum-XML ist das Austauschformat, nicht ein bestimmtes Werkzeug.**
Gebaut wird hier, ausgeführt wahlweise in Unity oder im ROS-Stapel mit
BehaviorTree.CPP, und ein fremder Editor wie Groot2 kann denselben Baum lesen.

## Einbauen

1. Diesen Ordner nach `Assets/` kopieren. **Pflichtabhängigkeiten gibt es
   keine.**
2. `BehaviorTrees.prefab` in die Szene ziehen; es bringt `UIDocument` und
   `BtEditorPanel` mit. Bei `UIDocument` die eigenen `PanelSettings`
   eintragen — die sind ein Projektobjekt und liegen deshalb nicht im Modul.
3. Fertig. Ohne weiteres Zutun rechnet der Ablauf in Unity (`LocalBtRunner`).

Optional, jeweils abschaltbar:

| Paket | Assembly | Was es bringt | Ohne |
|---|---|---|---|
| `ros-tcp-connector` | `SmartXR.BehaviorTrees.Ros` | Ausführung im ROS-Stapel, Status über ROS-Themen | rechnet in Unity |
| `io.realvirtual.starter` | `SmartXR.BehaviorTrees.Realvirtual` | Signale aus Sensoren und PLC-Bausteinen | Signale aus Auslösebereichen |
| `com.github.hka-imp.tcs` | `SmartXR.BehaviorTrees.Tcs` | Kurskapitel und Übung | Editor läuft unverändert |
| `com.github.hka-imp.showcase` | `SmartXR.BehaviorTrees.Showcase` | Stand „Behavior trees" im Ring der Schau | Kern läuft unverändert |

## Verträglichkeit

Stufe 1 — darstellend. Unity ab 2022.3, jede Renderpipeline, kein XR, keine
Eingabeaktionen. Die Oberfläche ist UI Toolkit und damit pipeline-unabhängig;
das Modul zeichnet nichts im Raum und liefert deshalb auch kein Material mit.

Die vollständige Zusicherung steht maschinenlesbar in `modul.json`;
`tools/modul-pruefen.py` hält sie gegen die Wirklichkeit.

## Die Stelle, an der fast alle stolpern

Ein Verhaltensbaum wird **getickt, nicht abgearbeitet**.

Ein Programm läuft von oben nach unten durch. Ein Baum wird stattdessen viele
Male pro Sekunde von der Wurzel aus neu durchlaufen. Jeder Tick wandert erneut
von oben herein, bis er den Knoten erreicht, der „läuft noch" gemeldet hat.

Daraus folgt etwas, das überrascht, allerdings nur bei den **reaktiven**
Knoten (`ReactiveSequence`, `ReactiveFallback`): **Bedingungen vor der
laufenden Aktion werden bei jedem Tick erneut geprüft.** Fällt eine Bedingung
weg, während dahinter noch etwas läuft, wird die Aktion angehalten, ohne dass
jemand das ausdrücklich programmiert hätte. Die gewöhnliche `Sequence` und der
gewöhnliche `Fallback` merken sich dagegen das laufende Kind und prüfen
Fertiges nicht erneut. So ist es in BehaviorTree.CPP v4, und so rechnet seit
dem 13.11. auch der Läufer in Unity; bis dahin verhielt er sich unter dem
Namen `Sequence` reaktiv, und Unity und ROS hätten verschiedene Abläufe
gezeigt.

Genau das macht Verhaltensbäume robust: Reagieren ist der Normalfall, nicht
der Sonderfall. Und genau das verwirrt, wenn man den Baum wie ein Programm
liest. Deshalb ist es eine eigene Folie im Kapitel und der Kern der Übung.

## Was der Läufer in Unity kann, und wie genau

`LocalBtRunner` ist bewusst klein. Jeder Knoten heißt im XML so wie der
Knoten in BehaviorTree.CPP v4, dessen Regeln er nachbildet. Geprüft wird das
mit goldenen Spuren in `BehaviorTrees.Tests/Equivalence/*.json` (Baum,
Eingaben je Tick, erwarteter Zustand jedes Knotens). Dieselben Dateien spielt
ein Prüfstand gegen die echte Bibliothek ab, siehe
[Abgleich mit BehaviorTree.CPP](#abgleich-mit-behaviortreecpp).

| Knoten im XML | BT.CPP v4 | Regel, wie nachgebildet |
|---|---|---|
| `Sequence` | `SequenceNode` | merkt sich das laufende Kind, fertige Kinder werden nicht erneut getickt; Misserfolg oder Ende setzt alle Kinder auf Idle |
| `Fallback` | `FallbackNode` | dasselbe mit Erfolg und Misserfolg vertauscht |
| `ReactiveSequence` | `ReactiveSequence` | jeden Tick ab dem ersten Kind; ein laufendes Kind hält alle anderen an; nur ein Kind darf laufen, sonst Fehler |
| `ReactiveFallback` | `ReactiveFallback` | dasselbe mit Erfolg und Misserfolg vertauscht |
| `Inverter` | `InverterNode` | dreht Erfolg und Misserfolg, setzt das Kind danach zurück |
| `Repeat` | `RepeatNode` | zählt `num_cycles`, `-1` endlos; **Abweichung:** BT.CPP weckt sich bei einem sofort fertigen Kind im selben `tickOnce` erneut, hier geht es im nächsten Tick weiter |
| `MoveToJoints`, `MoveToPose`, `Wait`, `WaitForSignal` | `StatefulActionNode` wie in `bt_server.cpp` | `onStart` beim ersten Tick (immer „läuft"), danach `onRunning`; Anhalten ruft `onHalted`, bei Bewegungen `IBtMotionTarget.Halt` |
| `CheckSignal` | `ConditionNode` | Signal lesen, ohne Signalnamen Misserfolg |
| `SetSignal` | `SyncActionNode` | Signal setzen, Erfolg im selben Tick |
| Wurzel | `Tree::tickRoot` | nach Erfolg oder Misserfolg wieder Idle |

Nicht nachgebildet: Blackboard und Ports mit `{}`-Verweisen, Unterbäume,
`Parallel`, Vor- und Nachbedingungen, `SKIPPED`. Ein Typ, den der Läufer
nicht kennt, wird wie in `createTreeFromText` schon beim Laden abgelehnt. Wartezeiten laufen auf einer
einsetzbaren Uhr (`LocalBtRunner.Clock`); die Schau setzt ihre anhaltbare
Standzeit ein, die Tests eine feste.

Weil BT.CPP fertige Kinder sofort auf Idle setzt, sieht man einer gescheiterten
Bedingung danach nichts mehr an. `BtStatus.LastResults` hält deshalb je Knoten
fest, wie er zuletzt endete.

## Ausführung im ROS-Stapel

`RosBtBackend` schickt den Baum als XML an `smartxr_bt_server` im Container
(`SMART-XR-Docker/v4`, Anleitung in `docs/Docker.md`). Dort rechnet
BehaviorTree.CPP v4; die Bewegungsknoten fahren den SO-101 über MoveIt.

| Thema | Richtung | Inhalt |
|---|---|---|
| `/smartxr/bt_tree` | Unity → Server | XML, ersetzt den geladenen Baum |
| `/smartxr/bt_command` | Unity → Server | Befehle, siehe unten |
| `/smartxr/bt_status` | Server → Unity | JSON: Zustand je Knoten |
| `/smartxr/signal/<name>` | beide | Signale als `Bool` |

| Befehl | Wirkung |
|---|---|
| `start` | laufen lassen; nach `pause` geht es an derselben Stelle weiter |
| `pause` | Takt anhalten, der Baum bleibt stehen, wo er ist |
| `tick` | genau ein Tick, danach pausiert; ein fertiger Baum beginnt von vorn |
| `tick_rate <hz>` | Takt ändern, Vorgabe 20 |
| `stop` | anhalten und den Baum zurücksetzen |
| `reset` | wie `stop`, dazu alle Zustände leeren |

**Herzschlag.** Der Server meldet sich spätestens nach einer Sekunde, auch
während eine Bewegung läuft. `RosBtBackend` gilt deshalb nach 5 s Stille als
getrennt.

**Ergebnis je Tick.** Jeder Knoten im Status trägt neben `status` (jetzt)
das Feld `result`: `SUCCESS` oder `FAILURE`, wenn er in diesem Tick fertig
wurde. BehaviorTree.CPP setzt fertige Kinder oft im selben Tick auf `IDLE`
zurück; ohne das Feld wäre eine gescheiterte Bedingung vor einem Ersatzweg
nie zu sehen. `RosBtBackend` trägt es in `BtStatus.LastResults` ein.

**Bewegungen.** Ein Bewegungsknoten schickt sein Ziel, MoveIt plant, der
Bahnausführer fährt, und der Knoten endet mit Erfolg, sobald die Bahn
abgefahren ist. Ein Ziel, das sich nicht planen lässt, scheitert sofort.
Wird der Knoten angehalten (Stop, reaktiver Elternknoten, Reset), bricht der
Server die Bahn am Regler ab: Der Arm bleibt stehen, wo er ist, und der
nächste Bewegungsknoten fährt von dort.

**Signale.** Der Server abonniert beim Laden jedes Signal, das der Baum
nennt. `RosBtBackend` wiederholt alle Signale einmal je Sekunde: Die
Unity-Brücke veröffentlicht flüchtig, ein Wert von vor dem Abonnement käme
sonst nie an.

**Am Stand der Schau** wirken die Knöpfe im ROS-Modus so: *Step* schickt
`tick`, *Stop* schickt `pause` und *Run* setzt fort, *Slow ticks* stellt den
Server auf 2 statt 20 Ticks je Sekunde.

**Groot2.** Der Server legt für jeden geladenen Baum einen Monitor an, Port
**1667** des Containers; Groot2 kann sich dort auf den laufenden Baum legen.
Der Knopf *Save XML for Groot2* am Stand speichert den Baum samt
`TreeNodesModel` unter `Application.persistentDataPath/behavior_trees/`, damit
Groot2 ihn auch ohne Server öffnen kann. Groot2 ist nicht nötig.

## Abgleich mit BehaviorTree.CPP

`smartxr_bt/test/equivalence.py` spielt die goldenen Spuren aus
`BehaviorTrees.Tests/Equivalence/*.json` gegen die echte Bibliothek ab: Tick
für Tick über den Befehl `tick`, mit gestellter Uhr, den Signalen vor jedem
Tick und eingespielten Bewegungsquittungen statt MoveIt. Verglichen werden
das Ergebnis des Baums, der Zustand jedes Knotens und ob eine Bewegung
angehalten wurde. Er startet seinen eigenen Server und braucht keinen
laufenden Stapel. Aus `SMART-XR-Docker/v4`, bei gebautem Abbild:

```
docker compose run --rm --no-deps -v "../../SMARTXR-Unity/Assets/SmartXR.Module.BehaviorTrees/BehaviorTrees.Tests/Equivalence:/cases:ro" sim bash -lc "source /ws/install/setup.bash && python3 /ws/src/smartxr_bt/test/equivalence.py /cases -q"
```

Stand 13.11.2026: sechs Fälle, 19 Ticks, keine Abweichung. Wer eine neue
Regel nachbildet, legt dafür eine Spur an; sie prüft dann beide Seiten.

## Drei Ergebnisse, vier Knotenarten

Jeder Knoten meldet **Erfolg**, **Misserfolg** oder **läuft noch**. Das dritte
ist das Entscheidende — ohne es wäre ein Baum nur ein umständliches
Flussdiagramm.

| Knoten | Verhalten |
|---|---|
| Sequenz | Kinder der Reihe nach, Abbruch beim ersten Misserfolg |
| Auswahl | Kinder der Reihe nach, bis eines gelingt |
| Dekorator | verändert das Ergebnis eines Kindes — wiederholen, umkehren, Zeitgrenze |
| Blatt | die Arbeit: `MoveToJoints`, `MoveToPose`, `Wait`, `CheckSignal`, `WaitForSignal`, `SetSignal` |

## Kursanbindung (optional)

`Course/BehaviorTreeExerciseAction` meldet sich unter
`behavior_tree_exercise` an. Erledigt ist die Übung, wenn ein Baum einmal
gelaufen **und** zu Ende gekommen ist.

**Ein Misserfolg zählt ausdrücklich mit.** Die Folie bittet darum, das Signal
mitten in der Bewegung wegzunehmen und zuzusehen, wie der Zweig abbricht. Wer
das tut, hat die Tick-Regel gesehen — und das ist der Lehrinhalt, nicht ein
gelungener Durchlauf.

Die Komponente steht nicht im Prefab: Ein Prefab, das ein Skript aus einer
abschaltbaren Assembly nennt, hätte ohne das TCS-Paket ein fehlendes Skript.

## Dateien

| Ordner | Zweck |
|---|---|
| `BehaviorTrees/` | Modell, Laufzeit, Oberfläche — ohne Fremdpaket |
| `BehaviorTrees.Ros/` | Brücke zum ROS-Stapel, verschwindet ohne ros-tcp-connector |
| `BehaviorTrees.Realvirtual/` | Signalbrücke, verschwindet ohne realvirtual |
| `BehaviorTrees.Tests/` | 23 Tests auf Modell, XML, Ablaufregeln und goldene Spuren (`Equivalence/`) |
| `Course/` | optional: die Übung, verschwindet ohne TCS |
| `Showcase/` | optional: der Stand der Schau, verschwindet ohne das Paket showcase |
| `tcs/` | Kurskapitel, deutsch und englisch |

Der ausführende Teil liegt nicht hier, sondern im ROS-Paket `smartxr_bt` unter
`SMART-XR-Docker/` — dort läuft BehaviorTree.CPP.

## Lizenz

Wie das Hauptprojekt: Apache-2.0 für Code, CC BY 4.0 für die Kapitel.
