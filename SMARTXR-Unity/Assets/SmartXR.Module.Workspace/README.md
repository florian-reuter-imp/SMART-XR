# Modul Arbeitsraum

Die Arbeitsraumhülle eines Roboters backen, anzeigen und verstehen, warum sie
aussieht, wie sie aussieht.

**Der Kern des Moduls ist ein Befund, nicht eine Darstellung.** Das Loch in
der Mitte jedes Arbeitsraumdiagramms kommt aus den **Achsgrenzen**, nicht aus
der Armgeometrie. Rechnet man dieselbe Geometrie ohne Grenzen durch,
verschwindet es fast vollständig.

## Einbauen

1. Paket `com.github.hka-imp.robotkinematics` ins Projektmanifest.
2. Diesen Ordner nach `Assets/` kopieren.
3. `Workspace.prefab` in die Szene, unter den Roboterfuß.
4. Als Quelle für `IKinematicState` bei `WorkspaceHullBaker.Source`
   den `RobotController` aus dem Kinematikpaket eintragen — er setzt den
   Vertrag seit 0.6.2 selbst um. **Dieselbe Quelle wie bei Steifigkeit
   und Jacobi.**
5. **Achsgrenzen** unter `JointLimitsDeg` eintragen. Ohne sie ist die Hülle
   nicht nur zu groß, sie hat die falsche Form.
6. Im Inspektor **Backen**, dann **Als Datei speichern**. Ohne das Speichern
   lebt das Netz nur im Szenenspeicher.

Optional:

| Paket | Assembly | Was es bringt | Ohne |
|---|---|---|---|
| `com.github.hka-imp.tcs` | `SmartXR.Workspace.Tcs` | Kurskapitel und Übung | Backen und Einblenden laufen unverändert |
| `com.github.hka-imp.showcase` | `SmartXR.Workspace.Showcase` | Arbeitsraumfläche am Stand „Workspace“ der Schau | Der Stand zeigt nur seine Punkte |

## Verträglichkeit

Stufe 1 — darstellend. Unity ab 2022.3 (der Boden kommt vom Kinematikpaket,
nicht von hier), jede Renderpipeline, kein XR, keine Eingabeaktionen. Kein
Material mitgeliefert: Der Shader wird zur Laufzeit gesucht, URP vor HDRP vor
Built-in.

Die vollständige Zusicherung steht maschinenlesbar in `modul.json`;
`tools/modul-pruefen.py` hält sie gegen die Wirklichkeit.

## Die beiden Begriffe

| | Zählt, wenn das Werkzeug den Punkt erreicht … | Größe |
|---|---|---|
| **erreichbar** | in **mindestens einer** Ausrichtung | die größere Menge |
| **geschickt** | in **allen** geprüften Ausrichtungen | die kleinere |

Der Unterschied ist nicht akademisch: Zum Schweißen muss der Brenner in einem
bestimmten Winkel stehen — da hilft es nicht, dass die Spitze irgendwie
hinkommt.

**Mit nur einer Ausrichtung fallen beide zusammen.** Wer „geschickt" einstellt
und `ConeHalfAngleDeg` auf 0 lässt, bekommt die Unterscheidung nicht
geschenkt. Der Bericht im Inspektor weist darauf hin.

## Die Stelle, an der fast alle stolpern

Naheliegend wäre: vom Fuß nach außen tasten und beim ersten unerreichbaren
Punkt anhalten.

**Das findet die falsche Grenze.** Nahe der Hochachse liegt der Hohlraum
*innen* — die Suche hält dort an und meldet den Rand des Lochs statt der
Hülle. Das Ergebnis wäre eine Hülle, die zur Mitte hin einbricht, und es wäre
kein Randfall, sondern der Normalfall.

Deshalb läuft die Suche **von außen nach innen** und hält beim ersten
erreichbaren Punkt an. Erst dann wird halbiert.

## Was die Hülle verschweigt

Eine Weite je Richtung beschreibt nur eine **sternförmige** Menge. Für „reicht
der Roboter dorthin?" ist das richtig. Für „ist dieser Punkt im Inneren
erreichbar?" ist es zu optimistisch — alles unter der äußeren Grenze gilt als
voll, auch das Loch.

Wer sicher sein muss, fragt `ReachabilityEnvelope.IsReachable` für den
einzelnen Punkt und nicht die Hülle.

## Zur Laufzeit: zwei Schalen statt einer Hülle

`WorkspaceShells` rechnet je Richtung zwei Weiten: die **äußere** Grenze
vom Fuß aus (`ReachabilityEnvelope.OuterRadius`, dieselbe Suche wie
`Sample`) und die Grenze des **Hohlraums** von dessen Mitte aus. Der
Hohlraum liegt um die Schulter, nicht am Fuß: Vom Fuß aus ist die nächste
Umgebung erreichbar (es gibt keine Kollisionsprüfung), eine Suche von dort
fand am echten KR 10 gar kein Loch. Die Mitte findet
`ReachabilityEnvelope.FindHollowOnLine` auf der Achse 1. Gerechnet wird als
Koroutine mit einem Zeitbudget je Bild, also ohne Stocken; danach steht das
Ergebnis und wird nur noch umgeschaltet.

Die Schalen sind nur so symmetrisch wie die geprüften Ausrichtungen: Eine
Menge, die nicht spiegelbildlich zur Armebene ist, macht auch den
Arbeitsraum schief (gemessen bis 11 cm, geschickt bis 53 cm).

`WorkspaceShellView` zeigt beides: grüne Außenschale, orange Innenschale,
durchscheinend und beidseitig, mit Gitterlinien. Aufgeschnitten bleibt die
Hälfte mit z ≥ 0 stehen, die Schnittkante in der Ebene z = 0 ist die
Seitenansicht aus dem Datenblatt. `WorkspaceShells.Volume` gibt das Volumen
zwischen den Schalen, sternförmig gerechnet: Eine Tasche dazwischen zählt
mit.

Netz, Gitter und Schnittkante baut `WorkspaceHullMesh`, derselbe Netzbau wie
für die gebackene Hülle.

## In der Schau

`Showcase/WorkspaceSurfaceStation` baut die Schalen an den Stand „Workspace“
der Schau an, über `WorkspaceStationHook` aus dem Paket `showcase`. Der Stand
selbst gehört der Schau, steht auf Platz 6 und zeigt ohne dieses Modul nur
seine Punkte. Der Anbau bringt die Knöpfe **Surface** und **Cut**, eine Zeile
Messwerte und einen Absatz Tafeltext. Kinematik, Einstellungen und innere
Grenze kommen vom Stand, damit Punkte und Fläche dieselben Grenzen zeigen.

## Warum gebacken

Eine Hülle in den Vorgabemaßen kostet rund **40 000**
Rückwärtstransformationen, mit einem Kegel aus hundert Ausrichtungen **vier
Millionen**. Im Editor sind das Sekunden bis Minuten, pro Bild ist es
undenkbar. Die geschätzte Zahl steht im Inspektor über dem Knopf — wer sie
erst sieht, wenn Unity minutenlang steht, hat sie zu spät gesehen.

## Was aus dem alten Code wurde

| Vorher | Jetzt |
|---|---|
| `WorkspaceHullBaker` mit allen Parametern und **ohne Backalgorithmus** | Algorithmus in `ReachabilityEnvelope` im Paket, mit 22 Tests |
| `WorkspaceToggle` (Selbstsuche über `IkSolver`) | `WorkspaceHullView.SetTarget` — ausdrücklich statt geraten |
| `WorkspaceVisibilityToggle` (dasselbe ohne Suche) | dieselbe Klasse; zwei Wege, eine Hülle zu schalten, waren einer zu viel |
| 23 gebackene `.asset`-Hüllen, davon 21 Versuche | kuratieren: zwei bleiben, der Rest war Entwicklungsrest |

Die Selbstsuche ist absichtlich entfallen. Sie suchte den Roboter über „genau
ein aktiver `IkSolver` in der Szene" — bei zwei Robotern griff sie den
falschen, und sie kettete das Modul an die Antriebsschicht, obwohl Ein- und
Ausblenden davon nichts braucht.

## Dateien

| Ordner | Zweck |
|---|---|
| `WorkspaceHullMesh.cs` | Netz aus Abtastwerten oder Weiten, Gitterlinien, Schnittkante; reine Umformung |
| `WorkspaceHullBaker.cs` | verbindet die Rechnung mit der Szene |
| `WorkspaceHullView.cs` | ein- und ausblenden, Material besorgen |
| `WorkspaceShells.cs` | äußere Schale und Innenloch, über Bilder verteilt gerechnet, Volumen |
| `WorkspaceShellView.cs` | beide Schalen anzeigen, ganz oder aufgeschnitten |
| `Editor/` | Knopf zum Backen, Kosten vorher, Bericht hinterher |
| `Course/` | optional: die Übung, verschwindet ohne TCS |
| `Showcase/` | optional: die Fläche am Stand der Schau, verschwindet ohne das Paket `showcase` |
| `Tests/` | Tests auf Netzbau und Schalen |
| `tcs/` | Kurskapitel, deutsch und englisch |

Der rechnende Teil liegt nicht hier, sondern im Kinematikpaket:
`ReachabilityEnvelope` und `TransformedKinematics`, mit eigenen Tests.

## Lizenz

Wie das Hauptprojekt: Apache-2.0 für Code, CC BY 4.0 für die Kapitel.
