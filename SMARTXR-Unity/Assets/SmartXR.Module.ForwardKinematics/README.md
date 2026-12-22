# Modul Vorwärtstransformation

Aus Achswinkeln wird eine Pose — und man sieht beim Zusehen, wie.

Drei Facetten desselben Bogens: die **Gelenkwerte** an jedem Gelenk, die
**Koordinatensysteme** T0_i samt ihrer Matrix, und der **Konventionsvergleich**
zweier Beschreibungen desselben Arms.

**Das erste Modul mit allen vier Facetten** — rechnen, zeigen, bedienen,
erklären.

## Einbauen

1. Paket `com.github.hka-imp.robotkinematics` ins Projektmanifest.
2. Diesen Ordner nach `Assets/` kopieren.
3. `ForwardKinematics.prefab` in die Szene, unter den Roboterfuß.
4. Als Quelle für `IKinematicState` bei `ForwardKinematicsField.Source`
   den `RobotController` aus dem Kinematikpaket eintragen — er setzt den
   Vertrag seit 0.6.2 selbst um. **Dieselbe Quelle wie bei Steifigkeit,
   Jacobi und Arbeitsraum.**

Optional:

| Paket | Assembly | Was es bringt | Ohne |
|---|---|---|---|
| `com.github.hka-imp.tcs` | `.Tcs` | zwei Kapitel, zwei Übungen | Anzeigen laufen unverändert |
| `com.github.hka-imp.xrcontrols` | `.Bedienung` | Liste an der linken Hand, Durchschalten im Fokus | Anzeigen über ihre Methoden ansteuern |
| `com.github.hka-imp.showcase` | `.Schau` | der Stand „URDF gegen DH" im Ring der Schau | Anzeigen in der eigenen Szene statt auf einem Podest |

## Verträglichkeit

Stufe 1 — darstellend. Unity ab 2022.3, jede Renderpipeline, kein XR, keine
Eingabeaktionen. **TextMeshPro ist Pflicht**, weil der Inhalt dieses Moduls
Zahlen sind.

**Bemerkenswert: Stufe 1 und trotzdem bedienbar.** Das Modul liest keine
einzige Taste. Es meldet sich bei `FeatureFocus` an und bekommt `OnNext`,
`OnPrevious` und `OnPrimary` zugeteilt. Die Registry entkoppelt damit
»bedienbar« von »braucht XR« — genau das war ihr Zweck.

Die vollständige Zusicherung steht maschinenlesbar in `modul.json`;
`tools/modul-pruefen.py` hält sie gegen die Wirklichkeit.

## Zwei Stellen, an denen fast alle stolpern

**T0_i ist im Fußrahmen, nicht in der Welt.** Schiebt man den Roboter zwei
Meter nach links, ändern sich alle Weltkoordinaten und keine einzige Zahl in
T0_i — an der Kinematik hat sich nichts geändert. Die Kreuze in der Szene
stehen dagegen in der Welt, dort wo der Arm ist. **Zwei Bezugssysteme in
einem Bild**, und wer das nicht weiß, sucht einen Rechenfehler, der nicht da
ist.

**Die Zählung ist um eins verschoben.** T0_1 ist das erste Gelenk und steht
im Feld an Platz 0. Das ist die häufigste Fehlerquelle beim Programmieren von
Kinematik — man liest den Nachbarrahmen und merkt es nicht, weil beide
plausibel aussehen. Deshalb gibt es genau eine Methode, `FrameAt(i)`, die die
Verschiebung macht. An einer Stelle gemacht, kann sie nicht an fünf Stellen
verschieden gemacht werden.

## Was der Konventionsvergleich wirklich zeigt

Die übliche Erzählung zu »URDF gegen DH« endet bei: zwei Konventionen, andere
Koordinatensysteme. Das erklärt nicht, warum es jemanden stören sollte.

Der Punkt ist: Wenn beide denselben Arm beschreiben, **müssen** sie dieselbe
Flanschpose liefern. Tun sie es nicht, ist eine falsch — und das sieht man den
Kreuzen nicht an, beide Bilder sehen plausibel aus. Man sieht es nur, wenn man
beide rechnet und vergleicht.

Und wenn sie übereinstimmen, unterscheiden sie sich um genau **zwei feste
Transformationen**: eine am Fuß, eine am Werkzeug. Nichts Geheimnisvolles je
Gelenk.

Deshalb ist die Abschlussbedingung der Übung der Lehrinhalt selbst:
Übereinstimmung in **zwei deutlich verschiedenen Stellungen**. Bei einer
könnte es Zufall sein.

## Was aus dem alten Code wurde

| Vorher | Jetzt |
|---|---|
| `RobotAxisUIManager` suchte Gelenke über `realvirtual.Drive` und las die Achse aus `DIRECTION.RotationX/Y/Z` | `JointAngleView` liest beides aus `SerialChain.ChainJoint` — frei von realvirtual **und** an mehr Robotern lauffähig |
| `JointAngleDisplay` las `localEulerAngles` auf einer im Inspektor gewählten Achse | Wert kommt aus `IKinematicState.JointValues` |
| `FrameVisualizer` + `URDFvsDHVisualizer` über `IRobotMath` mit zwei Rechenwegen und `RobotMathSettings` | `SerialChain.Frames` und `KinematicModelChooser` — die Wahl des Rechenwegs trifft das Paket, und es **prüft** sie nach |
| Widget-Prefab mit Sprite | zur Laufzeit gebaut, Kreisbogen als Textur gezeichnet |

Zwei dieser Änderungen sind mehr als Umzug:

- **`localEulerAngles` war falsch.** Unity zerlegt eine Drehung nicht so, wie
  man erwartet, sobald Winkel jenseits von 90° im Spiel sind. Der Gelenkwert
  steht in der Kette, nicht in der Zerlegung eines Transforms.
- **Der alte Konventionsvergleich verglich gegen handverdrahtete Transforms.**
  Waren die nicht gezogen, zeichnete er denselben Rahmen zweimal — »ehrlich«,
  wie der Kommentar dort sagte, aber ohne Aussage. Jetzt kommt die zweite
  Beschreibung aus einer **nachgerechneten** Ableitung.

## Die unschöne Stelle, die es nicht mehr gibt

Beim Bauen war `Controls/` die eine Schwachstelle: Es brauchte
`SmartXR.Interaction`, und das lag als **Projektcode** unter `Assets/`.
Deshalb ließ sich der Ordner nicht über `versionDefines` abschalten — er
musste beim Kopieren in ein fremdes Projekt von Hand weg, und eine
Abhängigkeit, die man von Hand entfernen muss, ist keine optionale.

**Behoben am selben Tag.** Die Schicht ist jetzt das eingebettete Paket
`com.github.hka-imp.xrcontrols`, und damit hängt `Controls/`
hinter `defineConstraints: ["SMARTXR_XRCONTROLS"]` — es verschwindet von
selbst, genau wie `Course/` ohne TCS.

Damit bezieht dieses Modul **alle vier Facetten aus Paketen**. Es ist ein
Ordner, den man kopiert.

## Der Stand in der Schau

`Showcase/KonventionenStand.cs` meldet einen Stand bei
`FeatureShowcase.Erweitern` an und baut ihn aus den Ansichten dieses Moduls:
ein KR 10 auf dem Podest, eine ruhige Bewegung innerhalb der Grenzen, die das
Modell selbst nennt, drei Knöpfe und die Messwerte auf der Tafel.

**Die Abhängigkeit läuft nur in eine Richtung.** Dieses Modul kennt das Paket
`showcase`; das Paket kennt kein Modul und darf es nicht, weil Module unter
`Assets/` liegen. Wer das Modul ohne die Schau übernimmt, bekommt den Kern:
Die Assembly verschwindet über `defineConstraints SMARTXR_SHOWCASE`, genau wie
die Kursanbindung über `SMARTXR_TCS`.

Gemessen im Stapelbetrieb, und das ist die Aussage des Standes in einer Zeile:

```
[Konventionen] Flansch: 0,000 mm, 0,000 Grad.
               Groesster Rahmenabstand unterwegs: 515,0 mm ueber 6 Gelenke.
```

Die 515 mm sind kein beliebiger Wert: Das ist `|c3| = 0,5150 m` aus den
abgeleiteten Kennwerten, also der Versatz am Handgelenk. Unterwegs liegen die
beiden Beschreibungen einen halben Meter auseinander, am Werkzeug stimmen sie
auf drei Nachkommastellen. Das ist der Satz, den der Stand zeigt.

## Dateien

| Datei | Zweck |
|---|---|
| `ForwardKinematicsField.cs` | rechnet einmal je Bild, hält Werte und Rahmen bereit |
| `JointAngleView.cs` | Zahl und Kreisbogen an jedem Gelenk, selbst gebaut |
| `FrameView.cs` | T0_i als Kreuze, eines hervorhebbar, Matrix auf der Tafel |
| `ConventionView.cs` | Kette gegen abgeleitetes Modell, Abweichung in Millimetern |
| `Controls/` | optional: Anschluss an die Feature-Registry |
| `Showcase/` | optional: der Stand im Ring der Schau |
| `Course/` | optional: die beiden Übungen, verschwindet ohne TCS |
| `Tests/` | 24 Tests, vor allem auf die Zählung |
| `tcs/` | zwei Kapitel, deutsch und englisch |

## Lizenz

Wie das Hauptprojekt: Apache-2.0 für Code, CC BY 4.0 für die Kapitel.
