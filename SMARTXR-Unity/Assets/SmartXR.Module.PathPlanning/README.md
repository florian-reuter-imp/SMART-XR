# Modul Bahnplanung (PathPlanning)

Zielpunkte zur Laufzeit setzen, greifen, verschieben und löschen, je Punkt
die Bewegungsart wählen (PTP oder LIN) und die Bahn abfahren. Der Rechenkern
(`IkPath`, `IkTarget`, `IkSolver`) liegt im Paket `robotkinematics`; dieses
Modul ist die Bedienschicht darüber. In der Schau trägt es den Stand
*Path planning*.

## Autor

Die Skripte, das Zielpunkt-Prefab und seine Materialien stammen von
**Kevin Maass** (IMP, Hochschule Karlsruhe), Mitautor der Veröffentlichung
"SMART-XR: A Modular VR Framework for Scalable Robotics Training in
Manufacturing" (IEEE MetroXRAINE 2026). Sie entstanden in seinem
Arbeitsordner `Assets/00-work-here/Kevin/KevinTest` (`PathConstruction`,
`ChangingInterpolation`, `Environment`) und sind am 24.11.2026 mit
unveränderten GUIDs hierher umgezogen. Spätere Anpassungen (Paket
`robotkinematics` statt realvirtual, Eingabekarte `Bahnbau`) kamen in der
Integration in die Schau dazu.

## Was drin ist

| Datei | Aufgabe |
|---|---|
| `RunTimeIKTargetPrefabSpawner.cs` | legt Zielpunkte an (Klasse `RuntimeIKTargetPrefabSpawner`), hängt sie an die `IkPath`, nummeriert, prüft Erreichbarkeit |
| `RuntimeMoveGizmo.cs` | Verschiebe- und Drehwerkzeug am gewählten Punkt, Maus (Karte `Bahnbau`) und Controller |
| `RuntimeSelectable.cs`, `XRGrabSelect.cs`, `VRTargetSelector.cs` | Auswahl und Greifen, am Schreibtisch und mit XRI |
| `RuntimeInterpolationSelector.cs` | Bewegungsart je Punkt (PTP, LIN) |
| `ReachabilityUI.cs` | Hinweis am Punkt, wenn er nicht erreichbar ist, zur Kamera gedreht |
| `DeleteOnContact.cs`, `GroundClamp.cs` | Löschzone, Punkte nicht unter den Boden |
| `Prefabs/Target.prefab`, `Materials/Target.mat`, `Materials/Grey.mat` | der Zielpunkt |

Assembly: `SmartXR.PathPlanning`. Die Klassen liegen ohne Namensraum, wie
vorher; `ShowcaseIntegration` und das Prefab `IKManager` finden sie über
Typ und GUID.

## Einbauen

1. Pakete aus `modul.json` (`braucht.pakete`) ins Projektmanifest.
2. Diesen Ordner nach `Assets/` kopieren.
3. Einen Manager mit `RuntimeIKTargetPrefabSpawner` (Vorlage
   `Prefabs/Target.prefab`), `RuntimeMoveGizmo` und
   `RuntimeInterpolationSelector` anlegen und die `IkPath` des Roboters
   eintragen. Vorbild: `SmartXR.Showcase.Integration/Resources/IKManager.prefab`.

## Offen

- Die zwei Materialien sind URP Lit. Das widerspricht der Regel "kein
  Material mitliefern" (`docs/Modul-Vertraeglichkeit.md`); besser legt der
  Zielpunkt sie zur Laufzeit über `VisualMaterial` an.
- Viele Zugriffe auf `IkPath` und `IkSolver` laufen noch über Reflexion
  (aus der Zeit mit realvirtual). Seit die Typen im selben Paket liegen,
  ginge das direkt.
- Kein Kapitel, keine Tests in diesem Ordner; die Kapitel zur Bahnplanung
  liegen im Kurs der Schau.
