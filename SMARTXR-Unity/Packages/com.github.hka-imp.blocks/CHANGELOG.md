# Änderungen

Dieses Projekt folgt [Semantic Versioning](https://semver.org/lang/de/).

## [0.2.0] - noch nicht veröffentlicht

### Bausteine und Aktivierungen

- `FeatureBlock`: Wurzel eines Bausteins mit `Needs`, Zustand
  (`Inactive`, `Waiting`, `Active`, `Degraded`), `StateChanged`,
  `BusyText`, `TakeOver`. Stellt seine Ansprüche beim Vermittler, sobald
  die Aktivierung will, und gibt sie frei, sobald nicht.
- Eingabesperre eines inaktiven oder wartenden Bausteins: Collider unter
  `InputRoot` aus (nicht an Articulation-Gliedern, nicht kinematischen
  Körpern, Aktivierungs-Zonen), Canvas-Gruppen nicht bedienbar.
  `BlockInputExempt` nimmt Teilbäume aus.
- `BlockActivation` mit `AlwaysOnActivation`, `ButtonActivation`,
  `ZoneActivation`, `DistanceActivation` (Hysterese); `BlockViewer`.
- `IBlockContent`, `BlockContent`.
- Neue Test-Assembly `SmartXR.Blocks.Tests.PlayMode`.

### Eingabefilter für XRI

- Neue Assembly `SmartXR.Blocks.Xri` (nur mit XR Interaction Toolkit ab
  3.0, `SMARTXR_XRI`): `BlockInteractionFilter` hängt als Hover- und
  Select-Filter an jedem `XRInteractionManager` (nach jedem Szenenladen und
  einmal je Sekunde). Ein Interactable unter einem Baustein ist nur
  bedienbar, wenn der Baustein aktiv ist und, falls er eine Hand
  beansprucht (`ResourceKey.HandLeft`/`HandRight`), diese Hand hält. XRI
  prüft die Filter auch für bestehende Auswahl: Wird der Baustein inaktiv,
  lässt die Hand los. Ohne Baustein und unter `BlockInputExempt`
  unberührt.
- Zugreifen ist Anfassen: Greift eine Hand nach einem Interactable, dessen
  aktiver Baustein diese Hand beansprucht, aber nicht hält, ruft der Filter
  `ResourceArbiter.Touch`.
- Play-Mode-Tests `SmartXR.Blocks.Xri.Tests`.

### Globale Einstellungen

- `SettingControl.Bind(owner, setting, control, priority)`: fragt
  `ResourceKey.Setting(setting)` an und zeigt das Bedienelement nur,
  solange der Anspruch erteilt ist. So gibt es für eine globale Einstellung
  höchstens einen Schalter, auch wenn mehrere Bausteine einen mitbringen.

### Prefabs aus Code

- Neue Editor-Assembly `SmartXR.Blocks.Editor`: `BlockPrefabBuilderAttribute`
  kennzeichnet statische Bauer, `BlockPrefabs.BuildAll` ruft alle (auch im
  Batchbetrieb), `BlockPrefabs.Save` speichert und räumt auf.
- Tests: `BausteinPrefabsTests` (Edit Mode), `PrefabAlleinTests` (Play Mode,
  jedes Baustein-Prefab allein in leerer Szene).

## [0.1.0] - noch nicht veröffentlicht

Erste Fassung: der Vermittler für geteilte Ressourcen.

- `ResourceKey`, `IResourceOwner`, `NamedOwner`, `Claim` mit `ClaimState`.
- `ResourceArbiter`: Anspruch, Übernehmen, Freigabe, `ReleaseAll`, `Touch`,
  Abfragen, zählbare Kapazität, Ereignis `OwnerChanged`.
- Politiken `LastClaimWins` (Vorgabe) und `PriorityPolicy`.
- `IResourceHandover`: Übergabe mit Release und Acquire, je Phase mit
  Zeitgrenze. Der alte Besitzer verliert sofort, der neue bekommt erst nach
  Acquire.
- `IResourceUser`: ein Dienst, der im Auftrag eines Besitzers arbeitet.
- Der Host legt sich beim ersten Anspruch selbst an; alles wird bei jedem
  Play-Start zurückgesetzt.

Warum ein eigenes Paket und nicht eine Assembly in xrcontrols: Wer nur den
Vermittler will, soll nicht XRI als Abhängigkeit mitbekommen.
