# Branding

Logos und Marken dieses Projekts. **Hier und nicht im TCS-Paket** — das Paket
soll anderen Hochschulen angeboten werden und trägt deshalb nur die Plätze,
nicht die Bilder.

## Das Logo einlegen

`RuntimeContentUI` hat zwei Felder, `hkaLogo` und `impLogo`, beide vom Typ
`UnityEngine.UI.Image`. Sie nehmen jedes `Sprite`; bleibt eines leer, wird
einfach kein Logo gezeigt.

Verdrahtet ist bisher nur `impLogo`, und zwar in zwei Prefabs:

| Prefab | Objekt |
|---|---|
| `Assets/00-work-here/Florian/FinalScenes/TCS.prefab` | `IMP_Logo` |
| `Assets/00-work-here/Florian/RobotLibrary/Library.prefab` | dasselbe Objekt |

Die Fläche ist **513 × 135** UI-Einheiten, Seitenverhältnis also **3,8 : 1**.

**Export:** PNG, transparenter Hintergrund, Breite **1024 px** (also etwa
1024 × 269). Das ist für eine Weltraum-Canvas in VR reichlich; 2048 px geht
auch, wenn Textkanten im Logo scharf bleiben sollen. Die Vektorquelle liegt in
`Packages/com.github.hka-imp.tcs/Branding~/HKA_IMP_Logo_Gesamt-h_RGB.svg`
— der Tilde-Ordner ist für Unity unsichtbar, braucht also keinen Importeur und
kostet keine Paketabhängigkeit.

**Importeinstellungen** in Unity, nach dem Ablegen:

- Texture Type: `Sprite (2D and UI)`
- Alpha Is Transparency: an
- Generate Mip Maps: an (das Logo wird in VR auch schräg und aus der Ferne
  gesehen; ohne Mipmaps flimmern die Kanten)
- Max Size: 1024, Compression: Normal Quality

Danach in beiden Prefabs bei `impLogo` zuweisen.

## Warum nicht im Paket

`com.unity.vectorgraphics` wurde am 19.10. entfernt. Es hing allein an diesen
zwei Feldern und einer einzigen SVG — und war ein **Vorschaupaket**, das Unity
6000.3.0a5 verlangte, die höchste Untergrenze im ganzen Projekt. Für zwei
Logos ist das zu teuer, zumal eine Weiterverwendung ohnehin andere Logos
zeigen will. Begründung ausführlich in
[docs/Module.md](../../../../docs/Module.md).

## Noch zu entscheiden

Zwei fest benannte Logoplätze einer bestimmten Einrichtung sind in einem
wiederverwendbaren Paket der falsche Entwurf; eine allgemeine Liste wäre
besser. Umbenennen bricht aber die Verdrahtung in bestehenden Prefabs, deshalb
ist es nur vorgemerkt.
