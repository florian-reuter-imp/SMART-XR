# Robot Kinematics

Vorwärts- und Rückwärtskinematik für Industrieroboter in Unity. Reines C#,
keine Abhängigkeit außer Unity selbst, keine `MonoBehaviour`: Die Mathematik
ist von der Szene getrennt und dadurch testbar.

## Installieren

Unity: *Window > Package Manager > + > Add package from git URL*

```
https://github.com/florian-reuter-imp/unity-robot-kinematics.git
```

Oder festgenagelt auf eine Fassung, was fuer ein Projekt die bessere Wahl ist:

```
https://github.com/florian-reuter-imp/unity-robot-kinematics.git#v0.5.0
```

Geprueft gegen Unity **6000.0** und **6000.3**. Die Bibliothek braucht keine
weiteren Pakete; drei Ebenen schalten sich zu, wenn das jeweilige Paket da ist
(siehe *Die sechs Ebenen*).

## Was drin ist

**Geschlossene Lösung (OPW).** Die meisten Industrieroboter mit sechs
Drehachsen lassen sich mit sieben Längen beschreiben (`OpwParameters`:
`a1, a2, b, c1, c2, c3, c4`). `OpwRobot` rechnet damit vorwärts und rückwärts
und liefert **alle acht Konfigurationen**: Schulter vorn/hinten, Ellenbogen
oben/unten, Hand gedreht/ungedreht. Das ist exakt und schnell, keine Iteration.

**Numerischer Löser.** `SerialChain` beschreibt eine beliebige serielle Kette
aus Dreh- und Schubgelenken, `NumericIkSolver` löst sie über gedämpfte
kleinste Quadrate mit Neustarts aus verschiedenen Startwerten. Das greift
überall, wo die geschlossene Form nicht passt.

**Mehrere Lösungen finden.** `BranchIkSolver` sucht gezielt verschiedene
Konfigurationen derselben Pose, indem er gespiegelte Startwerte vorgibt
(Schulter, Ellenbogen, Hand) und das Ergebnis nach Winkelabstand entdoppelt.
Damit lässt sich zeigen, dass eine Pose mehrere Haltungen zulässt.

**Fünfachser.** Fehlt eine Achse, ist nicht jede Pose erreichbar. Bei einem
Arm mit senkrechter erster Achse, drei parallelen Nickachsen und einer Rolle
um die Werkzeugachse fehlt genau die **Gierung um die Senkrechte durch den
Werkzeugpunkt**. `FiveAxisProjection` erkennt diesen Aufbau, projiziert eine
gewünschte Pose auf die erreichbare Menge und sagt, wie viel Gierung dabei
verloren geht (`DroppedYawDegrees`). `FiveAxisIk` löst dann mit Vorrang auf
die Position. Wichtig: Der Werkzeugpunkt muss **auf der Rollachse** liegen,
sonst verschiebt ihn die Rolle; `TryAnalyze` meldet das.

**Beide Welten verbinden.** `OpwChain.Build(parameter)` baut aus den sieben
Längen die gleichwertige `SerialChain`. Das ist nötig, weil alles, was die
Geometrie *zwischen* den Gelenken braucht (Jacobi-Matrix, Nachgiebigkeit,
die Koordinatensysteme der einzelnen Achsen), auf der Kette arbeitet, nicht
auf der geschlossenen Formel. Und es ist der Prüfstein: Beide Wege sind
unabhängig hergeleitet und müssen dasselbe liefern.

**Den Löser selbst finden.** Die umgekehrte Richtung ist die interessantere.
`OpwFromChain.Derive(kette)` liest die sieben Längen aus der Geometrie *ab*:
aus Achsrichtungen, Achsabständen und der Ruhelage. Damit wird aus einem
importierten Modell, das nur Gelenke und Meshes kennt, ein Roboter mit
geschlossener Lösung. Das Ergebnis wird nicht geglaubt, sondern nachgerechnet:
Erst wenn das abgeleitete Modell die Kette über mehrere Stellungen trifft,
gilt es als nutzbar.

`KinematicModelChooser.Choose(kette)` fasst die Entscheidung zusammen und gibt
Modell, Fußlage und Begründung zurück, damit Prüflauf und Laufzeit nicht zu
verschiedenen Ergebnissen kommen.

**Analyse.** `ChainAnalysis` liest aus einer Kette ab, ob sie OPW-konform ist
(sechs Drehachsen, erste senkrecht zur zweiten, zweite und dritte parallel,
Kugelhandgelenk), also die Vorbedingung für die Ableitung.
`CartesianCompliance` bildet aus Jacobi-Matrix und Gelenksteifigkeiten die
kartesische Nachgiebigkeit `C = J · diag(1/k) · Jᵀ` und zerlegt sie in
Haupt­richtungen; daraus folgen Nachgiebigkeitsellipsoid und
Manipulierbarkeit.

**Hilfsmittel.** `SmallMatrix` und `SymmetricEigen3` für die kleinen dichten
Matrizen, die dabei anfallen, bewusst ohne fremde Mathematikbibliothek.

## Die sechs Ebenen

Jede Ebene ist eine eigene Assembly. Fehlt das Paket, das eine Ebene braucht,
entfaellt genau diese Ebene und sonst nichts.

| Assembly | Aufgabe | Braucht |
|---|---|---|
| `SmartXR.Kinematics` | rechnen | nichts |
| `SmartXR.Kinematics.Visuals` | zeichnen | nur Unity |
| `SmartXR.Kinematics.Drives` | ansteuern | nur Unity |
| `SmartXR.Kinematics.Labels` | beschriften | ugui + TextMeshPro |
| `SmartXR.Kinematics.Panels` | bedienen | UI Toolkit |
| `SmartXR.Kinematics.Drives.Realvirtual` | Antriebsanbau | realvirtual |

Wer nur rechnen will, verweist auf `SmartXR.Kinematics` und laedt vom Rest
nichts. Die drei unteren Ebenen haengen hinter `defineConstraints`, die sich
aus dem Vorhandensein des Pakets selbst setzen: Es gibt **keine** Eintraege in
den `dependencies` dieses Pakets. realvirtual ist ein Anbau, keine Grundlage.

## Benutzen

```csharp
using SmartXR.Kinematics;

var p = new OpwParameters { a1 = 0.05f, a2 = -0.02f, b = 0f,
                            c1 = 0.4f, c2 = 0.56f, c3 = 0.515f, c4 = 0.08f };
var robot = new OpwRobot(p);

Pose ziel = robot.Forward(new[] { 0f, -30f, 60f, 0f, 45f, 0f });

foreach (IkSolution loesung in robot.AllSolutions(ziel))
    if (loesung.Reachable)
        Debug.Log(string.Join(", ", loesung.Joints));
```

Hinter `IRobotKinematics` liegen beide Wege mit derselben Schnittstelle;
`RobotKinematicsCatalog.Create(typ, parameter)` wählt aus, und
`Register` lässt eigene Modelle nachtragen.

## Vorzeichen und Bezugssysteme

Die häufigste Fehlerquelle bei Robotermathematik. Dieses Paket rechnet
durchgehend in **einer** Konvention: Die Kinematik kennt nur ihre eigene.
Wer sie an einen echten Roboter oder an ein fremdes Modell anbindet, rechnet
die Vorzeichen **an der Grenze** um, nicht mitten in der Rechnung. Sonst
passen Vorwärts- und Rückwärtsrechnung nicht mehr zusammen: ein Fehler, der
sich als scheinbar ungenaue Kinematik tarnt und erst beim Hin- und
Zurückrechnen auffällt.

## Tests

Unter `Tests/` liegen EditMode-Tests zu allen vier Kernstücken. Damit Unity
sie findet, muss das Paket in `Packages/manifest.json` als Testziel stehen:

```json
"testables": [ "com.github.hka-imp.robotkinematics" ]
```

## Lizenz

[Apache-2.0](LICENSE.md). Copyright 2026 Hochschule Karlsruhe (HKA),
Institute of Materials and Processes (IMP).

## Herkunft

Entstanden im Projekt SMART-XR und herausgelöst, weil die Kinematik
unabhängig davon nützlich ist. Die OPW-Parametrisierung geht auf
Brandstötter, Angerer und Hofbaur zurück (*An Analytical Solution of the
Inverse Kinematics Problem of Industrial Serial Manipulators with an
Ortho-parallel Basis and a Spherical Wrist*, 2014).

SMART-XR wurde gefoerdert durch **Open Call 2** des MASTER-Projekts
([master-xr.eu](https://master-xr.eu/)), das seine Mittel aus dem Programm
Horizont Europa der Europaeischen Union unter der Fordervereinbarung
Nr. 101093079 erhielt. Das Hauptprojekt liegt unter
[florian-reuter-imp/SMART-XR](https://github.com/florian-reuter-imp/SMART-XR).
