# Änderungen

Dieses Projekt folgt [Semantic Versioning](https://semver.org/lang/de/).

## [0.6.2] — noch nicht veröffentlicht

### `PoseGlyph`: ein Bild für jede 6-DoF-Pose
Neu in `SmartXR.Kinematics.Visuals`. Echtes rechtshändiges Dreibein (rot x,
grün y, blau z über `RealFrame.XInUnity` usw.) plus ein kleiner
Parallelgreifer: Finger in Anfahrrichtung, Öffnung entlang realem y, der
Finger auf +y orange mit Marke. Zwei Stile: `Solid` (Griff, mit Kugel, die
als einziges Teil einen Collider tragen darf) und `Ghost` (blass, ohne
Collider, kann mit `Follow` einem Transform folgen). `ApproachFrom` liest die
Anfahrrichtung vom Handgelenk zum Werkzeugpunkt. Additiv.

Der Ziehgriff des `RobotController` baut jetzt dieses Bild (die Kugel heißt
weiter „Kugel", gleich groß, gleicher Collider). Neu: `ApproachReal` (beim
Erkennen der Kette gelesen) und `TargetGlyph`.

### `ReachabilityEnvelope`: einzelne Richtungen und der Hohlraum
`OuterRadius` gibt die äußere Grenze einer Richtung, dieselbe Suche wie
`Sample`, das sie jetzt selbst benutzt. `InnerRadius` misst die Grenze eines
Hohlraums von dessen Mitte aus, `FindHollowOnLine` findet diese Mitte auf
einer Geraden wie der Achse 1. Der Hohlraum eines Sechsachsers liegt um die
Schulter und nicht am Fuß: Vom Fuß aus ist die nächste Umgebung erreichbar
(ohne Kollisionsprüfung). Additiv.

### `RobotController` setzt `IKinematicState` um
Vier Module bauen auf diesem Vertrag auf: Steifigkeit, Jacobi, Arbeitsraum
und Vorwärtstransformation. Umgesetzt hatte ihn im Paket niemand, und
deshalb stand in jeder Einbauanleitung derselbe Satz: *„Eine Umsetzung von
`IKinematicState` bereitstellen und bei `Source` eintragen."*

Jedes Projekt musste also denselben Adapter schreiben, obwohl der
Controller alles dafür schon hat: Kette, Gelenkwerte in Kettenreihenfolge,
Fußrahmen, Bereitschaft. Jetzt genügt es, den Controller selbst einzutragen.

Ausdrücklich umgesetzt, damit die öffentliche Fläche gleich bleibt:
`GetChainJoints()` ist unverändert. `JointValues` benutzt einen
wiederverwendeten Puffer, weil die Darstellungsmodule ihn in jedem Bild
abfragen.

Additiv. Wer den Controller bisher benutzt hat, merkt nichts.

### `IKinematicState.Basis` heißt `Base`
Das war das einzige deutsche Glied in allen Paketschnittstellen. Es stand
mitten in einem Vertrag, den vier Module umsetzen, und war damit genau die
Stelle, die ein externer Nutzer zuerst tippt.

Mit ihm wandert `RobotController.BasisPose` nach `BasePose`. Die Änderung
trifft 36 Dateien: beide Pakete, alle vier Module, die Schau und die
Werkzeugskripte.

Gefunden wurde sie erst beim zweiten Hinsehen. Schnittstellen- und
Aufzählungsglieder tragen keine Sichtbarkeit, und die erste Zählung hatte
nach `public` gesucht. Wer künftig deutsche Namen zählt, zählt auch ohne.

Brechend, aber 0.6.2 ist nicht veröffentlicht: Betroffen ist nur dieses
Projekt, und dort ist die Änderung vollständig ausgeführt und mit
grünen Tests belegt.

### `FrameDrawer` lässt sich für VR einstellen
Dieselbe Geschichte wie beim `VectorDrawer` in 0.6.1, eine Datei weiter:
Achsenlänge, Linienbreite und Schriftgröße lagen nur als serialisierte
Felder vor, und wer den Zeichner zur Laufzeit anlegt, bekommt 15 cm Achsen
mit 3 mm dicken Linien. Auf dem Bildschirm richtig, in der Brille ein Haar.

Neu sind `AxisLength`, `LineWidth` und `LabelSize`. `AxisLength` wirkt
sofort, die beiden anderen vor dem ersten `DrawFrame`: Linien und
Beschriftung entstehen mit ihrem Schlüssel und behalten, was sie dabei
bekommen.

## [0.6.1] — noch nicht veröffentlicht

### Der Vektorzeichner lässt sich für VR einstellen
`VectorDrawer` hatte seine Maße nur als serialisierte Felder: Liniendicke
6 mm, Spitze 25 mm, Spur 24 Punkte. Wer den Zeichner zur Laufzeit per
`AddComponent` anlegt, bekommt diese Vorgaben und kann sie nicht ändern.

Für einen Blick auf den Bildschirm sind sie richtig. Zwei Meter entfernt,
in einer Brille, ist eine 6 mm dicke Linie ein Haar, und 24 gemerkte
Punkte sind bei 60 Bildern je Sekunde keine halbe Sekunde Spur. Neu sind
deshalb `LineWidth`, `TipLength` und `MaxTracePoints`.

`LineWidth` muss vor dem ersten `DrawVector` stehen, weil die Linien dort
entstehen und ihre Dicke behalten. Die beiden anderen wirken sofort.

Additiv, nichts Bestehendes ändert sich: Ohne Zutun gelten dieselben
Werte wie bisher.

## [0.6.0] — 21.10.2026

### Die Bahnabarbeitung ist da
`IkPath.startPath()` war eine leere Hülle: Sie meldete sich einmal über
`StubNotice` und setzte zwei Flaggen auf false. Ein Ablauf, der Zielpunkte
setzt, verschiebt, als PTP oder LIN markiert und dann die Bahn startet, lief
damit bis zum letzten Schritt durch und tat nichts.

Jetzt steht dort eine Zustandsmaschine über `Path` mit `WaitForSeconds`,
`LoopPath`, `ForceStop` und `SpeedOverride`.

**Ankunft wird am Werkzeugpunkt gemessen, nicht an den Antrieben.**
`IJointActuator` kennt bewusst kein „angekommen": Ein Articulation Body und
ein eigenständiger Antrieb würden das verschieden beantworten. Der
Werkzeugpunkt ist für beide dasselbe.

**Punkt-zu-Punkt und Linear sind jetzt ein echter Unterschied.** Bei PTP
bekommt die Rückwärtsrechnung das Ziel direkt, jede Achse fährt mit ihrer
Geschwindigkeit, der Werkzeugpunkt beschreibt einen Bogen. Bei LIN wandert
ein Hilfsziel auf der Geraden vom vorigen zum nächsten Punkt, und die
Rechnung folgt ihm. Eine Rückwärtsrechnung allein liefert keine gerade Bahn:
Sie kennt nur den Endpunkt.

Zwei Absicherungen aus der Praxis: eine **Zeitgrenze je Ziel**, sonst hängt
eine Bahn an einem unerreichbaren Punkt für immer, und **gelöschte
Zielpunkte werden übersprungen**, weil sie zur Laufzeit verschwinden können.

Der Takt liegt als `Schritt(deltaZeit)` offen statt in `Update`. Eine
Zustandsmaschine, die ihre Zeit selbst aus `Time.deltaTime` zieht, lässt
sich weder prüfen noch zeitgerafft abspielen. **15 neue Tests**, die ohne
Roboter auskommen: `GetTCPPosGlobal` liefert die Lage des TCP-Transforms,
ein Test bewegt es von Hand und spielt damit einen ankommenden Roboter.

### Kleinigkeiten
- `MatrixDisplayPanel`: Vorgabebreite von 0,4 auf **0,5 m**. Eine Tafel, die
  in VR aus zwei Metern lesbar sein soll, braucht das.
- Zwei Kommentare in `Rigid4` und `VectorDrawer` nannten einen Ordner des
  Entwicklungsprojekts, den ein Fremder nie zu sehen bekommt. Sie nennen
  jetzt neutral „das Anwendungsprojekt".

## [0.5.0] — 20.10.2026

### Neu
- **Vierte und fünfte Assembly: `SmartXR.Kinematics.Drives`** in
  `Runtime.Drives/` und **`SmartXR.Kinematics.Drives.Realvirtual`** in
  `Runtime.Drives.Realvirtual/`. Damit reicht die Bibliothek von der reinen
  Rechnung bis zur Ansteuerung einer Szene:

  | Assembly | Stufe | Braucht | Inhalt |
  |---|---|---|---|
  | `SmartXR.Kinematics` | 0 | nichts | rechnen |
  | `SmartXR.Kinematics.Visuals` | 1 | nur Unity | zeichnen |
  | `SmartXR.Kinematics.Labels` | 1 | ugui + TMP | beschriften |
  | `SmartXR.Kinematics.Drives` | 2 | nur Unity | ansteuern |
  | `SmartXR.Kinematics.Panels` | 2 | UI Toolkit, gegatet | bedienen |
  | `…Drives.Realvirtual` | — | realvirtual, gegatet | Antriebsanbau |

  Inhalt von `Drives`: `IkSolver` (stellt die Achsen auf eine Zielpose),
  `IkTarget`, `IkPath`, `IJointActuator` samt `ArticulationJointActuator`,
  `RobotChainBuilder` (liest eine Kette aus der Szene), `RobotController`.

### Woher das kommt, und warum es hierher gehört
`Drives` lag in der SMART-XR-Anwendung unter `Assets/SmartXR/`. Es verweist
aber auf **nichts außer `SmartXR.Kinematics`** — kein XR, kein Input-System,
kein TextMeshPro. Es ist die Szenenseite desselben Themas, und ein Modul, das
Gelenke ansteuern will, musste bisher auf Projektcode zugreifen statt auf ein
Paket.

Assembly-Namen und Namensräume sind unverändert (`SmartXR.Kinematics.Drives`),
der Umzug ändert also für Aufrufer nichts.

### Sechste Assembly: `SmartXR.Kinematics.Panels`
`RobotControlPanel` liegt nicht mehr in `Runtime.Drives`, sondern in
`Runtime.Panels/` hinter `defineConstraints: ["SMARTXR_UITK"]`.

**Warum.** Ein Probelauf des Pakets in einem frisch angelegten, leeren
Unity-Projekt brach mit 30 Kompilierfehlern ab. Ursache: Das Bedienfeld
benutzt UI Toolkit (`UnityEngine.UIElements`), und `-createProject` legt
`com.unity.modules.uielements` **nicht** an. Im SMART-XR-Projekt ist das Modul
vorhanden, deshalb fiel es dort nie auf.

Die Folge war unverhältnismäßig: 418 Zeilen Bedienoberfläche nahmen die
gesamte Ansteuerungsebene mit — Gelenke, Ziele, Bahnen scheiterten an einem
Schieberegler. Jetzt entfällt ohne UI Toolkit genau diese eine Assembly und
sonst nichts, nach demselben Muster wie `Runtime.Labels` für ugui und TMP.

Namensraum bleibt `SmartXR.Kinematics.Drives`, ein bestehendes `using` trifft
also weiter. Assembly und Namensraum sind in Unity unabhängig voneinander.

**Belegt durch zwei Probeläufe** in leeren Projekten: ohne UI Toolkit werden
`Kinematics`, `Visuals` und `Drives` gebaut und `Panels` fällt weg; mit UI
Toolkit kommt `Panels` hinzu. Beide Male 129 von 129 Tests, keine
Kompilierfehler.

### Der Anbau
`Drives.Realvirtual` hängt hinter `defineConstraints: ["SMARTXR_REALVIRTUAL"]`
mit `versionDefines` auf `io.realvirtual.starter` und verschwindet ohne das
Paket. Es ist **kein** Eintrag in den `dependencies` dieses Pakets: Die
Bibliothek setzt realvirtual nicht voraus, sie nutzt es, wenn es da ist.
Dieselbe Bauweise wie bei `Labels` und TextMeshPro.

Die Alternative ist vorhanden, nicht nur gedacht: `ArticulationJointActuator`
steht neben `DriveJointActuator`, beide hinter `IJointActuator`.

## [0.4.0] — noch nicht veröffentlicht

### Neu
- `Rigid4`: starre 4×4-Transformationen als `double[,]`, Umrechnung nach
  Unity und zurück, Zugriff auf die Spalten. `double` und nicht `float`,
  weil ein Produkt aus sechs Gelenkmatrizen Fehler sammelt und auf einer
  Lehrfolie in der letzten Spalte nicht 0,49999 stehen soll.
- `Angles`: `WrapToPi`, `Delta`, Grad und Radiant in `double`.
- `VisualMaterial.Unlit(Color)` neben `Translucent(Color)` — für Linien,
  Pfeilspitzen und Koordinatenkreuze. Was eine Richtung zeigt, soll kräftig
  sein.
- `VectorDrawer` in `SmartXR.Kinematics.Visuals`: Vektoren als Linie mit
  Spitze, auf Wunsch gestrichelt und mit einer Spur der letzten
  Spitzenpositionen.
- **Dritte Assembly `SmartXR.Kinematics.Labels`** in `Runtime.Labels/` mit
  `FrameDrawer` (Koordinatenkreuze mit Beschriftung) und
  `MatrixDisplayPanel` (eine Matrix als Tafel im Raum, mit Hervorhebung
  einzelner Zeilen und Spalten).

  Sie hängt hinter `defineConstraints: ["SMARTXR_TMP"]` mit `versionDefines`
  auf `com.unity.ugui` und `com.unity.textmeshpro` und verschwindet, wenn
  beides fehlt. Grund: Beschriftung braucht TextMeshPro, und dieses Paket
  wirbt damit, dass der rechnende Teil reines C# ohne Fremdpakete ist. Wer
  nur rechnet, soll keine Schriftbibliothek mitziehen. Damit sind es drei
  Stufen in einem Paket: rechnen (nichts), zeichnen ohne Schrift (nur
  Unity), zeichnen mit Schrift (ugui und TMP).

### Umbenannt
- `EllipsoidMaterial` → **`VisualMaterial`**. Die Klasse war nie eine für
  Ellipsoide; dass die ersten beiden Nutzer welche zeichneten, war Zufall.
  Mit der Arbeitsraumhülle kam ein dritter Nutzer ohne Ellipsoid, mit
  `VectorDrawer` ein vierter, der ein deckendes Material braucht.
  `EllipsoidMaterial.Unlit()` für eine Pfeilspitze wäre auf Dauer nicht zu
  erklären gewesen. `Create` heißt jetzt `Translucent`.

### Woher das kommt, und was dabei gefunden wurde
`Rigid4`, `Angles` und `VectorDrawer` lagen in der SMART-XR-Anwendung, die
beiden ersten in einer Klasse namens `KR10Kinematics` — drei Dinge unter
einem Namen, der nur zu einem passte. Elf Dateien riefen sie auf, die
meisten nur für eine Matrixumrechnung, und schleppten dafür die Maße eines
bestimmten Roboters mit. Hier gibt es dazu nun Tests, und die haben vier
Fehler zutage gebracht:

- **`WrapToPi` zog 2π in einer Schleife ab.** Bei einem Winkel von 10⁹ waren
  das Milliarden Durchläufe, bei `NaN` lief sie endlos — jeder Vergleich mit
  `NaN` ist falsch, also wurde die Bedingung nie wahr. Jetzt
  `Math.IEEERemainder`.
- **`InverseRigid` liefert bei Skalierung still Unsinn.** Das stand nirgends.
  Jetzt im Kommentar und als Test: Bei Skalierung 2 kommt 4 heraus statt 1.
- **`VectorDrawer` und `FrameDrawer` suchten hart
  `"Universal Render Pipeline/Unlit"`.** In einem Built-in- oder
  HDRP-Projekt war das Material magenta — die Zusage „jede Renderpipeline"
  war gebrochen, ohne dass es auffiel.
- **Die Pfeilspitze wurde mit `Quaternion.LookRotation(richtung)` gedreht.**
  Das entartet, sobald der Vektor senkrecht steht, und ein senkrechter
  Geschwindigkeitsvektor ist bei einem Roboter kein Randfall. Jetzt
  `FromToRotation`.

Dazu drei Dinge, die Speicher und Rechenzeit kosteten: `ClearAll` zerstörte
in beiden Zeichnern die GameObjects, nicht die Materialien, und beide legten
je Linie ein eigenes Material an, obwohl die Farbe bei einem `LineRenderer`
aus dem Verlauf kommt. `FrameDrawer` legte sein Beschriftungsobjekt **ohne
Eltern** an — es landete in der Szenenwurzel und blieb dort liegen — und
suchte `Camera.main` je Bild und je Koordinatensystem, also bei sieben
Kreuzen siebenmal pro Bild.

In `MatrixDisplayPanel` steckte ein stiller Zahlendreher: Die Zellgröße
rechnete mit festen `376` und `232`. Die Breite passte zu den Ankern
(400 · 0,94 = 376), die Höhe nicht (300 · 0,80 = 240). Jetzt wird beides aus
den Ankern gerechnet.

## [0.3.0] — noch nicht veröffentlicht

### Neu
- `ReachabilityEnvelope`: tastet ab, wie weit ein Roboter in jede Richtung
  reicht — nach **erreichbar** (eine passende Ausrichtung genügt) oder
  **geschickt** (alle geprüften Ausrichtungen), mit Kegelausrichtungen als
  Zwischenstufe und Achsgrenzen als Zusatzbedingung.
- `TransformedKinematics`: legt den festen Versatz `Base` und `Tool` aus
  `KinematicModelChooser` vor und hinter eine Kinematik. Das machte bisher
  jeder Aufrufer von Hand — und wer es vergisst, bekommt Posen, die um den
  Werkzeugversatz daneben liegen. Ein Fehler, der richtig aussieht.

### Zwei Befunde aus den Tests
- **Die Abtastung muss von außen nach innen laufen.** Von innen nach außen
  hält sie am Rand des Innenhohlraums an und meldet das Loch statt der
  Hülle. Nahe der Hochachse ist das der Normalfall, nicht ein Randfall.
- **Das Loch in der Mitte kommt aus den Achsgrenzen, nicht aus der
  Armgeometrie.** Ohne Grenzen liegt unter der Hülle kein unerreichbarer
  Punkt: Der Arm klappt durch, und von den acht Konfigurationen eines
  Sechsachsers genügt eine. Beide Richtungen sind nachgerechnet.

## [0.2.0] — noch nicht veröffentlicht

### Neu
- `SymmetricEigen`: Eigenwerte und Eigenvektoren symmetrischer Matrizen
  beliebiger Größe nach dem zyklischen Jacobi-Verfahren, dazu Singulärwerte
  einer beliebigen Matrix. `SymmetricEigen3` löste nur den 3×3-Fall; J·Jᵀ ist
  bei einem Sechsachser 6×6.
- `JacobianAnalysis`: Singulärwerte **getrennt** nach Verschiebung und
  Drehung, Manipulierbarkeit nach Yoshikawa, Konditionszahlen, verlorene
  Richtungen — und eine geometrische Einteilung von Singularitäten in
  Schulter, Ellbogen und Handgelenk (`SingularityKind`,
  `SingularityDiagnosis`).
- `IKinematicState`: der Vertrag „hier ist eine lebende Kette samt aktueller
  Gelenkwerte“. Lag zuvor im SMART-XR-Modul Steifigkeit; hierher geholt, weil
  ein zweites Modul dieselbe Frage stellt und Module nicht voneinander
  abhängen sollen.
- Zweite Assembly `SmartXR.Kinematics.Visuals` in `Runtime.Visuals/` mit
  `VisualMaterial` (sucht einen Shader zur Laufzeit, URP vor HDRP vor
  Built-in — damit hängt nichts an einer Renderpipeline) und
  `PrincipalAxisTracker` (verhindert 90-Grad-Sprünge, wenn zwei Hauptwerte
  sich kreuzen und die Zerlegung die Achsen tauscht). Bewusst eine eigene
  Assembly: Der rechnende Teil bleibt dadurch frei von Darstellung.

### Zur Einheitenfalle
`JacobianAnalysis` dokumentiert und umgeht ein Problem, das viele
Darstellungen verschweigen: Die 6×n-Jacobi-Matrix mischt Meter und Radiant,
also hängt ihre Konditionszahl von der Längeneinheit ab — in Millimetern
gerechnet kommt eine andere Zahl heraus. Sie ist damit keine Eigenschaft des
Roboters. Dasselbe gilt für die Manipulierbarkeit (Einheit m³).

Deshalb drei Wege: getrennte Blöcke (einheitenrein), Entdimensionieren mit
einer Bezugslänge, oder nur der kleinste Singulärwert. Die gemischte Zahl
heißt `MixedConditionNumber` — der Name ist die Warnung. Drei Tests halten
das fest, darunter einer, der prüft, dass sich die gemischte Zahl beim
Einheitenwechsel **ändert**.

### Richtiggestellt
In einer Handgelenksingularität verliert die **volle** 6×n-Matrix ihren Rang,
aber keiner der beiden 3×n-Teilblöcke — beide enthalten alle sechs Gelenke,
und die Achsen 1 bis 3 können weiter jede Drehung erzeugen, nur nicht ohne
den Werkzeugpunkt mitzubewegen. Die Lehrbuchaussage „eine Drehung geht
verloren“ meint: *bei festgehaltener Position*. Ein Test hat den Unterschied
aufgedeckt.

## [0.1.0] — noch nicht veröffentlicht

Erste Fassung als eigenständiges Paket. Zuvor lag der Code unter
`Assets/SmartXR/Kinematics` im SMART-XR-Projekt; herausgelöst, weil er außer
Unity selbst keine Abhängigkeit hat und unabhängig vom Projekt nützlich ist.

### Enthalten
- `OpwRobot`: geschlossene Vorwärts- und Rückwärtskinematik nach der
  OPW-Parametrisierung, alle acht Konfigurationen
- `SerialChain` und `NumericIkSolver`: beliebige serielle Ketten, gedämpfte
  kleinste Quadrate mit Neustarts
- `BranchIkSolver`: mehrere Konfigurationen zu einer Pose über gespiegelte
  Startwerte, entdoppelt nach Winkelabstand
- `FiveAxisProjection` und `FiveAxisIk`: Projektion auf die erreichbare Menge
  eines Fünfachsers, mit Angabe der verlorenen Gierung
- `OpwChain`: baut aus den Kennwerten die gleichwertige allgemeine Kette —
  damit stehen Jacobi-Matrix und Gelenkrahmen auch für OPW-Roboter bereit,
  und beide Rechenwege prüfen sich gegenseitig
- `OpwFromChain`: liest die Kennwerte aus der Geometrie einer Kette ab, samt
  Fußlage, Drehrichtungen und Nullpunkten, und gibt das Ergebnis erst nach
  einer Gegenrechnung frei
- `KinematicModelChooser`: entscheidet an einer Stelle, ob geschlossen oder
  numerisch gerechnet wird
- `ChainAnalysis`: prüft eine Kette auf OPW-Konformität
- `CartesianCompliance`: kartesische Nachgiebigkeit aus Jacobi-Matrix und
  Gelenksteifigkeiten, samt Hauptrichtungen
- `SmallMatrix`, `SymmetricEigen3`: kleine dichte Matrizen ohne fremde
  Mathematikbibliothek
- EditMode-Tests zu den vier Kernstücken

### Nicht mitgewandert
- `StubNotice` ist im SMART-XR-Projekt geblieben: eine Entwicklungshilfe, die
  auf noch nicht ausimplementierte Stellen der dortigen Antriebsanbindung
  hinweist und in ein wiederverwendbares Paket nicht gehört.
