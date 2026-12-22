# Feature Blocks

Bausteine, die sich eine Szene teilen, ohne still um dieselben Dinge zu
streiten. Das Paket hat außer Unity keine Abhängigkeit.

## Wozu

Zwei Features in einer Szene greifen schnell auf dieselbe Ressource zu: auf
einen ROS-Arm, auf eine Hand, auf die Ebenen des Compositors. Ohne Absprache
gewinnt, wer zuletzt sendet, und keiner weiß davon. Hier stellt jeder seinen
**Anspruch** bei einem zentralen **Vermittler**, eine austauschbare
**Politik** entscheidet, und wer warten muss, kann sagen, auf wen.

## Was drin ist

Assembly `SmartXR.Blocks`, Namensraum `SmartXR.Blocks`:

| Typ | Wofür |
|---|---|
| `ResourceKey` | Name einer Ressource: Art und Qualifizierer, etwa `RosArm("127.0.0.1:10000", "")`, `HandLeft`, `Layers`, `Setting("framesInFront")` |
| `IResourceOwner`, `NamedOwner` | Wer beansprucht; `DisplayName` steht in "in use by X" |
| `Claim`, `ClaimState` | Ein Anspruch: `Pending`, `Granted`, `Revoked` (wartet weiter), `Released`; Ereignisse `Granted`, `Revoked`, `Released` |
| `ResourceArbiter` | Der Vermittler: `Request`, `TakeOver`, `Release`, `ReleaseAll`, `Touch`, `Holds`, `OwnerOf`, `SetCapacity`, `RegisterHandover`, Ereignis `OwnerChanged` |
| `IArbiterPolicy`, `LastClaimWins`, `PriorityPolicy` | Wer gewinnt. Vorgabe: der jüngste Anspruch |
| `IResourceHandover` | Für Ressourcen, deren Übergabe Zeit braucht: erst `Release` beim alten Besitzer, dann `Acquire` für den neuen, jeweils mit Zeitgrenze |
| `IResourceUser` | Ein Dienst, der im Auftrag eines Besitzers arbeitet und nur sendet, solange dieser die Ressource hält |

## Benutzen

```csharp
using SmartXR.Blocks;

var ich = new NamedOwner("Path planning");
Claim arm = ResourceArbiter.Request(ich, ResourceKey.RosArm("127.0.0.1:10000", ""));
arm.Granted += _ => Debug.Log("mine");
arm.Revoked += _ => Debug.Log("in use by " + ResourceArbiter.OwnerOf(arm.Key)?.DisplayName);
// ...
arm.Release();
```

Ein Anspruch, der entzogen wurde, bleibt stehen und bekommt die Ressource
zurück, sobald sie frei wird. `TakeOver` stellt ihn mit einer Priorität über
allen Haltern, für einen Knopf "Take over".

**Zählbare Ressourcen:** `SetCapacity(key, n)`, je Anspruch `amount`.

**Übergabe mit Zeit:** Wer `RegisterHandover(key, h)` aufruft, bekommt bei
jedem Besitzerwechsel und jeder Freigabe `h.Release(alt, done)` und vor jeder
Erteilung `h.Acquire(neu, ready)`. Der Vermittler wartet auf die Rückrufe,
höchstens `h.TimeoutSeconds` je Phase. Der alte Besitzer verliert die
Ressource **sofort** (sein Anspruch ist `Revoked`), der neue bekommt sie erst
nach `ready`.

## Politik

| Politik | Regel |
|---|---|
| `LastClaimWins` (Vorgabe) | Der jüngste Anspruch oder `Touch` gewinnt |
| `PriorityPolicy` | Höhere Priorität verdrängt, bei gleicher der jüngste |

Eine eigene Politik setzt man mit `ResourceArbiter.Policy = ...`. Sie muss
antisymmetrisch verdrängen: Darf A B verdrängen, darf B A nicht, sonst
wechseln sich beide endlos ab. Die Schau von SMART-XR setzt ihre eigene
(`ShowcasePolicy`, im Paket showcase): Der wache Stand bekommt alles.

## Bausteine

Ein **Baustein** ist ein Feature samt Inhalt, Aktivierung und Ansprüchen,
das man als Prefab in eine fremde Szene zieht:

| Typ | Wofür |
|---|---|
| `FeatureBlock` | Wurzel des Bausteins. `Needs` (Liste von `ResourceRequest`: Art, Qualifizierer, optional, Priorität, Menge), Zustand `Inactive`, `Waiting`, `Active`, `Degraded`, Ereignis `StateChanged`, `BusyText` ("ROS arm in use by X"), `TakeOver()`. Stellt die Ansprüche, sobald die Aktivierung will. |
| `BlockActivation` | Ob der Baustein aktiv sein **will**. Genau eine auf dem Objekt des Bausteins; fehlt sie, gilt immer an. Entfernbar, auch zur Laufzeit, ohne den Baustein anzufassen. |
| `AlwaysOnActivation`, `ButtonActivation`, `ZoneActivation`, `DistanceActivation` | an, solange eingeschaltet; per Knopf (`Toggle`, `Set`, an jedes UnityEvent); solange der Betrachter in einem Collider steht; nach Abstand in der Ebene mit Hysterese |
| `BlockViewer` | Wer der Betrachter ist (Vorgabe: Hauptkamera, austauschbar über `Provider`) |
| `IBlockContent`, `BlockContent` | Inhalt erfährt `OnBlockActivated`, `OnBlockDeactivated`, `OnResourceGranted`, `OnResourceRevoked` |
| `BlockInputExempt` | Nimmt einen Teilbaum von der Eingabesperre aus (Knopf "Take over") |

**Inaktiv heißt wirklich inaktiv.** Nicht `SetActive` (Articulation-
Hierarchien überstehen das nicht), sondern: Collider unter `InputRoot` aus
(außer an Articulation-Gliedern, an nicht kinematischen Körpern und an der
eigenen Zone), Canvas-Gruppen nicht bedienbar. Ob der Inhalt sichtbar
bleibt, entscheidet der Inhalt.

```csharp
var block = gameObject.AddComponent<FeatureBlock>();       // ohne Aktivierung: immer an
block.AddNeed(ResourceRequest.Required(ResourceKey.HandRight));
block.StateChanged += (b, vorher) => Debug.Log(b.State + " " + b.BusyText);
```

## Eingabe

Assembly `SmartXR.Blocks.Xri`, nur übersetzt, wenn das XR Interaction
Toolkit ab 3.0 im Projekt ist. `BlockInteractionFilter` hängt sich als
globaler Hover- und Select-Filter an jeden `XRInteractionManager`; kein
Interactable muss dafür angefasst werden. Ein Interactable unter einem
Baustein ist nur bedienbar, solange der Baustein aktiv ist; beansprucht er
eine Hand (`HandLeft`, `HandRight`), gilt das für diese Hand nur, solange er
sie hält. Wird der Baustein inaktiv, lässt die Hand los.

Was XRI nicht abdeckt, regelt der Baustein selbst (Collider aus,
Canvas-Gruppen gesperrt) oder das Paket xrcontrols: `BlockInputMap` für die
Eingabekarte (`InputContext`), `NoAutoGrab` und `FeatureBlock.AutoGrabRobots`
gegen den automatischen Griff am Werkzeugpunkt.

## Selbst angelegt

`ResourceArbiter` ist eine statische Fassade. Der Host, der die
Zeitgrenzen prüft, entsteht beim ersten Anspruch; ein Baustein in einer
leeren Szene braucht keine Vorbereitung. Bei jedem Play-Start wird alles
zurückgesetzt, auch ohne Domain Reload.

## Grenze

Der Vermittler ist prozesslokal. Ein zweites Gerät, das sich mit demselben
ROS-Container verbindet, sieht ihn nicht. Mehrbenutzerbetrieb ist nicht
Ziel: ein Nutzer, ein Feature je Ressource zur Zeit.

## Tests

Edit Mode, `SmartXR.Blocks.Tests`: Erteilung, Entzug in der richtigen
Reihenfolge, Rückgabe, `ReleaseAll`, Übergabe mit Zeitgrenze, zählbare
Kapazität, Prioritäten, Zurücksetzen, Selbstanlage des Hosts; Bausteine
ohne Aktivierung, Aktivierung entfernt, Zustandsfolge, Eingabesperre.

Play Mode, `SmartXR.Blocks.Tests.PlayMode`: Abstand mit Hysterese, Zone,
Aktivierung zur Laufzeit entfernt und angehängt, Selbstanlage des
Vermittlers aus einem Baustein.

## Lizenz

Apache-2.0. Copyright 2026 Hochschule Karlsruhe (HKA), Institute of
Materials and Processes (IMP).

## Herkunft

Entstanden im Projekt SMART-XR (Konzept: `docs/Bausteine-Konzept.md` im
Hauptprojekt). SMART-XR wurde gefördert durch **Open Call 2** des
MASTER-Projekts ([master-xr.eu](https://master-xr.eu/)), das seine Mittel
aus dem Programm Horizont Europa der Europäischen Union unter der
Fördervereinbarung Nr. 101093079 erhielt.
