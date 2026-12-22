# Modul Jacobi

Zeigt am Werkzeugpunkt, wie gut sich ein Roboter in welche Richtung steuern
lässt: als Geschwindigkeitsellipsoid, als Kennzahlen und als Warnung, wenn
eine Singularität naht — samt deren Art.

**Die lange Achse ist die schnelle Richtung.** Dazu unten mehr, denn es ist
eine Festlegung, und sie ist *nicht* dieselbe wie im Modul Steifigkeit.

## Einbauen

1. Paket `com.github.hka-imp.robotkinematics` ins Projektmanifest
   eintragen.
2. Diesen Ordner nach `Assets/` kopieren.
3. `Jacobian.prefab` in die Szene ziehen und unter den Roboter hängen.
4. Eine Quelle für die Kinematik bei `JacobianField.Source` eintragen. Der
   `RobotController` aus dem Kinematikpaket setzt `IKinematicState` seit
   0.6.2 selbst um; ein eigenes `MonoBehaviour` geht genauso. Das ist
   dieselbe Schnittstelle, die das Modul Steifigkeit benutzt — beide
   Module können an derselben Quelle hängen.
5. Optional: `tcs/*.json` zu den Kapiteln legen, in `course.json` eintragen,
   und die beiden Handler aus `Course/` neben das `JacobianField`
   hängen.

## Verträglichkeit

Stufe 1 — darstellend. Unity ab 2022.3, jede Renderpipeline, kein XR, keine
Eingaben. Die vollständige Zusicherung steht maschinenlesbar in `modul.json`;
`tools/modul-pruefen.py` hält sie gegen die Wirklichkeit. Siehe
[docs/Modul-Vertraeglichkeit.md](../../../docs/Modul-Vertraeglichkeit.md).

## Was angezeigt wird

| Größe | Bedeutung | Einheit |
|---|---|---|
| σ_min | kleinster Singulärwert: *wie nah an der Singularität* | m/rad |
| Manipulierbarkeit | Produkt der Singulärwerte des Verschiebungsteils | m³ |
| Kondition Verschiebung | längste zu kürzeste Halbachse | dimensionslos |
| Art | Schulter, Ellbogen oder Handgelenk | — |

σ_min ist das verlässlichste Maß, weil es ohne Verhältnisbildung auskommt.

## Die Einheitenfalle

Die 6×n-Jacobi-Matrix mischt zwei Arten von Zeilen: die oberen drei rechnen
Gelenkwinkel in **Metern** um, die unteren drei in **Radiant**, also
dimensionslos. Daraus folgt etwas, das viele Darstellungen verschweigen:

> **Die Konditionszahl der gemischten Matrix hängt von der Längeneinheit ab.**
> In Millimetern gerechnet kommt eine andere Zahl heraus. Sie ist damit keine
> Eigenschaft des Roboters, sondern der gewählten Einheit.

Dasselbe gilt für die Manipulierbarkeit nach Yoshikawa: Einheit m³, also
zwischen Robotern verschiedener Größe nicht vergleichbar — innerhalb eines
Roboters über den Arbeitsraum hinweg dagegen genau das richtige Maß.

Drei Auswege, und `JacobianAnalysis` bietet alle drei:

1. **Getrennt ansehen** — `TranslationalValues` und `RotationalValues`.
   Innerhalb eines Blocks sind die Einheiten gleich, Verhältnisse also
   sinnvoll. Das zeigt dieses Modul.
2. **Entdimensionieren** — `CharacteristicLength` teilt die oberen drei Zeilen
   durch eine Bezugslänge, etwa die Armlänge. Die Wahl von L ist eine
   Festlegung und gehört zur Zahl dazu.
3. **Nur σ_min** — beantwortet „wie nah dran" ohne Verhältnis.

Die gemischte Zahl gibt es trotzdem, als `MixedConditionNumber` — der Name ist
die Warnung. Festgehalten ist das in drei Tests des Kinematikpakets, darunter
einer, der ausdrücklich prüft, dass sich die gemischte Zahl beim Wechsel der
Einheit **ändert**.

## Die beiden Ellipsoide — und warum sie sich nicht widersprechen

Im Modul Steifigkeit ist die lange Achse die **weiche** Richtung, hier die
**schnelle**. Das klingt gegenläufig, ist es aber nicht. Bei gleicher
Steifigkeit *k* in allen Gelenken gilt exakt

```
C_v = J_v · diag(1/k) · J_vᵀ = (1/k) · J_v · J_vᵀ     ⟹     c_i = σ_i² / k
```

bei **denselben** Hauptrichtungen. Die weichste Richtung *ist* die schnellste.
Physikalisch leuchtet das ein: Wo ein Gelenkwinkel viel Werkzeugweg macht,
macht eine Kraft am Werkzeug auch viel Gelenkmoment — Hebel wirkt in beide
Richtungen. Die beiden Bilder messen dieselbe Hebelwirkung, nur in
verschiedenen Potenzen.

Gegenläufig ist etwas anderes: Geschwindigkeit gegen **Kraft**. Wo der Roboter
leicht schnell wird, kann er schlecht drücken; das Kraftellipsoid ist das
inverse des Geschwindigkeitsellipsoids. Genau dort wird es oft verwechselt, und
ein Bild für beides gibt es nicht.

Der Zusammenhang ist als Test festgehalten
(`BeiGleicherGelenksteifigkeitIstDieWeichsteRichtungDieSchnellste`) — nicht
weil die Rechnung zweifelhaft wäre, sondern weil die Aussage überrascht und
jemand sie sonst später „korrigiert".

## Die drei Arten von Singularität

Praktisch der wichtigste Teil, weil die Abhilfe je Art eine andere ist.

| Art | Bedingung | Verloren geht | Abhilfe |
|---|---|---|---|
| **Handgelenk** | Achse 4 und 6 in einer Linie, q5 ≈ 0 | eine Drehung *bei festgehaltener Position* | umkonfigurieren |
| **Ellbogen** | Ober- und Unterarm in einer Linie | Bewegung längs des Arms | weg vom Rand des Arbeitsraums |
| **Schulter** | Handgelenkmittelpunkt auf Achse 1 | Bewegung quer dazu | nicht durch die Mitte fahren |

Eingeteilt wird **geometrisch**, nicht aus den Zahlen: Aus einem kleinen
Singulärwert folgt nicht, *welche* Singularität vorliegt — und das ist die
Frage, die in der Lehre zählt.

Gilt nur für Sechsachser mit sphärischem Handgelenk. Bei jeder anderen Bauart
kommt `SingularityKind.Unknown` mit Begründung; eine falsche Einteilung wäre
schlimmer als keine.

**Eine Stelle, an der man sich leicht vertut** (ich auch, ein Test hat es
gefunden): Beim Handgelenk verliert die **volle** 6×6-Matrix ihren Rang, aber
keiner der beiden 3×6-Teilblöcke. Beide enthalten alle sechs Gelenke, und die
Achsen 1 bis 3 können weiter jede Drehung erzeugen — nur nicht, ohne den
Werkzeugpunkt mitzubewegen. Die Lehrbuchaussage „eine Drehung geht verloren"
meint also: *bei festgehaltener Position*. Wer daraus die Prüfung „der Drehteil
verliert seinen Rang" ableitet, findet ihn bei vollem Rang und sucht am
falschen Ort.

## Kursanbindung (optional)

`Course/` enthält den einzigen Teil, der das Lehrinhaltssystem kennt,
in der Assembly `SmartXR.Jacobian.Tcs` hinter `defineConstraints: ["SMARTXR_TCS"]`:

| Handler | Name | Erledigt, wenn |
|---|---|---|
| `ManipulabilityExplorationAction` | `manipulability_exploration` | eine gute und eine schlechte Stellung besucht wurden |
| `SingularityExplorationAction` | `singularity_exploration` | eine Singularität erreicht wurde (`RequireAllKinds` verlangt alle drei) |

Der erste rechnet in seinem Hinweistext dieselbe Matrix in Metern und in
Millimetern durch und zeigt beide Konditionszahlen nebeneinander — die
Einheitenfalle als Zahl, nicht als Behauptung.

**Beide stehen absichtlich nicht im Prefab.** Ein Prefab, das ein Skript aus
einer abschaltbaren Assembly nennt, hätte ohne das TCS-Paket ein fehlendes
Skript — und das sieht man erst in der Szene.

## Dateien

| Datei | Zweck |
|---|---|
| `VelocityEllipsoidShape.cs` | die Festlegung, rein rechnerisch, ohne Unity |
| `JacobianField.cs` | rechnet je Bild die Analyse am Werkzeugpunkt |
| `VelocityEllipsoidView.cs` | stellt sie dar, mit Achsenverfolgung |
| `Course/` | optional: die beiden Übungen, verschwinden ohne TCS |
| `tcs/` | Kurskapitel zu Jacobi und zu Singularitäten, deutsch und englisch |
| `Tests/` | nageln die Festlegung und das Verhältnis zur Nachgiebigkeit fest |

Die Rechnung selbst — `JacobianAnalysis`, `SymmetricEigen` — liegt im
Kinematikpaket, nicht hier: Sie ist Stufe 0 und ohne Unity-Szene prüfbar.

## Lizenz

Wie das Hauptprojekt.
