# Aenderungen

## [0.4.0] - noch nicht veroeffentlicht

### Jeder Stand ist ein Baustein

Jeder Stand traegt auf seiner Wurzel einen `FeatureBlock` (Paket blocks)
und als Aktivierung `ShowcaseActivation`: die Naehe-Regel, die bisher
`FeatureShowcase.Naechster` war (naechster Stand in der Ebene innerhalb
der Reichweite, ohne Betrachter der erste). Der Baustein stellt seine
Ansprueche im Namen des Standes (`ClaimsAs`), damit die Schau-Politik
greift, und sperrt die Buehne, solange der Stand schlaeft: Collider aus,
Canvas-Gruppen nicht bedienbar. Bisher war ein schlafender Stand nur
unsichtbar (der Vorhang schaltet nur Renderer), Griffe und Trigger blieben
greifbar. Wer `ShowcaseActivation` von einem Stand entfernt, macht ihn
"immer an"; die Schau laesst dann mehrere Staende zugleich laufen. Die Schau
setzt `BlockViewer.Provider` auf `ShowcaseRig.Viewer`. Play-Mode-Test
`StandAlsBausteinTests`.

### Einstellungen und Ebenen beim Vermittler

Die Schalter "frames in front" und "Panel: layer/scene" sind an die
Einstellungen `framesInFront` und `panelsAsLayers` gebunden
(`SettingControl`, Paket blocks). Besitzer ist `FeatureShowcase.Settings`,
kein Stand, damit die Schalter am schlafenden Stand 0 gelten. `BoardLayer`
beansprucht je Tafel eine Ebene (`ResourceKey.Layers`); die Kapazitaet sind
die freien Unity-Schichten 8 bis 31 (`LayerCapacity`, fuer Tests
`CapacityOverride`). Ohne Zusage bleibt eine Tafel Weltflaeche, bei Entzug
faellt sie zurueck. Tests in `TafelAlsEbeneTests`.

### IK-Podest als Baustein

`IkPedestal` (Runtime) und `Prefabs/IkPedestal.prefab`, gebaut von
`ShowcasePrefabs.BuildIkPedestal` (Editor, `[BlockPrefabBuilder]`). Ein
Sechsachser auf einem Podest, dessen Arm einem greifbaren Ziel live folgt,
ohne Schau lauffaehig. Kette, Grenzen und Loesungswahl wie Stand 1
(`FeatureShowcase` macht die Hilfen dafuer `internal`). Play-Mode-Test
`IkPodestTests`.

### Hilfen aus dem Projekt uebernommen

`TargetGripperShape` und `WaypointLabels` liegen jetzt in der Schau
(Namensraum `SmartXR.Showcase`), vorher in `SmartXR.Showcase.Integration`
(Assembly-CSharp). GUIDs unveraendert.

### Lektionstafel als Baustein

Neue optionale Assembly `SmartXR.Showcase.Tcs` (`Runtime.Tcs`, nur mit
`com.github.hka-imp.tcs`): `LessonBoard` mit Feld `ChapterFile` und
`LessonSources`, bisher Teil von `ShowcaseLessons` in Assembly-CSharp.
`Prefabs/LessonBoard.prefab`, gebaut von `LessonPrefabs.BuildLessonBoard`
(`Editor.Tcs`). Play-Mode-Tests `LektionstafelTests` (`Tests.Tcs`).
Das IK-Podest traegt kein Kapitel mehr im Feld (es war ein Titel, keine Datei).

## [0.3.0] - noch nicht veroeffentlicht

### Versuch: Tafel als Compositor-Ebene (optional)

Neue Assembly `SmartXR.Showcase.Layers` (`Runtime.Layers`), nur uebersetzt,
wenn `com.unity.xr.compositionlayers` (ab 1.0), OpenXR und die XR
Interaction Toolkit im Projekt sind. Sie meldet sich bei `BoardLayerHook` an
und zeigt die Tafel von Stand 0 auf Wunsch als Quad-Ebene unter der Szene
(Underlay mit ausgestanztem Loch, `Hidden/SmartXR/BoardLayerHole`), UI ueber
`InteractableUIMirror`. Knopf *Panel: layer/scene* am Stand; ohne Knopfdruck
an, wenn das OpenXR-Feature aktiv ist und eine Brille laeuft. Nur am wachen
Stand. Auf der Quest bittet `MetaLayerFilter` den Compositor um
Supersampling (`XR_FB_composition_layer_settings`, angefordert von
`MetaLayerFilterFeature`). Die Features schaltet
`ShowcaseLayersSetup.Enable` ein. Neu in der Schau dafuer:
`ShowcaseStation.Board` und `ShowcaseStation.OnSleep`.

### Rig ohne Vorbild

Ein Rig unter `Resources/showcase/rig` ohne Kamera ist fast immer eine
Variante, deren Vorbild fehlt (XR-Beispiele nicht importiert). Die Schau
stellt dann nicht mehr den Platzhalter auf, sondern die Ersatzkamera, und die
Warnung nennt genau die fehlenden Beispiele (`ShowcaseRig.RequiredSamples`).
*Register rig* ist nur noch der Notweg: Das Projekt liefert `rig.prefab` mit.

### Showcase statt Schau

"Schau" war ein Relikt der deutschen Fassung. Das Rig liegt jetzt unter
`Resources/showcase/rig`, das Menü heißt *SMART-XR/Showcase/Register rig*,
das Szenenobjekt *SMART-XR Showcase*.

### Pause ist ein Zustand der Station

`ShowcaseStation.Paused`, `SetPaused` und `PausedChanged`. Der Pause-Knopf
und der Stand teilen sich den Zustand: Ein Stand, der von sich aus anhalten
muss (Stand 13, sobald der Werkzeugpunkt gezogen wird), ruft `SetPaused`, und
der Knopf zeigt *Play*.

### Dreibeine immer obenauf

`FrameDrawer.AlwaysOnTop` (Standard an) zeichnet Achsen und Beschriftungen
durch den Roboter hindurch, über den neuen Shader `SmartXR/Overlay` und den
Overlay-Shader von TextMeshPro. Dazu `dashed` und `labelColor` an
`DrawFrame`: Stand 13 zeigt DH gestrichelt, URDF durchgezogen, das gewählte
Gelenk rot.

### Die Stände

- **2:** Der Kreis sucht auch seine Mitte und liegt jetzt neben der Säule,
  wo vier von acht Haltungen überall fahrbar sind; die Tafel rechnet beim
  Aufbauen aus, welche. Knöpfe mit Zustand.
- **5:** Magenta Linie für den verlorenen Freiheitsgrad, *Null-space motion*
  entlang einer Lösung von J·q̇ = 0, mit Drift und σ_min auf der Tafel.
- **8:** Werkzeugrahmen, Fußrahmen und Fußdrehung am Werkzeugpunkt per Knopf,
  Roboter ausblendbar. Behoben: Die Matrix zeigte die Weltpose statt der Pose
  im Fußrahmen.
- **13:** URDF- und DH-Rahmen getrennt schaltbar, alle nummeriert.

### Die Schau spricht Englisch

Alles, was der Betrachter liest, und alles in der Konsole: Tafeln, Knöpfe,
Messwerte, Urteile des Kinematikpakets, Tooltips. Die Zahlen auch: Beim Start
wird die unveränderliche Kultur gesetzt, damit auf einem deutschen Rechner
keine Kommas in englischen Sätzen stehen. Kommentare und diese Doku bleiben
vorerst deutsch.

### Ein Test, der Bilder macht

`SchaubilderTests` rendert jeden Stand aus Betrachtersicht in PNGs, dazu die
Tafel, das Bedienfeld und einmal die Rückseite. Er läuft nur, wenn
`SMARTXR_SCHAUBILDER` einen Ordner nennt. Vier Befunde aus dem ersten Bild
standen in keiner Brillenrunde: Beschriftungen im Raum zu groß (jetzt 0,45),
Messwertkasten lief nach oben in den Text (jetzt 15 cm, Schrift schrumpft),
Kopfzeile mit alter Nummer nach dem Sortieren, Dezimalkommas.

### Dritte Brillenrunde, die Handgriffe

- **Alle Dreibeine waren weiß.** `FrameDrawer` setzte Farben als Vertexfarben,
  und URP Unlit liest keine. Jetzt ein Material je Farbe. Ein Fehler, fünf
  Stände.
- **"Dreibeine ein/aus" an Stand 0 tat nichts**: Der Takt zeichnete jedes Bild
  neu.
- **Tafeln hoverten von hinten.** XRIs Raycaster ignoriert abgewandte Flächen
  standardmäßig nicht; jetzt gesetzt, dazu eine undurchsichtige Rückwand.
- **Stand 5, dritte Bahn hielt an**: A2 lief über seine Grenze (-190°). Der
  Winkel der Schultersingularität wird jetzt gesucht (-156°) und der Hub kehrt
  vor den Grenzen um.
- Input System allein (`activeInputHandler` 1); kein Code brauchte mehr den
  Input Manager.

### Zwei Brillenrunden abgearbeitet

Florian ist die Schau zweimal in der Brille durchgegangen. Von den 28 Punkten
daraus sind 22 behoben. Was bleibt, sind Vorhaben und keine Handgriffe: die
einhüllende Fläche an Stand 6, die Schraubendarstellung für den Nullraum, drei
neue Stände, und ein Docker-Problem, das nicht zur Schau gehört.

### Stand 7 hatte drei Fehler, nicht einen

Beobachtet war: *"die gelbe kugel und die frames soll/erreichbar liegen
auseinander. der so101 rendert aber bewegt sich nicht"*. Gemessen waren das
32 bis 66 cm Abstand und **null** von zwölf lösbaren Stellen.

- **Zwei Rahmen.** Die Kugel stand in Bühnenkoordinaten, die Zielpose wurde mit
  dem statischen Rahmen der Schau umgerechnet und mit dem eigenen Fußrahmen des
  SO-101 zusammengesetzt. Alle anderen Stände zeigen den KR 10, dessen Rahmen
  zufällig der statische ist; deshalb fiel es nur hier auf.
- **Der falsche Löser.** Der Stand nahm `NumericIkSolver`. Für fünf Achsen ist
  `FiveAxisIk` da, mit der Rangfolge Position vor Ausrichtung.
- **Eine Bahn aus festen Zahlen.** Radius 0,28 m passte zum gerechneten Arm.
  Jetzt wird die Bahn aus der Kette abgeleitet und ihr Radius gesucht statt
  gesetzt: 0,050 m bei einer vollen Streckung von 0,559 m.

Belegt durch den neuen `FuenfachsstandTests`: Abstand 0,1 mm, Weg 33,7 mm.

### `ShowcaseRig`: die drei Fälle, ausformuliert

- `Expectations` nennt fünf Erwartungen, jede mit ihrer Folge. `Check` hält ein
  Rig dagegen und warnt mit genau dem Satz, der verletzt ist.
- `Register(rig)` für ein nachgeladenes Rig, `Rescan()` für eines ohne bekannten
  Zeitpunkt, `Viewer` und `ViewerChanged` für Module, die warten müssen.
- **Behoben:** Der Betrachter war die Wurzel des Rigs und nicht seine Kamera.
  Die Wurzel liegt am Boden und bleibt stehen, wenn der Träger im Raum einen
  Schritt macht.
- **Behoben:** `Check` suchte den Zeigestrahl unterhalb der Kamera. Die Strahlen
  hängen an Händen oder Controllern, also an Geschwistern.

### `ShowcaseStation`

- `Explain(text)` tauscht die Erklärung auf der Tafel. Für Stände, die auf
  Knopfdruck etwas anderes zeigen: Stand 5 schaltete durch Handgelenk, Ellbogen
  und Schulter und erklärte in allen drei Fällen das Handgelenk.
- Die Überschrift bleibt auf einer Zeile und wird notfalls kleiner, bis 34.
  Vorher durfte sie umbrechen, ihr Kasten war aber eine Zeile hoch.
- Messwerte und der Hinweis *Näher kommen* lagen beide im unteren Streifen.
- Das Bedienfeld trägt acht Knöpfe statt sechs, und `AddButton` warnt beim
  neunten. Der ROS-Stand hatte genau sechs; ein siebter wäre unsichtbar
  herausgefallen.

### Die Stände

- **0** A1 schwingt um 90 Grad statt um 0: Der Arm fuhr durch die Tafel. Alle
  sechs Winkel laufen jetzt neben ihren Grenzen mit und färben sich, wenn einer
  seiner Grenze nahe kommt.
- **1** Die Abweichung Soll zu TCP steht als Zahl auf der Tafel.
- **2** Der Text sagt, dass von acht gerechneten Haltungen nicht acht fahrbar
  sind: gemessen im Mittel 3,9, nie weniger als 2.
- **5** Je Art eine Erklärung. Neuer Knopf *Hineinspringen* hält den Arm genau
  in der Singularität an.
- **6** Erreichbar und geschickt sind erklärt.
- **8** Die Matrixtafel war um 180 Grad gedreht und damit von hinten zu sehen.
  Sie steht jetzt unten mittig vor dem Podest, um 20 Grad aufgestellt.
- **9** Pfeil, Spur und Werkzeugbahn sind einzeln erklärt.
- **11** Neuer Knopf *Vorgabebahn laden*: vier Wegpunkte als flacher Bogen vor
  dem Greifer, am Werkzeugrahmen aufgehängt.
- **12** Die Antriebsart steht in Klartext. realvirtual kommt nicht mehr vor:
  Was nicht benutzt wird, kann nicht fehlen.
- **13** Zwei Skelette in zwei Farben, blau die Kette, orange das abgeleitete
  Modell. Schrift von 3,2 auf 2,0.

### Benannt

`Kugel(...)` nimmt einen Namen, und die Zielkugeln heißen `Ziel`. Nicht zum
Schmuck: Ein Test, der einen Stand von außen prüfen soll, findet seine Teile
nur über Namen, und `Sphere` ist keiner.

## [0.2.0] - noch nicht veroeffentlicht

### Das Rig kommt nicht mehr aus dem Paket: `ShowcaseRig`

Die Szene des Pakets trug das XR-Rig als Prefab-Instanz, und dieses Prefab
liegt in den Beispielen der XR Interaction Toolkit, also im **Projekt**. Beim
Empfaenger ist es nicht da, und er sieht ein fehlendes Prefab, ohne zu
erfahren, welches. `tools/modul-pruefen.py` nannte es ein Leck, und das war
richtig.

Jetzt sucht `ShowcaseRig` den Betrachter auf drei Wegen: ein Rig in der Szene
(erkannt an `Camera.main`), ein Rig unter `Resources/schau/rig`, oder eine
Ersatzkamera in der Ringmitte samt Satz, was zu tun ist. Dasselbe Muster, das
`ShowcaseRobots` fuer die Modelle benutzt: Das Paket laedt ueber einen
verabredeten Namen und nicht ueber eine Kennung.

Das Menue *SMART-XR/Schau/Rig anmelden* legt ein Rig an die verabredete
Stelle, einmal je Projekt. Danach ist das Paket **dicht**: kein Verweis nach
draussen.

### Die Reihenfolge auf dem Ring liegt fest

Die Schau baut ihre zehn Staende in fester Folge. Alles danach meldet sich
ueber `Extend` an, und wer zuerst anmeldet, haengt davon ab, in welcher Folge
Unity die Assemblies laedt. Zugesichert ist das nicht: Derselbe Stand landete
heute auf Platz 13 und morgen auf Platz 10, und ein Bild aus der Brille passte
zu keinem zweiten.

`NewStation` nimmt jetzt einen `order`, und nach allen Anmeldungen wird einmal
sortiert, nach Schluessel und dann nach Titel. Neu dafuer sind
`ShowcaseStation.Title`, `ShowcaseStation.Slot` und
`ShowcaseStation.MoveToSlot`. Die Schau protokolliert die Reihenfolge, damit
sie nachpruefbar ist.

### Ein README

Das Paket hatte keines. Jetzt steht dort, was die drei Kopplungen sind, wie
der Ring vermessen ist und was die fuenf Play-Modus-Tests pruefen.

## [0.1.0] - noch nicht veroeffentlicht

Erste Fassung als Paket. Vorher lag die Schau unter
`Assets/SmartXR.Showcase` im Anwendungsprojekt.

### Die Schnittstelle ist englisch

Benannt wurden Typen und oeffentliche Glieder: aus `NeuerStand` wurde
`NewStation`, aus `stand.Knopf(...)` `stand.AddButton(...)`, aus
`ShowcaseModell` `ShowcaseModel`, aus `ShowcaseSzenenInhalt`
`ShowcaseSceneContent`. Zusammen etwa 90 Namen in 30 Dateien.

Sichtbare Texte sind **nicht** uebersetzt: Tafeln, Knopfbeschriftungen und
Protokollzeilen bleiben deutsch, weil die Lehre deutsch ist. Kommentare
bleiben deutsch und sind neutral verfasst, ohne Personen und Daten.

Parameternamen und Rumpfvariablen sind noch deutsch. Das ist Stufe 2 und
steht in `docs/Namen.md` samt vollstaendigem Glossar.

Belegt ist die Umbenennung durch die Messwerte: Flansch 0,000 mm,
groesster Rahmenabstand 515,0 mm, 13 Staende im Rundgang -- dieselben
Zahlen wie vorher.

### Enthalten

- Ring mit 16 Plaetzen, Radius aus Plaetzen und Abstand gerechnet.
- Zehn gerechnete Staende zur Kinematik.
- `ShowcaseSceneContent`: Staende, deren Inhalt in der Szene steht.
- `ShowcaseRobots`: Modelle aus `Resources/roboter`, aus einem
  AssetBundle unter `persistentDataPath` oder aus `StreamingAssets`.
- Menue *SMART-XR/Schauszene anlegen*.
