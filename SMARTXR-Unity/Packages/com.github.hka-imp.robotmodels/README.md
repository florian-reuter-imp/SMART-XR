# SMART-XR Robotermodelle

Zwei Roboter, die mitkommen dürfen. Ein Sechsachser und ein Fünfachser,
beide als Articulation Bodies, ohne Fremdlaufzeit.

| Modell | Achsen | Wofür |
|---|---|---|
| `kr10r1100sixx` | 6 | KUKA KR 10 R1100 sixx. Genau der Roboter, dessen Abmessungen und Gelenkgrenzen die Schau rechnet, und dessen Achssteifigkeiten im Steifigkeitsmodul stehen |
| `SO101Articulation` | 5 | SO-101. Der Fünfachser, und der Roboter unseres ROS-Stapels |

**Herkunft und Lizenz jeder Datei: [NOTICE.md](NOTICE.md).** Diese Datei
gehört zur Weitergabe.

## Warum ein eigenes Paket

Damit die Trennlinie sichtbar bleibt. Unser Code steht unter unserer Lizenz;
diese Geometrie gehört anderen und steht unter ihrer. In einem eigenen Paket
ist das eine Zeile im Manifest, und wer die Modelle nicht will, lässt sie
weg.

Der zweite Grund ist praktisch: Das Schau-Paket soll ohne Geometrie laufen,
und es tut es. Fehlt dieses Paket, zeigt jeder Stand das Skelett aus Kugeln
und Stäben, das unmittelbar aus der Kette gezeichnet wird.

## Warum `Resources/roboter`

Weil das der eine Ort ist, der **überall gleich** funktioniert: im Editor,
im Windows-Build und im Android-Build. Unity nimmt jeden
`Resources`-Ordner mit, auch den eines Pakets, und
`Resources.LoadAll<GameObject>("roboter")` zählt den Inhalt zur Laufzeit
auf, ohne `AssetDatabase`.

Unity führt **alle** `Resources`-Ordner des Projekts zusammen. Wer weitere
Modelle holt, legt sie unter
`Assets/SmartXR.Showcase.Robots/Resources/roboter/` ab und sie erscheinen in
derselben Liste. Siehe `docs/Roboter-holen.md`.

## Was nicht mitkommt

Die **STL-Quelldateien**. Mitgeliefert ist das Ergebnis der Umwandlung, also
die Unity-Netze. Die Quellen sind aus den Repositories in `NOTICE.md`
jederzeit zu beziehen, und ihr erneuter Import würde mit den mitgelieferten
Netzen um dieselben Dateinamen streiten.

Die **229 Modelle** aus Daniella Tolas Datensatz. Bei ihnen ist die Herkunft
je Datei nicht bekannt, und genau das ist der Unterschied zu diesen zwei.
