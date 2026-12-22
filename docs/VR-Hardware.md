# Wie unabhängig sind wir von der VR-Hardware?

Stand: 18.10.2026

Das Paper führt „hardware-agnostic VR (OpenXR)" als erfüllte Anforderung
(R6). Das ist **architektonisch richtig und war konfigurativ falsch.** Beides
gehört zusammen erzählt.

## Architektonisch: unabhängig

Geprüft am Projekt, nicht aus dem Gedächtnis:

- **Keine herstellereigenen SDKs.** Im Paketmanifest stehen nur
  `com.unity.xr.openxr`, `com.unity.xr.interaction.toolkit`,
  `com.unity.xr.hands` und `com.unity.xr.mock-hmd`. Kein Meta-XR-SDK, kein
  Wave, kein Pico, kein Varjo, kein SteamVR-Plugin.
- **Kein Herstellername in unserem Code.** Eine Suche über alle eigenen
  Skripte nach *Oculus*, *Quest*, *Vive*, *SteamVR*, *Varjo*, *Pico*,
  *WindowsMR* findet nichts. Die Eingabe läuft über Aktionen des
  XR Interaction Toolkit, nicht über Gerätenamen.
- **Reste sind weg.** Bis zum 18.10. lagen noch Spuren des HTC-Wave-SDK im
  Projekt (`WaveXRLoader`, vier `*_InteractionMode`-Assets) — von einem
  Gerät, das längst nicht mehr installiert war. Entfernt.

So weit stimmt die Behauptung: Es gibt keine Stelle, die ein bestimmtes
Headset voraussetzt.

## Konfigurativ: es war Meta-only

OpenXR ist herstellerneutral, aber welche Geräte tatsächlich funktionieren,
entscheiden die **eingeschalteten Interaktionsprofile**. Und die sahen so
aus:

| Plattform | eingeschaltet (vorher) |
|---|---|
| Standalone (PC-VR) | Meta Quest Touch Plus, Meta Quest Touch Pro, Oculus Touch |
| Android (Quest) | Hand Tracking, Meta Hand Tracking Aim — **kein Controllerprofil** |

Vorhanden, aber ausgeschaltet waren HTC Vive, Valve Index, HP Reverb G2,
Microsoft Motion und — am wichtigsten — das herstellerneutrale
**KHR Simple Controller Profile**.

Praktisch heißt das: Auf einer Vive oder einem Index wäre das Projekt
gestartet, und die Controller hätten nichts getan, weil keine Bindung
zustande kommt. Und ein natives Quest-Build hätte überhaupt keine
Controllerbindung gehabt, nur Handtracking.

## Was am 18.10. geändert wurde

Eingeschaltet, rein additiv (ein Profil mehr nimmt niemandem etwas weg):

- **Standalone**: KHR Simple, HTC Vive, Valve Index, Microsoft Motion,
  HP Reverb G2 — zusätzlich zu den Meta-Profilen.
- **Android**: KHR Simple, Meta Quest Touch Plus, Meta Quest Touch Pro,
  Oculus Touch.

Nicht angefasst wurden die Funktionsmerkmale (`MetaQuestFeature`,
`FoveatedRendering`, `SpaceWarp`, `HandInteractionProfile`). Die ändern
Verhalten oder das Android-Manifest, und ohne Gerät davor ist das nicht
verantwortbar.

## Was noch zu prüfen ist

**Das lässt sich nicht am Schreibtisch abschließen.** Eingeschaltete Profile
sind eine Zusage, kein Beweis. Was ein Test braucht, ist ein Headset einer
anderen Familie und etwa zwanzig Minuten:

1. Startet die Anwendung auf dem fremden Laufzeitsystem?
2. Greifen die Controllerbindungen — Greifen, Auslöser, Menütaste?
3. Funktioniert die Fortbewegung (Teleport, Drehen)?
4. Kommt die Tastenübersicht (F10) in VR an?
5. Lässt sich der Werkzeugpunkt greifen und bewegen?

Fällt einer der Punkte aus, liegt es fast sicher an den Aktionsbindungen und
nicht an der Architektur — und das ist eine Konfigurationsaufgabe, keine
Umbauaufgabe.

## Zwei Dinge, die man dabei wissen muss

**Der Simulator beweist nichts über Hardware.** `com.unity.xr.mock-hmd` und
der XR-Simulator des Toolkits ersetzen Eingaben, nicht das Laufzeitsystem.
Alles, was hier läuft, kann auf einem echten fremden Gerät trotzdem scheitern.

**Handtracking ist ungleich verteilt**: für Android an, für Standalone aus.
Das sieht nach einer bewussten Entscheidung aus (Quest kann es, PC-VR-Geräte
oft nicht), ist aber nirgends begründet. Wer Handtracking am PC braucht,
muss es dort einschalten.

**VIROO bleibt eine eigene Frage.** Die Auslieferung läuft über die
Plattform des Projektpartners, und was die an Hardware voraussetzt, ist von
hier aus nicht zu beantworten. Die Unabhängigkeit, die dieses Dokument
beschreibt, gilt für das Unity-Projekt — nicht automatisch für den Weg, auf
dem es beim Lernenden ankommt.

## Der Simulator lieferte die starre Perspektive

Am 19.10. auf dem Gerät aufgefallen: Brille verbunden, aber kein Tracking —
die starre Perspektive wie im Simulator. Nach dem Abschalten des
automatischen Simulatormodus lief es.

Die Ursache stand genau so im Editor-Log:

```
[SmartXR.Input] Keine Brille aktiv — XR Interaction Simulator gestartet.
```

`SimulatorBootstrap` entschied in **einem einzigen Augenblick**, nämlich bei
`RuntimeInitializeLoadType.AfterSceneLoad`, ob eine Brille da ist. Das ist zu
früh: XR Management startet seine Subsysteme **asynchron**, und bis das
Display-Subsystem läuft, gehen einige Bilder ins Land. Die Prüfung sah also
„keine Brille“, warf den Simulator an — und der lieferte dann die starre
Perspektive, obwohl die Brille längst da war.

Behoben: Es wird gewartet, bis die Lage **entschieden** ist, und zwar in beide
Richtungen.

| Zustand | Was passiert |
|---|---|
| Ein Display-Subsystem läuft | Brille da → kein Simulator |
| Initialisierung fertig, kein Loader aktiv | keine Brille → Simulator, sofort |
| Noch nicht entschieden | weiter warten, höchstens 5 s |

Ohne XR-Konfiguration fällt die Entscheidung im ersten Bild — wer ohne Brille
arbeitet, wartet also nicht. Mit Brille dauert es die paar Bilder, die OpenXR
braucht. Die Wartezeit steht als Konstante in `SimulatorBootstrap`, und die
Logzeile beim Zuschlagen sagt jetzt ausdrücklich, was zu tun ist, falls die
Brille doch hängt.

**Wo man umschaltet**, falls es wieder klemmt: `Tools > SMART-XR > Simulator
ohne Brille`. Der Haken steuert nur den automatischen Start; die eingebaute
Einstellung des XR Interaction Toolkit bleibt aus, weil sie nur „immer“ oder
„nie“ kennt.

## Leistung: warum Quest-Standalone bisher nicht überzeugt hat

Der Eindruck trifft zu, und die Ursache liegt nicht an der Brille. Drei
Messungen, in der Reihenfolge ihrer Bedeutung.

### 1. Standalone war nie eingerichtet — und zwar gründlicher als gedacht

Am 18.10. lautete der Befund: keine Qualitätsstufe für Mobilgeräte. Am 19.10.
kam beim Durchsehen der XR-Konfiguration heraus, dass es noch eine Stufe
tiefer geht.

| Einstellung | Stand vor dem 19.10. |
|---|---|
| **XR-Loader für Android** | **`m_Loaders: []`** — keiner |
| **Meta Quest Support (OpenXR, Android)** | **`m_enabled: 0`** — aus |
| XR-Loader für Standalone | OpenXR — korrekt |
| Qualitätsstufen | nur PC und PCUltra, keine für Mobilgeräte |
| Standard-Renderpipeline | PC_RPAsset |
| `Mobile_RPAsset`, `Mobile_Renderer` | vorhanden, von nichts referenziert |

Die ersten zwei Zeilen sind die entscheidenden. **Ohne Loader startet XR
nicht** — ein Android-Build läuft flach, ohne Stereo und ohne Tracking. Und
die OpenXR-Erweiterung des Meta-Quest-Features,
`XR_OCULUS_android_initialize_loader`, ist genau diejenige, die den
OpenXR-Loader auf der Quest überhaupt hochzieht; ohne sie kommt eine
Android-App auch mit Loader nicht in die Laufzeit.

Die Interaktionsprofile für Android waren dagegen gesetzt (Touch Plus, Touch
Pro, Oculus Touch, KHR Simple, Hand Tracking) — nur eben vor einer Tür, die
niemand aufgemacht hatte.

**Daraus folgt eine unbequeme Möglichkeit:** Der Eindruck „Quest-Standalone
überzeugt nicht“ kann gar nicht von einem laufenden Standalone-Build kommen.
Die Messungen weiter unten bleiben gültig — sie sagen, was die Brille
*könnte* —, aber ein Vergleich mit dem bisherigen Eindruck ist nicht
möglich, solange niemand einen Build hatte, der überhaupt in VR gestartet
ist. Der nächste Android-Build ist insofern der erste echte.

Am 19.10. eingetragen: OpenXR-Loader für Android, Meta Quest Support an,
Qualitätsstufe `Mobile` mit `Mobile_RPAsset`, Android zeigt darauf. Beides
ungetestet auf dem Gerät — ein Build gehört dazu.

### 2. Dreiecke sind nicht das Problem

Meta empfiehlt für Quest 3 unter 1,5 Millionen Dreiecke je Bild bei 13,8 ms
Bildbudget (72 Hz Minimum, 90 Hz empfohlen). Gemessen an unseren Modellen —
Dreieckszahlen direkt aus den STL-Dateien gelesen:

| Modell | Dreiecke (Sicht- und Kollisionsnetze) |
|---|---|
| ABB IRB 1600 | 34.072 |
| ABB IRB 120 | 40.718 |
| Fanuc LR Mate 200iB | 59.480 |
| KUKA KR10 (Paket mit drei Varianten) | 208.517 |
| **LeRobot SO-101** | **322.564** |

Drei Bibliotheksroboter nebeneinander sind damit rund 150.000 Dreiecke — weit
unter dem Budget. **Der SO-101 ist der Ausreißer:** 322.564 Dreiecke für
einen kleinen Arm, weil seine STL-Dateien Druckdateien sind, nicht
Darstellungsnetze. Ein Zehntel davon sähe in VR gleich aus.

### 3. Zeichenaufrufe sind das Problem

Meta empfiehlt für Quest 3 **unter 200 Zeichenaufrufe** je Bild (ältere
Seiten nennen 500 bis 1000 und weisen darauf hin, dass es auf Materialien
und Zustandswechsel ankommt). Unsere Inhalte arbeiten dagegen:

- Jedes Glied eines CAD-Roboters ist ein eigenes Netz mit eigenem Material —
  14 bis 42 je Roboter, ohne Zusammenfassung.
- Die realvirtual-Zelle besteht aus vielen Einzelteilen, jedes mit eigenem
  Material.
- Dazu die Weltflächen-Panels des Lehrinhaltssystems und der Bedienfelder.

Das ist die Rechnung, die auf der Brille nicht aufgeht — und sie ginge auch
mit halbierten Dreieckszahlen nicht auf.

### Was daraus folgt

**PC-VR ist der unterstützte Weg**, und das sollte im Projekt auch so
dastehen statt implizit offen zu bleiben. Dort sind die CAD-Zellen von
realvirtual tragbar, dort helfen die jetzt eingeschalteten Controllerprofile
am meisten, und dort ist die Brille austauschbar.

**Standalone ist ein eigenes Vorhaben**, keine Einstellung. Wer es will,
braucht: eine Qualitätsstufe für Mobilgeräte mit `Mobile_RPAsset`, Netze mit
reduzierter Auflösung und Detailstufen, Kollisionsnetze die nicht gezeichnet
werden, zusammengefasste Materialien, kein Echtzeitschatten, und eine
vereinfachte Zelle anstelle der realvirtual-Zelle. Das ist Wochenarbeit und
ändert den Inhalt, nicht nur die Einstellungen.

**Zwei billige Gewinne, die beiden Wegen helfen:** den SO-101 für die
Darstellung herunterrechnen (die Druckdateien bleiben für ROS), und
sicherstellen, dass Kollisionsnetze nicht gerendert werden. Beides kostet
Stunden, nicht Wochen.
