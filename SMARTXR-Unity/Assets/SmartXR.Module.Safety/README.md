# Modul Sicherheit

Sicherheitszonen, die den Roboter bremsen und anhalten. Zwei Stufen,
überlappbare Zonen, Verriegelung nach einem Halt.

**Das erste Modul ohne eine Zeile realvirtual** — obwohl sein Vorgänger das
Fremdpaket an fünf Stellen brauchte.

## Einbauen

1. Paket `com.github.hka-imp.robotkinematics` ins Projektmanifest.
2. Diesen Ordner nach `Assets/` kopieren.
3. `Safety.prefab` in die Szene, die beiden Zonenkörper auf die Zelle
   anpassen — Größe und Lage sind das, was von Zelle zu Zelle verschieden ist.
4. Bei `SafetyZoneController.Path` die `IkPath` des Roboters eintragen.
5. **`GovernedJoints` prüfen.** Null ist bei Articulation Bodies richtig; bei
   realvirtual-Drives muss dort die Achszahl stehen. Steht dort null, obwohl
   Drives verbaut sind, wird nicht vollständig gebremst.

Optional:

| Paket | Assembly | Was es bringt |
|---|---|---|
| `…tcs` | `.Tcs` | Kapitel und Übung |
| `…xrcontrols` | `.Bedienung` | Zonen in der Liste an der linken Hand, Zähler zurücksetzen |

## Die zwei Bremswege — der Kern des Moduls

Es gibt zwei Arten, wie ein Gelenk in Bewegung kommt, und sie brauchen
**verschiedene** Bremsen:

| | Wie es fährt | Wie man es bremst |
|---|---|---|
**Eigenständiger Antrieb** (realvirtual `Drive`) | bekommt ein Ziel, fährt selbst dorthin | Griff in die Geschwindigkeit — `ISpeedGovernor` |
**Sollwertfolger** (`ArticulationBody`) | geht dorthin, wo ihn jemand je Bild hinstellt | Sollwert langsamer vorgeben — `IkPath.SpeedOverride` |

**Wer nur einen Weg geht, bremst auf der halben Flotte nichts.** Bremst man
nur die Bahn, fährt ein Drive sein altes Ziel in alter Geschwindigkeit weiter
an. Bremst man nur die Gelenke, passiert bei Articulation Bodies gar nichts.

Dieses Modul geht beide. `GovernedJoints` sagt, wie viele Gelenke den zweiten
Weg befolgt haben — **und null ist bei Articulation Bodies richtig, kein
Fehler.** Die Zahl ist da, damit „nichts passiert" und „alles passiert" nicht
gleich aussehen.

## Drei Dinge, die man leicht falsch macht

**Zonen werden gezählt, nicht geschaltet.** Wer beim Eintritt einen Schalter
setzt und beim Austritt löscht, gibt den Roboter frei, sobald man die erste
von zwei überlappenden Zonen verlässt — obwohl man noch in der zweiten steht.

**Bremsen ist nicht Anhalten.** Faktor 0 heißt „fährt mit Geschwindigkeit
null, behält aber sein Ziel". `Halt()` verwirft das Ziel. Der Unterschied
zeigt sich beim Freigeben: Nach Faktor 0 fährt ein eigenständiger Antrieb zum
Ziel von vor einer Minute los — in einer Haltezone genau das, was nicht
passieren darf.

**Man darf nicht mitten in einer Punkt-zu-Punkt-Fahrt bremsen.** Dass alle
Achsen gleichzeitig ankommen, hängt an den Geschwindigkeiten, die beim
**Start** der Fahrt gesetzt wurden. Bremst man mitten darin, laufen sie
auseinander und der Werkzeugpunkt nimmt einen anderen Weg als geplant.

Deshalb: bis zum Ende des Abschnitts in alter Geschwindigkeit, ab dem nächsten
Ziel gebremst. **Nur bei eigenständigen Antrieben** — bei Sollwertfolgern gibt
es nichts auseinanderzulaufen, dort wird sofort gebremst, was das sicherere
Verhalten ist. Dass diese Unterscheidung überhaupt möglich ist, liegt an
`GovernedJoints`.

## Die Verriegelung

Nach einem Halt bleibt der Roboter stehen, bis **beide** Zonen frei sind —
nicht nur die Haltezone. Wer aus der Haltezone in die Langsamzone tritt, steht
noch im Weg, und ein Roboter, der genau dann losfährt, ist genau das
Verhalten, das eine Sicherheitszone verhindern soll.

Bewusst strenger als nötig, über `LatchAfterStop` abschaltbar. Bei Sicherheit
ist die strengere Auslegung die richtige, solange sie erklärbar bleibt — und
„er fährt erst, wenn du draußen bist" ist erklärbar.

## Was aus dem alten Code wurde

| Vorher | Jetzt |
|---|---|
`using realvirtual;` + `Drive[]` + `SpeedOverride` + `ForceStop` + `SetPositionAndSpeed` | `ISpeedGovernor` im Paket, Anbau hinter dem Gate |
`baselineDriveOverrides[]` von Hand geführt | die Umsetzung merkt sich den Ausgangswert selbst |
Nur Drives gebremst (`OfType<Drive>`) | beide Bremswege, und die Zahl wird gemeldet |
Zonen über `GetComponentsInChildren` gesucht und verdrahtet | Zonen melden sich beim Regler |
Ein Collider ohne `isTrigger` löste stillschweigend nie aus | wird umgestellt, mit Meldung |
Ein zerstörter Collider in der Zone ließ den Roboter gebremst zurück | `OnDisable` gibt die eigenen Eintritte zurück |

Der Bezugswert war dabei der eigentliche Fehler: `SpeedOverride` ist ein
**absoluter** Wert, kein Faktor. Zweimal 0,5 bremst auf ein Viertel, und der
Weg zurück ist verloren. Deshalb führte der alte Code eine Tabelle von Hand —
beim Aufrufer, wo sie bei jedem Pfad neu richtig sein musste.

## Dateien

| Datei | Zweck |
|---|---|
`SafetyZoneTrigger.cs` | der Auslösebereich, meldet Ein- und Austritte |
`SafetyZoneController.cs` | Zählung, Stufen, Verriegelung, beide Bremswege |
`SafetyZoneView.cs` | Zonen färben, besetzte hervorheben, ein-/ausblenden |
`Controls/` | optional: Anschluss an die Feature-Registry |
`Course/` | optional: die Übung, verschwindet ohne TCS |
`Tests/` | 20 Tests auf Zählung, Stufen, Verriegelung und Aufschub |
`tcs/` | Kapitel `safety_zones`, deutsch und englisch |

Die Abstraktion liegt nicht hier, sondern im Kinematikpaket:
`ISpeedGovernor` und `SpeedGovernors` in `SmartXR.Kinematics.Drives`, mit
eigenen Tests.

## Lizenz

Wie das Hauptprojekt: Apache-2.0 für Code, CC BY 4.0 für die Kapitel.
