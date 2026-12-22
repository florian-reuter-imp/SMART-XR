# Modul-Verträglichkeit

Wann passt ein Modul in ein fremdes Projekt, und wo gibt es nach? Diese Datei
ist der Katalog dazu — die Kriterien, das Stufenmodell und das Format, in dem
ein Modul seine Zusicherungen erklärt.

Der zugehörige Prüfer ist `tools/modul-pruefen.py`. Das erste Modul, das
vollständig danach gebaut ist, ist
[Steifigkeit](../SMARTXR-Unity/Assets/SmartXR.Module.Compliance/README.md).

## Der Grundsatz

> **Das Projekt gibt die Umgebung vor. Das Modul erklärt, womit es umgehen
> kann, und passt sich an. Es fordert nichts.**

Daraus folgt alles andere. Ein Modul, das eine Renderpipeline *verlangt*, ist
kein Modul, sondern ein Teil eines bestimmten Projekts. Ein Modul, das sich
auf eine Pipeline *einstellt*, lässt sich übernehmen.

Und es folgt daraus, warum das ohne Modul-Interpreter geht: Nichts muss zur
Laufzeit aufgelöst werden. Das Modul erklärt, das Projekt erklärt, ein Werkzeug
vergleicht beides beim Kopieren. Nur ein schmaler, bewusst gewählter Teil ist
laufzeitadaptiv — die Shadersuche und das Nachschlagen von Eingabeaktionen.

## Das Stufenmodell

Die Stufe ist die einzelne nützlichste Angabe, weil aus ihr fast alles andere
folgt.

| Stufe | Name | Braucht | Läuft ohne Brille | Beispiele |
|---|---|---|---|---|
| **0** | rechnend | nur Unity-Mathematik | ja, sogar ohne Szene | `SmartXR.Kinematics` |
| **1** | darstellend | Unity, pipeline-nachgiebig | ja | Steifigkeit, Verhaltensbäume |
| **2** | bedienend | XRI, OpenXR, benannte Aktionen | ja, über den XR-Simulator | `SmartXR.Input`, `SmartXR.Interaction` |

Drei Dinge, die man dabei auseinanderhalten muss:

- **Stufe 0 XR-frei zu halten ist nicht Ästhetik.** Es ist der Grund, warum
  die 60 Tests des Kinematikpakets in einem leeren Projekt ohne Brille
  durchlaufen. Zieht man XR in den Kern, ist das weg, und niemand kann die
  Mathematik in einem Desktopwerkzeug nachnutzen.
- **Stufe 2 braucht die Pakete, nicht die Hardware.** XRI und das
  Input-System müssen zum Übersetzen da sein; eine Brille nicht. Der XR
  Interaction Simulator deckt Desktop ab.
- **„XR ist uns egal" ist keine Option.** Ein Modul der Stufe 2 in einer Szene
  ohne XR-Rig sieht installiert aus und tut nichts. Das ist der unangenehmste
  Fehlerfall von allen — unangenehmer als ein Übersetzungsfehler, weil
  niemand ihn gemeldet bekommt.

## Die Achsen, sortiert danach wie sie scheitern

Dieser Schnitt ist nützlicher als eine flache Liste, weil er sagt, wer den
Fehler sieht und wer ihn beheben kann.

### A — Bricht beim Übersetzen. Binär, laut, billig.

Assembly-Referenzen, Paketabhängigkeiten, API-Untergrenze, `.NET`-Profil
(dieses Projekt: .NET Standard, also keine .NET-Framework-API), C#-Sprachstand.

**Keine Flexibilität, und wir brauchen auch keine:** Es knallt sofort und die
Ursache steht im Log. Geprüft von `modul-pruefen.py --probe`, das ein leeres
Unity-Projekt anlegt und das Modul darin übersetzt.

### B — Bricht beim Importieren. Still und heimtückisch.

Fehlende `.meta`-Dateien, GUID-Verweise nach draußen, Serialisierungsstand von
Prefab und Szene.

Der gefährlichste Punkt, weil das Projekt *läuft* und nur einzelne Verweise
leer sind. Dagegen stehen die Dichtheitsprüfung und `tools/meta-erzeugen.py`.

**Regel zum Serialisierungsstand:** Handgeschriebene Assets werden auf die
Felder beschränkt, die auch ein älteres Unity kennt. Unser `Compliance.prefab`
trug sechs Felder aus Unity 6.3 (`m_ForceMeshLod`, `m_SmallMeshCulling`,
`m_MeshLodSelectionBias`, `m_GlobalIlluminationMeshLod` und zwei
Raytracing-Felder), alle auf dem Vorgabewert. Zum Vergleich: ein Prefab aus dem
Flange-Paket, von einer älteren Unity geschrieben, hat 36 MeshRenderer-Felder
und importiert in 6000.3 einwandfrei. Mehr Felder heißen nicht mehr
Korrektheit, nur engere Kompatibilität — die sechs sind raus.

### C — Läuft, sieht aber falsch aus. Niemand merkt es sofort.

Renderpipeline, Farbraum, Lichtmodell, Maßeinheit, Hochachse.

Hier liegt die ganze Nachgiebigkeit. Drei Strategien, aufsteigend im Aufwand:

| Strategie | Wie | Kostet | Wann |
|---|---|---|---|
| `laufzeitsuche` | Shader über eine Namensliste suchen, Material selbst anlegen | nichts | **Pflicht für jedes Modul** |
| `mitgeliefert` | Materialien je Pipeline, `defineConstraints` auf `UNITY_RENDER_PIPELINE_URP` | doppelte Pflege | nur wo das Aussehen Lehrinhalt ist |
| `konvertieren` | Unitys Render-Pipeline-Converter beim Einbau | bequem für den Empfänger, unzuverlässig für uns | im Zweifel nicht |

**URP ist unser erklärter Normalfall** — seit Unity 6 ist es auch die Vorgabe
für neue 3D-Projekte. Aber der Normalfall ist keine Voraussetzung.

Präzedenzfall für die zweite Strategie liegt im Haus:
`realvirtual.rendererfeatures` ist genau so gebaut.

**Regel: kein Material mitliefern, wenn es sich vermeiden lässt.** Ein Material
hängt an einem Shader und der an einer Pipeline. Ein mitgeliefertes
URP-Material macht das Modul von URP abhängig, und beim Empfänger wäre es
magenta — ohne jede Fehlermeldung.

### D — Läuft, ist aber nicht bedienbar.

Eingabeaktionen, XR-Interaktionsprofile, Zeigermodell, UI Toolkit gegen uGUI.

Drei Klassen von Eingabebedarf:

1. **Keine Eingabe** (Steifigkeit zeigt nur) → läuft in jeder Szene.
2. **Standard-XRI** (Greifen, Zeigen) → braucht XRI, aber keine eigenen
   Aktionen.
3. **Eigene Aktionen** → das Modul muss sie **mitbringen** oder beim Einbau
   **erfragen**, nicht annehmen.

**Regel: niemals mit `throwIfNotFound` nachschlagen.** `InputContext.Action`
gibt jetzt `null` zurück und meldet einmal pro fehlender Aktion, was fehlte und
was es stattdessen gibt. Dazu gibt es `Pressed`, `Held`, `Axis` und `Axis2`,
die bei fehlender Aktion den neutralen Wert liefern — wer sie benutzt, kann es
nicht falsch machen.

**Zum alten Input-System:** Das Projekt steht auf `Both`, und zwar nicht wegen
uns. Von 123 Fundstellen der alten `UnityEngine.Input`-API liegen 113 in
`io.realvirtual.starter`. Mit Starter im Projekt bleibt `Both` zwingend, ohne
Starter wäre „New only" möglich. **Module benutzen ausschließlich das neue
System, dürfen aber nicht voraussetzen, dass nur dieses aktiv ist.**

### E — Inhaltsebene.

Blocktypen, Sprachvarianten, Registrierung in `course.json`, Verweise aus dem
Kapitel auf das Modul.

Die Blocktypen sind fest: `Slide`, `SceneAction`, `Quiz`, `Composite`,
`Assistant`. (`Interaction` ist ein Zweitname für `SceneAction` — es gab zwei
Bausteine, die beide dasselbe taten, nämlich nichts.)

Die Brücke zwischen Kapitel und Modul ist ein **Name**, kein Typ: Das Kapitel
schreibt `"action": "stiffness_comparison"`, das Modul meldet unter demselben
Namen einen `SceneActionHandler` an. Keiner kennt den anderen — genau das macht
beide Seiten einzeln übernehmbar.

Drei Festlegungen dazu:

- **Fehlt das Modul, bricht nichts ab.** Der Baustein zeigt einen Hinweis und
  das Kapitel bleibt lesbar. Ein Kapitel, das ohne sein Modul noch etwas wert
  ist, ist die Zweistufigkeit, um die es geht.
- **Tippfehler fallen vorher auf.** Die Kursprüfung im Editor
  (`Tools/Teaching Content System/Kursdateien pruefen`) sammelt die
  `ActionName`-Felder aus allen Szenen und Prefabs und hält die im Kurs
  genannten Handlungen dagegen. In der Brille merkt man es sonst erst auf der
  betreffenden Folie.
- **Fertigmelden ist freiwillig.** `ICompletableBlock` lässt einen Baustein
  sagen, dass er erledigt ist; `autoAdvance` entscheidet, ob dann weitergeblättert
  wird. Vorgabe: bei `SceneAction` ja (eine abgefahrene Bewegung hat nichts
  mehr zu zeigen), bei `Interaction` nein (wer eine Aufgabe gelöst hat, will
  das Ergebnis ansehen). Ein vergessenes `Complete()` hält niemanden fest.

## Der `vertraeglichkeit`-Block

In `modul.json`, neben `braucht`. Pro Achse jeweils *was gebraucht wird* **und**
*welche Anpassung das Modul beherrscht* — Letzteres ist der Teil, den übliche
Manifeste nicht haben. UPM, `defineConstraints` und OpenUPM beschreiben
Anforderungen, nicht Nachgiebigkeit.

```json
"vertraeglichkeit": {
  "stufe": 1,
  "unity":   { "entwickelt": "6000.3.11f1", "mindestens": "2022.3", "hoechstens": null },
  "pipeline":{ "akzeptiert": ["urp","hdrp","builtin"], "strategie": "laufzeitsuche", "materialien": [] },
  "farbraum": "beliebig",
  "koordinaten": { "einheit": "m", "hoch": "y" },
  "xr":      { "braucht": false },
  "eingaben": [],
  "inhalt":  { "tcs": { "optional": true, "blocktypen": ["Slide","SceneAction"],
                        "sprachen": ["de","en"], "handlungen": ["stiffness_comparison"] } }
}
```

Optionale Abhängigkeiten stehen in `braucht.optional`, mit vier Angaben:
welches Paket, welche Assembly verschwindet ohne es, wofür sie gut ist, und was
ohne sie noch geht.

## Was geprüft wird — und was nicht

`modul-pruefen.py` hält die Zusicherung **gegen die Wirklichkeit**, statt ihr zu
glauben. Dieselbe Logik wie bei der Dichtheitsprüfung, nur auf Behauptungen
angewandt:

| Zusicherung | Dagegen gehalten wird |
|---|---|
| `stufe` 0 oder 1 | kein `Unity.XR.*`- oder `Unity.InputSystem`-Verweis in einer Assembly des Moduls |
| `stufe` 2 | es muss einen geben |
| `xr.braucht: false` | dasselbe |
| `pipeline.strategie: laufzeitsuche` | keine `.mat`, `.shader`, `.shadergraph` im Modul, `materialien` leer |
| `pipeline.materialien` | die genannten Dateien existieren |
| `unity.mindestens` | kein API-Aufruf mit höherem Boden (z. B. `FindObjectsByType` ab 2023.1) |
| — | nichts Veraltetes (`FindObjectOfType`), das die Fassung nach oben begrenzt |
| `eingaben` | jede im Code benutzte Aktion steht in der Liste |
| `inhalt.tcs.blocktypen` | die Kapitel benutzen keinen anderen |
| `inhalt.tcs.handlungen` | jede erklärte wird aufgerufen, jede aufgerufene ist erklärt, und es gibt einen `SceneActionHandler` |
| `braucht.optional` | die Assembly existiert, hat `defineConstraints` **und** `versionDefines` |
| `braucht.optional[].stellt` | Assemblies, die eine optionale Abhängigkeit bereitstellt — nur sie darf die abschaltbare Assembly verweisen |
| — | kein Prefab des Moduls nennt ein Skript aus einer abschaltbaren Assembly |

Die letzte Zeile ist eine Lehre aus dem Mustermodul: Ein Prefab, das ein Skript
aus einer `defineConstraints`-Assembly referenziert, hat ohne das Paket ein
fehlendes Skript — und das sieht man erst in der Szene, also spät und bei
jemand anderem. Solche Teile werden von Hand verdrahtet oder liegen in einem
eigenen Prefab.

**Was keine Prüfung leistet:** ob das Modul *benutzbar* ist. Dass eine Anleitung
unverständlich, eine Verdrahtung nicht offensichtlich oder ein Prefab
unauffindbar ist, merkt nur ein Mensch, der es zum ersten Mal einbaut. Und die
Handlungsprüfung ist absichtlich zu mild statt zu streng: Sie findet
`ActionName`-Felder über den Text der Szenendateien, also würde ein fremdes
Skript mit gleich benanntem Feld mitgezählt. Für eine Prüfung, die auf
Tippfehler zielt, ist das die richtige Richtung.

## Was ein Modul nicht sein darf: abhängig von einem anderen Modul

Das zweite Modul (Jacobi) hat diese Regel erzwungen, und sie ist die
wichtigste Ergänzung nach dem Mustermodul.

**Zwei Module dürfen nicht voneinander abhängen.** Sonst nimmt man nicht
*ein* logisches Feature mit, sondern zwei — und zwar in einer Reihenfolge,
die niemand gewählt hat, sondern die davon kommt, welches Modul zufällig
zuerst fertig war.

Beim Bauen des zweiten Moduls fiel zweimal auf, dass etwas im ersten lag, das
dort nicht hingehört:

| Was | Lag in | Gehört nach | Warum |
|---|---|---|---|
| `IKinematicState` | Modul Steifigkeit | `SmartXR.Kinematics` (Stufe 0) | Es ist der **Vertrag** „hier ist eine lebende Kette“ und gehört dorthin, wo die Kette definiert ist |
| `EllipsoidMaterial`, `PrincipalAxisTracker` | Modul Steifigkeit | `SmartXR.Kinematics.Visuals` (Stufe 1) | Geteilte **Darstellungs**-Hilfen — aber nicht in den rechnenden Teil, sonst wäre der nicht mehr Stufe 0 |
| `DriveJointActuator` | `SmartXR.Kinematics.Drives` | `SmartXR.Kinematics.Drives.Realvirtual` (gegated) | Der **Adapter** an ein Fremdpaket. Die Schnittstelle `IJointActuator` bleibt ungegated, sonst hängt die ganze IK an realvirtual |

Und am 19.10. ein drittes Mal, diesmal in umgekehrter Richtung: Nicht etwas
lag im falschen Modul, sondern ein **Adapter** lag in der Assembly der
Schnittstelle. `SmartXR.Kinematics.Drives` enthielt `DriveJointActuator` und
hing damit komplett an realvirtual — also auch die IK, der Kettenbau und das
Gelenkpanel, die davon nichts brauchen.

Statt auf konkrete Typen abzufragen melden sich die Antriebssysteme jetzt an
(`IJointActuatorBackend`). Fehlt das Paket, wird die Adapter-Assembly nicht
übersetzt, nichts meldet sich an, und `JointBackend.Auto` löst auf Articulation
Bodies auf. Die Kettenerkennung muss von realvirtual nichts wissen.

Daraus drei Faustregeln:

1. **Ein Vertrag, den ein zweites Modul auch braucht, gehört in den Kern.**
   Erkennungsmerkmal: Es ist ein Interface oder ein Datentyp, kein Verhalten.
2. **Ein Adapter gehört nie in die Assembly seiner Schnittstelle.** Sonst
   gilt das Gate für beide, und alles, was nur die Schnittstelle braucht,
   hängt mit am Fremdpaket. Wo mehrere Umsetzungen denkbar sind, melden sie
   sich an, statt abgefragt zu werden — eine Abfrage auf konkrete Typen ist
   dieselbe Kopplung, nur unsichtbarer.
3. **Geteilte Hilfen brauchen einen Ort, der ihrer Stufe entspricht.** Eine
   Shadersuche ist Stufe 1 und darf nicht in eine Stufe-0-Assembly. Deshalb
   eine **zweite Assembly im selben Paket** statt eines zweiten Pakets —
   sechzehn Repositorien pflegt niemand, aber zwei Assemblies in einem Paket
   kosten nichts.

Das Paket hat damit zwei Schichten:

```
com.github.hka-imp.robotkinematics
  Runtime/          SmartXR.Kinematics          Stufe 0: Kette, IK, Jacobi,
                                                Nachgiebigkeit, IKinematicState
  Runtime.Visuals/  SmartXR.Kinematics.Visuals  Stufe 1: Shadersuche,
                                                Achsenverfolgung
```

Wer nur rechnet, verweist auf die erste und zieht keine Darstellung mit —
genau das hält die 67 Tests in einem leeren Projekt ohne Brille lauffähig.

## Verhältnis zum Stand der Technik

Das Konzept ist nicht neu — UPM-Manifeste, Unitys `defineConstraints` und
`versionDefines`, OpenUPM, Godots Addons beschreiben alle Abhängigkeiten. Neu
ist allenfalls die Kombination:

1. **Inhalte gleichberechtigt neben Code.** Ein Kapitel ist Teil des Moduls,
   mit eigenen Verträglichkeitsangaben, und die Bindung zwischen Inhalt und
   Code ist ein Name statt einer Referenz.
2. **Deklarierte Nachgiebigkeit statt nur Anforderungen.** Nicht „braucht URP",
   sondern „akzeptiert URP, HDRP, Built-in, Strategie Laufzeitsuche".
3. **Ein Prüfer, der die Deklaration verifiziert**, statt ihr zu glauben.

Für modularen VR-Lehrinhalt adressiert das die Stelle, an der solche Sammlungen
praktisch scheitern: nicht am Code, sondern an Pipeline, Eingabe und
Inhaltsbindung.
