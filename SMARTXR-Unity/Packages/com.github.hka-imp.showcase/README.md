# SMART-XR Schau

Ein Rundgang, der die Pakete **im Betrieb** zeigt statt als Bild. Die Stände
stehen auf einem Ring und schauen nach innen. Wer vor einen tritt, weckt ihn;
in der Mitte läuft keiner, damit man zuerst den Überblick hat.

## Öffnen

`Scenes/FeatureShowcase.unity`. Die Szene enthält absichtlich fast nichts: ein
GameObject mit `FeatureShowcase` und ein Licht. Alles Sehenswerte entsteht beim
Start im Code.

Das hat einen Grund aus diesem Projekt: Als drei Zeichenhilfen in ein Paket
wanderten, änderten sich ihre Kennungen, und eine Szene verlor still fünf
Komponenten. Niemand merkte es, bis die Brille aufgesetzt war. Eine Szene, die
ihre Inhalte im Code erzeugt, kann so nicht brechen — ein Umbenennen fällt beim
Übersetzen auf.

## Sprache

Die Schau spricht Englisch: Tafeln, Knöpfe, Messwerte, Konsole, und auch die
Zahlen (beim Start wird die unveränderliche Kultur gesetzt). Deutsch kommt als
zweite Fassung der TCS-Kapitel über `.de.json`. Kommentare im Code und diese
Doku sind deutsch.

## Die drei Kopplungen

Das Paket verweist auf **kein** Projektobjekt. Was es aus dem Projekt braucht,
holt es über verabredete Namen. Jede Kopplung läuft auch ins Leere, ohne die
Schau mitzunehmen.

### Der Betrachter: `ShowcaseRig`

Die Schau braucht eine Kamera, denn sie weckt den Stand, vor dem jemand steht.
Ein XR-Rig ist aber Projektinhalt. Mehr als drei Fälle gibt es nicht, und für
jeden ist gesagt, was passiert:

1. **Das Rig steht beim Start in der Szene**, erkannt an `Camera.main`, also
   an einer eingeschalteten Kamera mit dem Etikett `MainCamera`. Der Normalfall
   im Anwendungsprojekt.
2. **Das Rig kommt später**, weil das Projekt es nachlädt. Dann läuft die
   Schau zunächst mit der Ersatzkamera und **übergibt, sobald das echte Rig da
   ist**. Wer den Zeitpunkt kennt, ruft `ShowcaseRig.Register(rig)`; wer ihn
   nicht kennt, braucht nichts zu tun, denn `Rescan()` sucht in jedem Takt
   weiter. Module, die erst nach dem Rig anfangen dürfen, hängen sich an
   `ShowcaseRig.ViewerChanged` — und lesen vorher `ShowcaseRig.Viewer`, denn
   wer sich nach dem Fund anmeldet, bekommt kein Ereignis mehr.
3. **Es gibt kein Rig.** Eine schlichte Kamera entsteht in der Ringmitte, und
   `ShowcaseRig.Report` nennt ein konkretes Rig samt dem Weg dorthin. Das ist
   kein VR, aber es ist nicht schwarz und kein Rätsel.

Ein Rig liegt unter `Resources/showcase/rig`, wenn das Menü *SMART-XR/Showcase/
Register rig* es dorthin gelegt hat: Es nimmt das im Projektfenster gewählte
Prefab oder sucht eines der bekannten Rigs der XR Interaction Toolkit.
**Einmal je Projekt aufrufen.**

#### Was die Schau von einem Rig erwartet

Die Liste steht als `ShowcaseRig.Expectations` im Code, und `ShowcaseRig.Check`
hält ein gefundenes Rig dagegen. Sie ist damit prüfbar und nicht Prosa: Ein Rig,
das eine Erwartung verletzt, erzeugt eine Warnung mit genau dem Satz dazu.

| | Erwartung | Was sonst passiert |
|---|---|---|
| 1 | Eine eingeschaltete Kamera mit dem Etikett `MainCamera` | Die Schau weckt immer denselben Stand |
| 2 | Der Boden liegt bei y = 0 (Tracking Origin Mode: Floor) | Alles liegt rund 1,6 m zu tief |
| 3 | Das Rig startet in der Ringmitte | Der Betrachter steht neben dem Ring, kein Stand wacht auf |
| 4 | Ein Interaktor für Benutzeroberflächen | Alle Knöpfe sind Attrappen |
| 5 | Teleport oder Dauerbewegung | Erreichbar ist genau ein Stand |

Erwartung 1, 3 und 4 prüft `Check` selbst. 2 und 5 hängen an Einstellungen
fremder Pakete und werden nicht behauptet: Eine Erwartung, die fälschlich Alarm
schlägt, wird nach dem dritten Mal nicht mehr gelesen.

Empfohlen wird `XR Origin (XR Rig)` aus den Starter Assets der XR Interaction
Toolkit, mit Handverfolgung `XR Origin Hands (XR Rig)` aus der Hands
Interaction Demo. Beide über den Package Manager, Reiter *Samples*.

### Die Modelle: `ShowcaseRobots`

Gesucht wird in dieser Reihenfolge: ein AssetBundle unter `persistentDataPath`,
dann `Resources/roboter/`, dann `Resources/` selbst. Ohne Fund zeigt jeder
Stand ein Skelett, das unmittelbar aus der Kette gezeichnet wird.
`ShowcaseRobots.Origin` sagt in einem Satz, woher sie kamen.

### Die Stände von außen

Zwei Wege, und beide zeigen vom Projekt zum Paket:

- **Im Code:** sich bei `FeatureShowcase.Extend` anmelden und dort
  `NewStation(titel, erklaerung, takt)` aufrufen. So bringt jedes Modul seinen
  eigenen Stand mit, in einer abschaltbaren Assembly unter `Showcase/`.
- **In der Szene:** ein GameObject mit `ShowcaseSceneContent`. Die Schau sucht
  diese Objekte nach ihren eigenen Ständen und hängt sie an den Ring. Für
  Inhalte, die man sich **herauskopieren** können soll: Eine Sicherheitszelle
  im Code erzeugt ist zum Abschauen nichts wert.

Die Reihenfolge auf dem Ring liegt fest. Die Schau baut ihre eigenen Stände in
fester Folge; alles danach wird nach `order` und dann nach Titel sortiert, denn
in welcher Folge Unity die Assemblies lädt, ist nicht zugesichert.

### Pause, Lektionen, Katalog

`ShowcaseStation.SetPaused(bool)` hält den Takt an; `PausedChanged` meldet
es, und der Pause-Knopf zeigt dann *Play*. So kann ein Stand anhalten, wenn
jemand seinen Werkzeugpunkt greift.

Was das Paket nicht enthält, aber das Projekt über `Extend` anbaut: die
Lektionstafeln (`ShowcaseLessons`, ein Bild nach allen Anmeldungen, damit
auch die Stände der Module eine bekommen) und der Katalog an der
Roboterbibliothek. Beides liegt in `Assets/SmartXR.Showcase.Integration`.

## Der Ring

| Maß | Wert | Woher |
|---|---|---|
| Plätze | 16 | `ShowcaseStation.Slots` |
| Knöpfe je Stand | 8 | `ShowcaseStation.MaxButtons` |
| Abstand | 5,0 m | `ShowcaseStation.Spacing` |
| Radius | gerechnet | `Slots * Spacing / 2π` |
| Tafelhöhe | 1,55 m | `ShowcaseStation.BoardHeight` |
| Inhalt | 0,95 m | `ShowcaseStation.ContentHeight` |

Stehen mehr Stände als Plätze auf dem Ring, läuft er um und Stände stehen
übereinander. Die Schau warnt in diesem Fall beim Start.

## Was die Tests prüfen

Sieben Play-Modus-Tests, und sie ersetzen das Nachsehen in der Brille für alles,
was sich in Zahlen fassen lässt:

| Test | Frage |
|---|---|
| `SchauBautAufTests` | Stehen alle Stände? Hat jedes beigelegte Modell Netze? |
| `RundgangTests` | Übersteht jeder Stand Wecken, Takt und Abschalten? |
| `ModellFolgtSkelettTests` | Treffen Modell und Skelett denselben Werkzeugpunkt? |
| `VersatzNachSchlafenTests` | Bleibt das Modell nach dem Schlafen beim Skelett? |
| `GrenzenProbeTests` | Welche Zählweise haben Grenzen und Lösungen? |
| `FuenfachsstandTests` | Trifft der Fünfachserstand sein Ziel, und bewegt er sich? |
| `SchaubilderTests` | Wie sieht jeder Stand aus? Schreibt PNGs, wenn `SMARTXR_SCHAUBILDER` einen Ordner nennt; sonst übersprungen |

Die Schau hält immer nur **einen** Stand wach. Ohne Betrachter läuft deshalb
kein Takt, und genau dort stecken die Fehler, die man sonst erst in der Brille
findet: `RundgangTests` stellt eine Kamera an jeden Platz.

`FuenfachsstandTests` ist aus einem Fehlschlag entstanden und sagt, worauf ein
Test achten muss. Stand 7 zeigte in der Brille einen Roboter, der sich nicht
bewegte und dessen Ziel einen halben Meter daneben lag. `ModellFolgtSkelettTests`
war dabei grün, und zwar zu Recht: Er befiehlt Gelenkwinkel und prüft, dass das
Modell folgt. Was er nicht prüft, ist, ob der **Stand** überhaupt Winkel
befiehlt. Ein Test, der die Mechanik hinter einem Stand prüft, sagt nichts
darüber, ob der Stand sie benutzt.

## Abhängigkeiten

`com.github.hka-imp.robotkinematics` rechnet, `com.unity.ugui` zeichnet die
Tafeln. Beides ist Pflicht. Robotermodelle sind Zubehör, ein XR-Rig ebenso.
