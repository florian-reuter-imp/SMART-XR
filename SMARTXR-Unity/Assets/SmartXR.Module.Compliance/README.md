# Modul Steifigkeit

Zeigt am Werkzeugpunkt eines Roboters, wie weit er unter Last nachgibt — und
zwar richtungsabhängig, als Ellipsoid.

**Die lange Achse ist die weiche Richtung.** Dazu unten mehr, denn es ist eine
Festlegung und keine Tatsache.

## Einbauen

1. Paket `com.github.hka-imp.robotkinematics` ins Projektmanifest
   eintragen (es bringt die Kette, die Jacobi-Matrix und die
   Nachgiebigkeitsrechnung mit).
2. Diesen Ordner nach `Assets/` kopieren.
3. `Compliance.prefab` in die Szene ziehen und unter den Roboter hängen.
4. Eine Quelle für die Kinematik bei `ComplianceField.Source` eintragen. Der
   `RobotController` aus dem Kinematikpaket setzt `IKinematicState` seit
   0.6.2 selbst um; ein eigenes `MonoBehaviour` geht genauso.
5. Optional: `tcs/*.json` zu den Kapiteln des Kurses legen und in `course.json`
   eintragen.

Schritt 4 ist die einzige Stelle, an der das Modul etwas vom Projekt braucht.
Die Schnittstelle `SmartXR.Kinematics.IKinematicState` liegt im Kinematikpaket
— sie ist absichtlich klein: Kette, Gelenkwerte, Lage des Kettenfusses:

```csharp
public class MeinRoboter : MonoBehaviour, IKinematicState
{
    public SerialChain Chain => _kette;
    public float[] JointValues => _q;        // Radiant
    public Pose Basis => new Pose(transform.position, transform.rotation);
    public bool IsReady => _kette != null;
}
```

Woher die Werte kommen — aus realvirtual-Antrieben, aus Articulation Bodies
eines URDF-Imports, aus Schiebereglern oder von einem echten Roboter — ist der
Rechnung gleichgültig.

## Gelenksteifigkeiten

Die Rechnung ist nur so gut wie diese Zahlen, und sie stehen in keinem
Datenblatt. `ComplianceField.DefaultStiffness` ist deshalb bewusst ein
gleichmäßiger Schätzwert (10⁶ Nm/rad). Für den KR10 liegen gemessene Werte aus
einer eigenen Untersuchung vor (Birk, Kipfmüller, Kotschenreuther, *Actuators*
2025). Wer vergleichbare Zahlen hat, trägt sie in `JointStiffness` ein.

Das Modell nimmt die Gelenke als Drehfedern und die Glieder als starr. Damit
zeigt es Tendenzen über den Arbeitsraum zuverlässig, aber keine Absolutwerte.

## Die Festlegung — und warum es eine braucht

Aus einer Matrix ein Ellipsoid zu zeichnen ist auf vier Weisen vertretbar, und
zwei davon bedeuten das Gegenteil der anderen zwei. Mit der Nachgiebigkeit
C (m/N), der Steifigkeit K = C⁻¹ (N/m) und den Hauptwerten c_i, k_i = 1/c_i:

| | Bedingung | Halbachsen | Bedeutung |
|---|---|---|---|
| (1) | Bild der Kraftkugel unter C, also δ = C·f mit \|f\| = F₀ | ∝ c_i | **lang = weich** |
| (2) | Niveaumenge von K im Weg, δᵀKδ = const | ∝ √c_i | **lang = weich** |
| (3) | Niveaumenge von C in der Kraft, fᵀCf = const | ∝ 1/√c_i | lang = steif |
| (4) | Bild der Wegkugel unter K, also f = K·δ mit \|δ\| = 1 | ∝ k_i | lang = steif |

Der Denkfehler, der dabei am häufigsten passiert: „Wir zeichnen die
Steifigkeitsmatrix, also ist die lange Achse die steife." Das ist falsch. Eine
**Niveaumenge** einer quadratischen Form ist dort groß, wo die Form klein ist.
Fall (2) zeichnet K und hat die lange Achse in der weichen Richtung — beides
stimmt gleichzeitig. Ein solcher Fehler fällt im Bild nicht auf: Es sieht
richtig aus, nur die Aussage ist verdreht.

**Dieses Modul benutzt (1) und (2), also immer: lange Achse = weiche
Richtung.** Umgeschaltet wird nur zwischen den beiden:

- `Reading.Deflection` — Halbachse = c_i · F₀ · Überhöhung. Das Ellipsoid ist
  die Menge aller Auslenkungen unter einer Kraft vom Betrag F₀ in beliebiger
  Richtung. Direkt ablesbar: „bei 100 N weicht er hier 0,3 mm aus."
- `Reading.Energy` — Halbachse = √c_i · Maßstab. Fläche gleicher
  Formänderungsenergie, die in der Literatur übliche Form. Zeigt Unterschiede
  schwächer: Ein Verhältnis von 100 erscheint als 10.

Die erste Lesart ist physikalisch greifbar, die zweite vergleichbar mit
Lehrbüchern. Deshalb beide.

Festgehalten ist das in `ComplianceEllipsoidShape` — ohne Unity-Abhängigkeit,
damit es prüfbar ist — und in `Tests/ComplianceEllipsoidShapeTests.cs`. Dort
steht unter anderem ein Test, der an einem echten Sechsachser die Richtung
**unabhängig** nachmisst (`ComplianceResult.StiffnessAlong`, also über einen
anderen Rechenweg als die Eigenwertzerlegung) und anschlägt, wenn jemand C
gegen K tauscht.

Die Festlegung steht außerdem im Kurskapitel (`tcs/stiffness*.json`, Folien 4
bis 6), denn für Lernende ist genau das die Hürde — nicht die Rechnung.

## Verträglichkeit

Das Modul ist **Stufe 1 — darstellend**: Es braucht Unity und eine
Renderpipeline, aber keine Eingabe und kein XR. Es läuft in einer
Desktopszene genauso wie in der Brille, und es läuft ohne das
Lehrinhaltssystem.

| | |
|---|---|
| Unity | entwickelt in 6000.3.11f1, läuft ab **2022.3** |
| Pipeline | URP, HDRP oder Built-in — kein Material mitgeliefert, der Shader wird zur Laufzeit gesucht |
| Farbraum | beliebig |
| XR | nicht erforderlich |
| Eingaben | keine |
| Einheiten | Meter, y oben |

Die vollständige Zusicherung steht maschinenlesbar in `modul.json` unter
`vertraeglichkeit`, und `tools/modul-pruefen.py` hält sie gegen die
Wirklichkeit: Behauptet das Modul, pipeline-neutral zu sein, darf kein
Material darin liegen; behauptet es Stufe 1, darf keine XR-Assembly
referenziert sein. Eine Stückliste, der man glauben muss, ist keine.

## Kursanbindung (optional)

`Course/` enthält den einzigen Teil, der das Lehrinhaltssystem kennt:
`ComplianceComparisonAction`, ein `SceneActionHandler` unter dem Namen
`stiffness_comparison`. Das Kapitel ruft ihn auf Folie 7 auf; die Übung gilt
als erledigt, sobald beide Lesarten einmal zu sehen waren — denn genau das
behauptet Folie 6, und glauben muss man es erst, wenn man es umgeschaltet hat.

Die Assembly `SmartXR.Compliance.Tcs` steht hinter
`defineConstraints: ["SMARTXR_TCS"]` und verschwindet, wenn das TCS-Paket
nicht im Projekt ist. Ohne TCS läuft das Ellipsoid unverändert weiter.

**Die Komponente steht absichtlich nicht im Prefab.** Ein Prefab, das ein
Skript aus einer abschaltbaren Assembly nennt, hätte ohne das Paket ein
fehlendes Skript — und das sieht man erst in der Szene, also spät und bei
jemand anderem. Deshalb wird dieser eine Teil von Hand verdrahtet: Komponente
neben die `ComplianceEllipsoidView` hängen, fertig.

## Was auffallen wird

Beim Verfahren dreht sich das Ellipsoid. Werden zwei Hauptnachgiebigkeiten
gleich groß, ist die Richtung in dieser Ebene mathematisch unbestimmt, und eine
nach Größe sortierte Zerlegung lässt die Achsen dort die Plätze tauschen — das
Bild würde um 90° springen. `ComplianceEllipsoidView` ordnet deshalb jede neue
Achse der bisher ähnlichsten zu. Der Sprung wäre kein Rechenfehler, sondern
eine Eigenschaft der Sortierung; im Unterricht lohnt es sich, ihn einmal zu
zeigen.

## Dateien

| Datei | Zweck |
|---|---|
| `ComplianceEllipsoidShape.cs` | die Festlegung, rein rechnerisch, ohne Unity |
| `ComplianceField.cs` | rechnet je Bild die Nachgiebigkeit am Werkzeugpunkt |
| `ComplianceEllipsoidView.cs` | stellt sie dar, mit Achsenverfolgung |
| `tcs/stiffness*.json` | Kurskapitel, deutsch und englisch |
| `Course/` | optional: Übung fürs Kapitel, verschwindet ohne TCS |
| `Tests/` | nageln die Festlegung fest |

## Lizenz

Wie das Hauptprojekt. Die OPW-Parametrisierung, auf die der Test aufsetzt,
stammt aus Brandstötter/Angerer/Hofbaur, Austrian Robotics Workshop 2014; die
Umsetzung im Kinematikpaket ist davon unabhängig.
