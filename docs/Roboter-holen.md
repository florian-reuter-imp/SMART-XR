# Robotermodelle holen

SMART-XR liefert **keine Robotergeometrie** mit. Das ist keine Sparmaßnahme,
sondern eine Lizenzfrage: Die Modelle gehören ihren Urhebern, und ein
öffentliches Repository mit fremden Meshes wäre eine Weiterverbreitung, die
wir nicht erlauben können. Siehe [Licensing.md](Licensing.md).

Die Modelle sind deshalb **Zubehör**. Ohne sie läuft die Schau: Jeder Stand
zeigt dann das Skelett aus Kugeln und Stäben, so wie bisher. Mit ihnen zeigt
er denselben Inhalt an einem echten Roboter, und zwar mit **echten
Gelenkgrenzen**, was an mehreren Ständen erst den Lehrinhalt sichtbar macht.

## Die Auswahl

Sechs Modelle, jedes mit einem Grund:

| Modell | Quelle | Lizenz | wofür |
|---|---|---|---|
| KUKA KR 10 R1100 sixx | [ros-industrial/kuka_experimental](https://github.com/ros-industrial/kuka_experimental) | Apache-2.0 (Repo), BSD (package.xml) | genau der Roboter, dessen Abmessungen und Grenzen die Schau benutzt |
| Fanuc LR Mate 200iB | [ros-industrial/fanuc](https://github.com/ros-industrial/fanuc) | BSD | klein, passt auf ein Podest |
| ABB IRB 2600 | [ros-industrial/abb](https://github.com/ros-industrial/abb) | **vor Gebrauch prüfen** | großer Arm als Kontrast |
| UR5e | [Universal_Robots_ROS2_Description](https://github.com/UniversalRobots/Universal_Robots_ROS2_Description) | BSD-3 | Handgelenk **nicht** OPW-konform |
| Franka FR3 | [frankaemika/franka_description](https://github.com/frankaemika/franka_description) | Apache-2.0 | sieben Achsen, der redundante Fall |
| SO-101 | [TheRobotStudio/SO-ARM100](https://github.com/TheRobotStudio/SO-ARM100) | Apache-2.0 | Fünfachser, und unser ROS-Roboter |

Drei Vorbehalte:

- Bei KUKA widersprechen sich zwei Angaben: Das Repository deklariert
  **Apache-2.0**, `kuka_kr10_support/package.xml` sagt weiter
  `<license>BSD</license>`. Beide sind freizügig und für diesen Zweck
  gleichwertig; der Widerspruch steht upstream.

- Bei Universal Robots fallen die Meshes von UR8LONG, UR15, UR18, UR20 und
  UR30 unter eigene Bedingungen und **nicht** unter BSD. UR5e ist davon nicht
  betroffen.
- Für `ros-industrial/abb` ist die Lizenzdatei noch nicht bestätigt. Wer das
  Modell benutzt, sieht vorher selbst nach.

**Zwei davon liefern wir mit**, seit dem 09.11.2026: der KUKA KR 10 R1100
sixx und der SO-101, im Paket `com.github.hka-imp.robotmodels`. Bei beiden
ist die Herkunft jeder Datei belegt, und beide Quellen tragen eine
ausdrückliche Apache-2.0-Lizenz ohne Ausnahme für Netze. Die Begründung und
die Grenzen dieser Prüfung stehen in der `NOTICE.md` dieses Pakets; sie
gehört zur Weitergabe.

Die übrigen vier sind Zubehör. Deren Lizenz gilt für **deinen** Gebrauch,
nicht für unseren: die liefern wir nicht aus. Trotzdem gehört die Herkunft
in jede Veröffentlichung, die Bilder davon zeigt.

## Holen und importieren

```bash
cd SMARTXR-Unity
mkdir -p Assets/SmartXR.Showcase.Robots/Quellen
cd Assets/SmartXR.Showcase.Robots/Quellen

git clone --depth 1 https://github.com/ros-industrial/kuka_experimental.git
git clone --depth 1 https://github.com/UniversalRobots/Universal_Robots_ROS2_Description.git
git clone --depth 1 https://github.com/frankaemika/franka_description.git
```

Der Ordner liegt **unter** `Assets`, weil der URDF-Importer die Meshes über
die Asset-Datenbank lädt und deshalb nichts außerhalb sieht. Er ist
gitignoriert.

### Aus `.xacro` ein `.urdf` machen, ohne ROS

Das ist die eigentliche Hürde, und sie ist kleiner als sie aussieht. Die
ROS-Industrial-Pakete liefern **nur** `.xacro`: `kuka_kr10_support/urdf/`
enthält sechs Dateien, kein einziges fertiges URDF.

Man braucht dafür **kein ROS**. Geprüft am 09.11.2026 mit dem KR 10:

```bash
# 1. xacro aus PyPI, in eine eigene Umgebung
python -m venv .xacro-venv
.xacro-venv/Scripts/python -m pip install xacro rospkg

# 2. Die beteiligten Dateien in einen Ordner. Das Makro bindet
#    kuka_resources ein, und das wiederum common_colours.
mkdir arbeit
cp kuka_experimental/kuka_kr10_support/urdf/kr10r1100sixx*.xacro  arbeit/
cp kuka_experimental/kuka_resources/urdf/common_materials.xacro   arbeit/
cp kuka_experimental/kuka_resources/urdf/common_colours.xacro     arbeit/

# 3. Die $(find paket)-Ausdruecke durch den Ordner ersetzen. Sie brauchen
#    sonst ament_index_python, also doch ROS.
sed -i 's|\$(find kuka_kr10_support)/urdf/|./|; s|\$(find kuka_resources)/urdf/|./|' arbeit/*.xacro

# 4. Umwandeln
.xacro-venv/Scripts/xacro arbeit/kr10r1100sixx.xacro -o kr10r1100sixx.urdf
```

Ergebnis: 196 Zeilen, 10 Links, 9 Gelenke. Unser `References/kr10r1100sixx.urdf`
hat 197 Zeilen, ist also dieselbe Datei: Damit ist auch geklärt, woher sie
stammt.

Schritt 3 ist der unschöne. `$(find paket)` wird von xacro über
`ament_index_python` aufgelöst, und das ist ROS. `pip install
ament-index-python` reicht nicht, weil das Paket eine Arbeitsumgebung
erwartet und keine. Die Ersetzung macht dasselbe ohne sie.

### Dein eigener Roboter: importieren

Das ist der Hauptweg, für jeden Roboter, den du als URDF hast: ein Paket
mit `urdf/` und `meshes/` (STL, DAE oder OBJ), von GitHub, aus ROS oder
selbst gebaut.

**Im Editor**, Menü **Tools → SMART-XR → Robot Library**:

- **Import your own URDF folder...**: einen Ordner wählen, der eine oder
  mehrere `.urdf`-Dateien samt Netzen enthält.
- **Import your own URDF file...**: eine einzelne `.urdf` wählen. Genommen
  wird ihr Paketordner (der Ordner der Datei, oder der darüber, wenn sie in
  `urdf/` oder `robots/` liegt). Das fertige Modell wird gleich in die
  offene Szene gestellt.
- **2 Import selected URDF files**: `.urdf`-Dateien, die schon im Projekt
  liegen, im Projektfenster markieren.

**Im Stapel** (Projekt nicht im Editor offen), aus dem Unity-Projektordner:

```powershell
& '.\Assets\SmartXR.RobotImport\Tools~\roboterbibliothek-holen.ps1' -UrdfRoot D:\mein_roboter_description
& '.\Assets\SmartXR.RobotImport\Tools~\roboterbibliothek-holen.ps1' -UrdfFile D:\mein_roboter_description\urdf\mein_roboter.urdf
```

oder direkt mit Unity:
`Unity.exe -batchmode -projectPath <P> -logFile <L> -executeMethod SmartXR.RobotImport.RobotLibraryBatch.Import -urdfRoot D:\mein_roboter_description`
(oder `-urdfFile <datei>`).

Was dabei passiert, ist dasselbe wie beim großen Datensatz unten: Pfade
auflösen, Materialien auf URP, importieren, verankern, prüfen, Bericht.

- **Liegt der Ordner außerhalb von `Assets`, wird er nach
  `Assets/Robots/Own/<ordnername>` kopiert.** Das ist nötig, nicht
  Bequemlichkeit: Der URDF-Importer baut den Roboter aus *Assets*. DAE- und
  OBJ-Netze müssen durch Unitys Modellimport gegangen sein, aus STL macht er
  Netz-Assets neben der Datei, und seine Materialien sind Asset-Dateien.
  Außerhalb des Projekts geht nichts davon. `Assets/Robots/` ist
  gitignoriert: Die Geometrie gehört ihren Urhebern.
- `package://`-Pfade findet das Werkzeug selbst, auch wenn die URDF in
  `paket/urdf/` liegt. Fehlt ein Netz wirklich, wird die URDF nicht
  importiert, und der Bericht nennt die Datei. Ein Dialog erscheint nie.
- **Gibt es den Namen schon** aus einer anderen Quelle (zum Beispiel
  `irb120_3_58` aus dem Datensatz, und du importierst dein eigenes Paket mit
  einer Datei desselben Namens), wird nichts überschrieben: Dein Prefab heißt
  dann `<paket>_<name>`, und der Bericht nennt es unter `renamed`. Woher ein
  Prefab stammt, steht in seinen Importeinstellungen (`userData`) und in den
  Berichten. Ein neuer Lauf derselben Quelle ersetzt dagegen ihr Prefab.
- Die Achse ist immer **Y nach oben** (ROS rechnet mit Z, Unity mit Y; die
  Schau erwartet Unitys Konvention).
- Ergebnis: `Assets/Robots/Prefabs/<name>.prefab`, Bericht
  `RobotImportLogs/robot-library-import-<ordnername>.json`. Im Editor
  erscheint der Roboter am Stand **Roboterbibliothek** von selbst; für einen
  Build siehe unten "Die Bibliothek in einem Build".
- Soll er **in jeden Build** mitkommen, wie die zwei mitgelieferten, das
  Prefab nach `Assets/SmartXR.Showcase.Robots/Resources/roboter/` legen.

Der Name des Prefabs ist der Name, unter dem die Schau es sucht. Zwei Namen
sind fest verdrahtet, weil zwei Stände sie brauchen:

| Name | gebraucht von |
|---|---|
| `kr10r1100sixx` | Stand Bahnplanung |
| `SO101Articulation` | Stand ROS-Schnittstelle, Stand Fünfachser |

Alle übrigen erscheinen am Stand **Roboterbibliothek** zum Durchblättern.

## Warum der Ordner `Resources/roboter` heißt

Weil das der eine Weg ist, der **überall gleich** funktioniert: im Editor, im
PC-Build und im Android-Build. Unity nimmt alles mit, was in einem
`Resources`-Ordner liegt, und die Schau zählt es zur Laufzeit mit
`Resources.LoadAll` auf. Ohne `AssetDatabase`, also ohne die Editorkrücke,
an der die Roboterbibliothek bis zum 27.10. hängengeblieben ist: Am
Schreibtisch sah man 229 Roboter, in der Brille keinen.

Unity führt **alle** `Resources`-Ordner des Projekts zusammen. Deshalb gibt
es zwei, und das ist Absicht:

| Ordner | Inhalt | in git |
|---|---|---|
| `Packages/com.github.hka-imp.robotmodels/Runtime/Resources/roboter/` | die zwei Modelle, die mitkommen | **ja** |
| `Assets/SmartXR.Showcase.Robots/Resources/roboter/` | alles, was du holst | nein, gitignoriert |

Beide erscheinen in derselben Liste. Das Repository bleibt frei von fremder
Geometrie, und dein Build trägt sie trotzdem.

## Nachträglich auf ein fertiges Headset

Das ist der einzige Fall, für den es mehr als den Ordner braucht.

Menü **SMART-XR → Roboter → Bundle bauen** packt die Modelle in ein
AssetBundle und nimmt dafür das **aktive** Build-Ziel. Also vorher auf
Android umstellen, wenn das Headset gemeint ist: Ein Bundle für Windows
lädt dort nicht.

```bash
adb push roboter /sdcard/Android/data/<paketname>/files/roboter
```

Der Lader sieht in `Application.persistentDataPath/roboter/<Plattform>/`
zuerst nach. Was dort liegt, kommt zu dem hinzu, was im APK steckt.

### Warum ein AssetBundle und nicht einfach Dateien

Was unter `StreamingAssets` liegt, importiert Unity nicht: Ein Prefab ist
dort kein Prefab, sondern Text. Ladbar ist nur, was vorher gebaut wurde.

Auf Android steckt `StreamingAssets` zudem im APK und ist mit Dateipfaden
nicht lesbar. Unity verlangt dort `UnityWebRequestAssetBundle`, weshalb das
Laden asynchron läuft. Der einzige Ort, an dem auf dem Headset nachträglich
etwas landen kann, ist `persistentDataPath`, und genau deshalb steht er in
der Reihenfolge vorn.

## Die große Bibliothek aus dem Datensatz

Das große Beispiel für denselben Weg wie oben bei "Dein eigener Roboter":
hunderte URDFs auf einmal. Wer nicht sechs, sondern alle Roboter aus Daniella Tolas
[urdf_files_dataset](https://github.com/Daniella1/urdf_files_dataset)
durchblättern will, baut sich die Bibliothek lokal. Das Ergebnis liegt unter
`Assets/Robots/Prefabs`, die Schau zeigt es am Stand **Roboterbibliothek**
im Editor von selbst, und für einen Build packt man es in ein Bundle (unten).

**Nichts davon darf in ein öffentliches Repository.** Der Datensatz steht
unter MIT, die einzelnen Modelle darin aber unter den Bedingungen ihrer
Quellen, und die sind nicht je Datei geprüft. `Assets/Robots/`,
`RobotImportLogs/` und `RobotLibraryBundles/` sind gitignoriert, und
`tools/check-publication.py` schlägt an, falls doch etwas davon getrackt ist.

### Voraussetzungen

| Was | Wert |
|---|---|
| Unity | 6000.3.11f1 (die Version aus `ProjectSettings/ProjectVersion.txt`), mit *Windows Build Support*; für ein Android-Bundle zusätzlich *Android Build Support* |
| git | beliebig neu, mit Zugriff auf github.com |
| Platz | mindestens 25 GB frei (Datensatz rund 2 GB, Importergebnis rund 4 GB, `Library` rund 5 GB, Puffer) |
| Zeit | auf dem Testrechner (13.11.2026) rund 30 Minuten vom Klon bis zur geprüften Bibliothek; ein langsamerer Rechner oder eine langsame Leitung kann ein Mehrfaches brauchen |
| Editor | das Projekt darf währenddessen **nicht** im Editor offen sein |

### Der Weg in einem Befehl

Aus dem Unity-Projektordner, in PowerShell:

```powershell
& '.\Assets\SmartXR.RobotImport\Tools~\roboterbibliothek-holen.ps1'
```

Das Skript liegt beim Importmodul, in einem Ordner mit `~` am Ende: Den
übergeht Unity beim Import (keine `.meta`-Dateien, nichts im
Projektfenster), aber er zieht mit, wer `Assets/SmartXR.RobotImport`
kopiert. Das Projekt findet das Skript selbst über seinen eigenen Ort;
`-ProjectPath` geht weiterhin.

Das Skript holt den Datensatz **auf den lizenzgeprüften Stand gepinnt**
(Commit `81f4cdac42c3a51ba88833180db5bf3697988c87`, siehe
[Licensing.md](Licensing.md); `-DatasetCommit` überschreibt ihn)
nach `Assets/Robots/repo` und führt dann alle Unity-Schritte nacheinander
im Stapelbetrieb aus, jeden mit eigenem Protokoll unter
`RobotImportLogs/run-<Zeit>/`. Bricht ein Schritt ab, hält das Skript an
und nennt das Protokoll.

Zum Ausprobieren erst eine Teilmenge:

```powershell
& '.\Assets\SmartXR.RobotImport\Tools~\roboterbibliothek-holen.ps1' -UrdfFilter 'abbIrb120.urdf;kuka_kr10_support/urdf/kr10r1100sixx.urdf;fetch.urdf'
```

Weitere Schalter: `-Limit N` (höchstens N Roboter), `-SkipExisting`
(fertige Prefabs behalten, um einen abgebrochenen Lauf fortzusetzen),
`-Steps Import,Check` (nur diese Schritte), `-ProjectPath`, `-UnityPath`,
`-BundleTarget Windows|Android`.

### Die Schritte einzeln

Jeder Schritt geht auch von Hand, im Menü **Tools → SMART-XR → Robot
Library** oder als Stapelaufruf. Die Stapelaufrufe beenden Unity selbst mit
einem Exit-Code, deshalb **ohne** `-quit`.

| # | Menü | Stapel (`Unity.exe -batchmode -projectPath <P> -logFile <L> ...`) | Dauer |
|---|---|---|---|
| 0 | | `git -c core.longpaths=true clone https://github.com/Daniella1/urdf_files_dataset.git Assets/Robots/repo`, dann `git -C Assets/Robots/repo checkout 81f4cdac42c3a51ba88833180db5bf3697988c87` | 2 min (rund 0,7 GB über die Leitung) |
| 1 | Projekt öffnen | `-quit` | 5 min (beim ersten Mal; ohne Datensatz 4 min) |
| 2 | *1 Prepare dataset materials* | `-executeMethod SmartXR.RobotImport.RobotLibraryBatch.PrepareMaterials` | 3 min |
| 3 | *2 Import all URDFs of the dataset* | `-executeMethod SmartXR.RobotImport.RobotLibraryBatch.Import [-urdfFilter a;b] [-limit N] [-skipExisting]` | 13 min für 322 URDFs |
| 4 | *3 Anchor prefabs* | `-executeMethod SmartXR.RobotImport.RobotLibraryBatch.Anchor` | Minuten |
| 5 | *4 Check library* | `-executeMethod SmartXR.RobotImport.RobotLibraryBatch.Check` | Minuten |
| 6 | Test Runner, PlayMode, `SmartXR.RobotImport.Tests` | `-runTests -testPlatform PlayMode -assemblyNames SmartXR.RobotImport.Tests` | Minuten |
| 7 | *5 Build bundle for the active platform* | `-executeMethod SmartXR.RobotImport.RobotLibraryBatch.Bundle -bundleTarget Windows` | 3 min, rund 400 MB |

Exit-Codes: 0 fertig, 1 Schritt gescheitert (Ausnahme, Ordner fehlt,
Prüfung nicht bestanden), 2 Import vorzeitig beendet, 3 nichts importiert.
Einzelne URDFs aus dem Datensatz, die nicht taugen, sind **kein** Fehler des
Laufs: Sie stehen im Bericht.

Was dabei herauskommt (Testlauf 14.11.2026, gepinnter Stand): 322 URDFs,
294 Namen, **254 Roboter** in der Bibliothek. 40 Namen fallen heraus, fast
alle wegen Netzen, die gar nicht im Datensatz liegen (vor allem
`package://drake/...`), dazu 11 Ausnahmen im URDF-Importer selbst und 5
Modelle ohne bewegliches Gelenk. Drei nichtssagende Dateinamen bekommen ihr
Paket vorangestellt (`spot_base_urdf_model`, `kuka_iiwa_model`,
`schunk_lwa4p_robot`). Bei 60 Robotern liegt die Ruhelage mindestens eines
Gelenks außerhalb seiner Grenzen (Kinova, Franka, Spot, R2, Greiferfinger);
sie werden auf die nächste Grenze gestellt. Danach steht jeder der 254 auf
dem Podest still.

Was die Schritte tun und warum:

- **Materialien vor dem Import.** Die Collada-Dateien bringen Materialien
  des alten Standard-Shaders mit; in URP sind sie magenta. Schritt 2 löst
  sie aus den Modellen heraus und stellt sie um. Er muss vor dem Import
  laufen, damit die Prefabs auf die umgestellten Dateien zeigen.
- **Import ohne Rückfragen.** Der URDF-Importer sucht `package://paket/...`
  relativ zum Ordner der URDF-Datei. Im Datensatz liegen die URDFs aber in
  `paket/urdf/`, die Netze in `paket/meshes/`, und für jedes Netz fragt der
  Importer in einem Dialog nach. Das Werkzeug sucht die Dateien vorher
  selbst, schreibt eine aufgelöste Kopie der URDF nach
  `Assets/Robots/Generated/` und importiert diese. Fehlt eine Datei, wird
  die URDF nicht importiert, sondern im Bericht genannt.
- **Gleiche Namen.** Das Prefab heißt wie die URDF-Datei, und im gepinnten Stand ergeben 322 URDFs nur 293 Namen: manche Namen
  kommen mehrfach vor (`panda`, `ur5`, `fetch` ...). Die
  Quellen werden in sortierter Pfadreihenfolge versucht; **die erste ohne
  offensichtlichen Mangel gewinnt** (fehlendes Netz, leerer Materialplatz,
  kein Articulation Body oder kein bewegliches Gelenk, Ausnahme beim
  Import). Die übrigen stehen mit Grund im Bericht. Nichts wird still
  überschrieben.
- **Nichtssagende Dateinamen.** Heißt die URDF-Datei nur `model`, `robot`,
  `robots`, `urdf`, `main`, `default`, `description`, `robot_description`,
  `base`, `arm`, `test`, `example`, `simple` oder `full`, heißt das Prefab
  `<paket>_<name>`. Das Paket ist der nächste Ordner über der Datei, der
  kein Ablageordner ist (`urdf`, `urdfs`, `robots`, `robot`, `model`,
  `models`, `xacro`, `xacro_generated`, `description`). Aus
  `spot_base_urdf/model.urdf` wird `spot_base_urdf_model`, aus
  `kuka_iiwa/model.urdf` wird `kuka_iiwa_model`. Alle anderen Namen bleiben,
  wie sie sind, damit Verweise über den Namen (`ur5`, `panda`,
  `kr10r1100sixx`) weiter stimmen. Die Liste erweitert `-genericNames a;b`.
  Der Bericht nennt jede Umbenennung (`renamed`) und, zum Nachsehen, jeden
  Namen, der in mehreren Paketen vorkommt (`sameNameInSeveralPackages`).
- **Verankern.** Jedes Prefab bekommt genau eine Articulation-Wurzel, die
  unbeweglich ist, ohne Schwerkraft und mit scharfen Antrieben. Sonst
  fällt der Arm vom Fuß, sobald die Physik läuft.
- **Die Tastatursteuerung des Importers wird abgeschaltet.** Der
  URDF-Importer hängt an jeden Roboter sein Demo-Skript
  `Unity.Robotics.UrdfImporter.Control.Controller` ("Press left/right arrow
  keys to select a robot joint"): Es blendet diese Zeile ein, hängt an jedes
  Glied ein `JointControl`, setzt die Kraftgrenze der Antriebe auf null und
  färbt das gewählte Glied rot. Der Import lässt es am Prefab, schaltet es
  aber aus (`enabled = false`); ein ausgeschaltetes Skript bekommt weder
  `Start` noch `Update` noch `OnGUI` und tut deshalb nichts. Wer es haben
  will, setzt im Inspector am Wurzelobjekt des Roboters den Haken bei
  *Controller*. Die Schau entfernt es beim Aufstellen ohnehin ganz. Der
  Bericht vermerkt es je Roboter (`controlScriptDisabled`).
- **Ruhelage außerhalb der Grenzen.** Manche URDFs erlauben einem Gelenk
  die Nullstellung gar nicht (Kinova `joint_3` ab 0,33 rad, Franka FR3,
  KUKA KR 150). Das Antriebsziel wird dann auf die nächste Grenze gesetzt,
  und die Schau stellt das Gelenk beim Aufstellen gleich dorthin, statt es
  hinschwingen zu lassen. Der Bericht nennt je Roboter die Gelenke
  (`restPoseClamped`).

### y-up oder z-up: wie die Achse entschieden wird

Die URDF selbst ist eindeutig (REP-103: z nach oben, x nach vorn), und der
Importer rechnet Glieder und Gelenke richtig um. Offen ist nur, wie die
**Netzdateien** liegen. Der Schalter `chosenAxis` des Unity-Importers tut
genau eines: Bei *z* dreht er jedes Sichtnetz und jedes Kollisionsnetz um
`Euler(-90, 0, 90)`, bei *y* (Vorgabe) lässt er sie, wie Unity sie geladen
hat. Gelenke, Primitive und Trägheitsdaten fasst er nie an. Je Format kommt
ein Netz so an:

| Format | was passiert | richtig mit |
|---|---|---|
| STL | der Importer liest es selbst und rechnet ROS-Achsen in Unity-Achsen um | y |
| DAE (Collada) | der `ColladaAssetPostProcessor` des Importers dreht es nach seinem `<up_axis>` (im Datensatz 729 × `Z_UP`, 229 × `Y_UP`) | y, solange die Angabe stimmt |
| OBJ | trägt keine Achse; Unity liest es als y-up, ROS und Drake schreiben es z-up | z |

Ein globaler Schalter kann einen Roboter, der Formate mischt, also nicht
richtig machen. Das Werkzeug importiert deshalb mit *y* und dreht **jedes
OBJ-Netz einzeln** so, wie *z* es täte (`objMeshesTurned` im Bericht).

Danach prüft es ohne Menschenauge, ob der Roboter plausibel steht: Die Netze
jedes Glieds müssen von seinem Ursprung aus mindestens 35 % des Weges zum
nächsten Gelenk reichen (ein um 90° gedrehtes Netz ragt zur Seite), und
Kollisionsprimitive müssen in den eigenen Netzen liegen. Ist der Anteil der
bestandenen Prüfungen unter 0,9, importiert es noch einmal mit *z* und
nimmt das deutlich bessere Ergebnis. Bleiben beide unter 0,9, steht im
Bericht "NOT plausible with either axis, look at it". `-axis y|z` erzwingt
eine Achse, `-axis both` importiert jeden Roboter zweimal und schreibt
beide Werte auf (zum Prüfen der Prüfung).

Ergebnis an Florians Bibliothek (14./15.11.): Mit dem falschen Schalter
(*z* für alle) fallen 205 von 269 Robotern durch, mit dem neuen Weg 8. Die
8 sind keine nachweislich falschen Roboter, sondern solche, bei denen die
Prüfung nichts Eindeutiges sagt (`ur5`, `universalUR5`, `irb6640_185_280`,
`irb4400l_30_243`, `schunk_lwa4p`, `schunk_lwa4p_robot`,
`atlas_convex_hull`; `schunk_pg70` wurde auf *z* umgestellt). Diese lohnen
einen Blick.

### Eine alte Bibliothek umstellen

Wer schon eine Bibliothek aus dem alten Fenster hat (`Assets/Robots/Prefabs`
mit `imported_robots.json`), lässt das Skript einfach darüber laufen:

- Der Datensatz ohne `.git` wird genommen, wie er ist ("commit unknown").
  Was das alte Werkzeug darin erzeugt hat (STL-Prefabs, Netze,
  `Materials`-Ordner), stört nicht: Ein STL-Prefab, dessen Netze alle da
  sind, wird wiederverwendet, ein beschädigtes neu erzeugt. Ein eigener
  Aufräumschritt ist nicht nötig. Wer trotzdem sauber anfangen will, löscht
  `Assets/Robots/repo` und lässt den Klon neu laufen.
- Alte Prefabs ohne Herkunftsvermerk werden unter demselben Namen ersetzt.
- **Was das alte Werkzeug erzeugt hat und der neue Import nicht mehr**,
  bleibt liegen: Roboter ohne bewegliches Gelenk, solche mit fehlenden
  Netzen, und `model`/`robot`, die jetzt `<paket>_<name>` heißen. Die
  Prüfung schlägt deshalb beim ersten Lauf an ("not in the import
  report"), und der Importbericht nennt sie unter `stalePrefabs`. Diese
  Prefabs aus `Assets/Robots/Prefabs` herausnehmen (mit ihrer `.meta`),
  dann Prüfung und Tests noch einmal: Bei Florians Bibliothek waren es 7.
- Vergleichen lässt sich alt gegen neu mit zwei Schnappschüssen:
  `-executeMethod SmartXR.RobotImport.RobotLibraryBatch.Snapshot -prefabOut
  <ordner> -snapshotOut <datei>` je Ordner, dann
  `python Assets/SmartXR.RobotImport/Tools~/bibliothek-vergleichen.py alt.json neu.json --report RobotImportLogs/robot-library-import.json`.

### Den Bericht lesen

`RobotImportLogs/robot-library-import.json`, je Roboter:

| Feld | Bedeutung |
|---|---|
| `status`, `reason` | `imported`, `failed` (mit Grund) |
| `candidates` | alle Quellen dieses Namens: wer gewonnen hat, wer übersprungen wurde und warum |
| `renamedFrom`, `renameReason` | ursprünglicher Name bei `<paket>_<name>` |
| `axis`, `axisScoreY`, `axisScoreZ`, `axisDecision`, `axisFailedLinks` | Achsentscheidung und die Prüfungen, die nicht bestanden wurden |
| `objMeshesTurned`, `daeYUp`, `daeZUp` | gedrehte OBJ-Netze, Collada-Dateien nach Achsangabe |
| `anchoring`, `restPoseClamped` | Verankerung, Gelenke auf ihre Grenze gestellt |
| `controlScriptDisabled` | Tastatursteuerung des Importers ausgeschaltet |
| `filledMaterialSlots` | leere Materialplätze, mit Grau gefüllt |

Oben im Bericht: `renamed`, `sameNameInSeveralPackages`, `stalePrefabs`,
`robotsWithRestPoseClamped`.

### Was wo landet

| Ort | Inhalt |
|---|---|
| `Assets/Robots/repo/` | der Datensatz, plus Netze und Materialien, die Unity und der Importer daneben erzeugen |
| `Assets/Robots/Generated/` | aufgelöste URDF-Kopien und die Materialien des Importers, je Roboter ein Ordner |
| `Assets/Robots/Prefabs/` | die Bibliothek: ein Prefab je Robotername |
| `RobotImportLogs/robot-library-import.json` | Importbericht, nach jedem Roboter fortgeschrieben: gefunden, importiert, gescheitert mit Grund, übersprungene Duplikate und wer gewonnen hat |
| `RobotImportLogs/robot-library-check.json` | Prüfbericht je Prefab |
| `RobotImportLogs/a6-katalog.txt`, `a7-podest.txt` | Ergebnisse der PlayMode-Tests |
| `RobotLibraryBundles/<Plattform>/roboter` | das Bundle für Builds (Schritt 7) |

Löschen und neu bauen: `Assets/Robots/Prefabs`, `Assets/Robots/Generated`
und die Berichte dürfen weg; der Datensatz unter `repo` bleibt und wird
beim nächsten Lauf wiederverwendet.

### Die Bibliothek in einem Build

Im Editor liest die Schau `Assets/Robots/Prefabs` über die
Asset-Datenbank. Die gibt es im Build nicht. Dafür gibt es das Bundle aus
Schritt 7, und je Plattform einen Weg, es dem Player zu geben, **ohne** es
in jeden Build zu kopieren:

**Windows.** Das Bundle bleibt, wo es ist; der Player wird darauf
verwiesen. Drei Möglichkeiten, die erste gefundene gilt:

```powershell
SMART-XR.exe -robotLibrary D:\pfad\RobotLibraryBundles     # Kommandozeile
$env:SMARTXR_ROBOT_LIBRARY = 'D:\pfad\RobotLibraryBundles' # Umgebungsvariable
# oder eine Datei robot-library.txt neben der exe, erste Zeile ist der Pfad
```

Der Pfad darf auf den Ordner zeigen (der Player hängt `Windows/roboter`
an) oder direkt auf die Bundledatei; ein relativer Pfad gilt ab dem Ordner
der exe. Neu bauen muss man das Bundle nur, wenn sich die Bibliothek oder
die Unity-Version ändert, nicht bei jedem Build.

**Android (Quest).** Ein Bundle für Android bauen (`-bundleTarget Android`,
braucht *Android Build Support*), dann eins von beiden:

- aufs Gerät schieben, die ganze Bibliothek, ohne neuen APK:
  ```bash
  adb push RobotLibraryBundles/Android/roboter /sdcard/Android/data/<paketname>/files/roboter/Android/roboter
  ```
- oder eine **Auswahl** in den APK legen, wenn der Speicher knapp ist:
  `-bundleTarget Android -bundleFilter 'abbIrb120;ur5;panda' -bundleIntoStreamingAssets`
  schreibt nach `Assets/StreamingAssets/roboter/Android/`, und der nächste
  Build nimmt es mit. Der Ordner ist gitignoriert.

Die Reihenfolge, in der der Player sucht: Verweis (nur Windows/Desktop),
`persistentDataPath`, `StreamingAssets`. Das erste Bundle, das lädt, gilt;
die zwei mitgelieferten Modelle aus `Resources` kommen immer dazu.

**Geprüft am 16.11.2026 in echten Playern** (Testklon, 256 Roboter):

```powershell
# Bundle und Windows-Player bauen (Projekt nicht im Editor offen)
Unity.exe -batchmode -projectPath <P> -logFile bundle.log -executeMethod SmartXR.RobotImport.RobotLibraryBatch.Bundle -bundleTarget Windows
Unity.exe -batchmode -projectPath <P> -logFile build.log -executeMethod SmartXrBuild.Windows

# Ohne Brille prüfen: der Player schreibt, was er gefunden hat, und beendet sich
Builds\Windows\SMART-XR.exe -batchmode -logFile player.log -smartxrLibraryReport bericht.txt -robotLibrary <P>\RobotLibraryBundles
```

| Weg | gefundene Modelle | davon ladbar |
|---|---|---|
| ohne Verweis | 2 (KR 10, SO-101 aus `Resources`) | 2 |
| `-robotLibrary <ordner>` | 257 (256 im Bundle, dazu SO-101; der KR 10 steckt in beiden) | 257 |
| `SMARTXR_ROBOT_LIBRARY` | 257 | 257 |
| `robot-library.txt` neben der exe, absoluter Pfad | 257 | 257 |
| `robot-library.txt`, relativer Pfad `..\..\RobotLibraryBundles` | 257 | 257 |

Der Player läuft dafür mit `-batchmode` ohne Brille: OpenXR meldet nur, dass
kein Headset da ist, und die Schau startet trotzdem. `-smartxrLibraryReport
<datei>` ist eine Diagnose in `ShowcaseRobots`: Ohne das Argument passiert
nichts; mit ihm lädt der Player jedes gefundene Modell einmal, schreibt
Herkunft, Zahl und Namen in die Datei und beendet sich. Der Windows-Player
selbst ist 145 MB groß, das Bundle mit 256 Robotern 426 MB; es wird nicht
mitkopiert.

Android, ebenfalls am 16.11. gebaut (`-buildTarget Android`; Bundle mit
`-bundleFilter`, das hier 20 Roboter traf, 77 MB): Der APK ohne Bibliothek
hat 53,8 MB, mit der Auswahl in `StreamingAssets`
(`-bundleIntoStreamingAssets`) 110,6 MB. Ein Gerät war nicht angeschlossen;
das Laden vom Headset (`adb push` nach `persistentDataPath` oder aus dem APK)
ist deshalb noch nicht in einem laufenden Player geprüft. Dort zeigt
`adb logcat -s Unity` die Zeile `[Showcase] Robot models, ...` mit Herkunft
und Namen.

## Wenn nichts gefunden wird

Dann ist nichts kaputt. Die Stände schreiben auf ihre Tafel, woher Modelle
kämen, und zeigen das Skelett. Der Satz dort kommt aus
`ShowcaseRobots.Origin` und sagt auch, wo der Lader gesucht hat.

## Die zwei, die mitkommen

Sie liegen im Paket `com.github.hka-imp.robotmodels`, und ihre Herkunft ist
in dessen `NOTICE.md` belegt. Hier die Kurzfassung.

### KUKA KR 10 R1100 sixx

1. [ros-industrial/kuka_experimental](https://github.com/ros-industrial/kuka_experimental),
   Paket `kuka_kr10_support`. Repository unter **Apache-2.0** (geprüft am
   09.11.2026), `package.xml` sagt `BSD`. Beide freizügig.
2. Über [Daniella1/urdf_files_dataset](https://github.com/Daniella1/urdf_files_dataset)
   (MIT), Unterbaum `ros-industrial/xacro_generated/kuka/`, der die
   xacro-Umwandlung schon erledigt hatte.
3. Mitgeliefert ist die **umgewandelte** Geometrie, nicht die STL-Quellen.

Das ist derselbe Roboter, dessen Abmessungen und Gelenkgrenzen die Schau
rechnet und dessen Achssteifigkeiten im Steifigkeitsmodul stehen.

### SO-101

1. [TheRobotStudio/SO-ARM100](https://github.com/TheRobotStudio/SO-ARM100),
   **Apache-2.0** (geprüft am 09.11.2026): keine abweichenden Bedingungen
   für CAD- und STL-Dateien, keine Einschränkung auf nicht-kommerziell.
2. [Pavankv92/lerobot_ws](https://github.com/Pavankv92/lerobot_ws), Commit
   `49686a8`, Apache-2.0, liefert die ROS-Beschreibung. Unsere Kopie ist in
   sieben Dateien gepatcht, dateiweise verglichen und in der
   [Lizenzübersicht](Licensing.md) aufgelistet.
3. Das Prefab ist der URDF-Import daraus.

### Was die Prüfung nicht sagt

Geprüft wurde, was die Quellen **sagen**: ausdrückliche Apache-2.0-Lizenzen,
keine Ausnahme für Netze, kein Hersteller als Rechteinhaber genannt. Nicht
geprüft — und von keiner Quelle beantwortet — ist, ob die Beitragenden das
Recht hatten, aus Hersteller-CAD abgeleitete Geometrie zu lizenzieren.

Der Unterschied zu `MASTER_Studio`, das deshalb gelöscht wurde, ist
trotzdem deutlich: Dort lag **keine** Lizenz auf den Dateien, und die
benannte Person sagte, sie könne das Recht nicht erteilen. Hier liegt eine
ausdrückliche Lizenz vor, erteilt von einem langjährigen öffentlichen
Projekt mit institutionellem Betreuer. Das ist eine Abwägung, keine
Gewissheit, und sie steht aufgeschrieben, damit jemand sie später anders
treffen kann.

Bei den 229 Modellen aus Daniellas Datensatz ist die Herkunft je Datei
**nicht** bekannt. Das ist der Grund, warum die nicht mitkommen.
