# Herkunft und Lizenzen der mitgelieferten Robotermodelle

Dieses Paket enthält **fremde Geometrie**. Sie gehört nicht uns. Was hier
steht, ist die Bedingung, unter der sie mitgeliefert werden darf, und
gleichzeitig die Erfüllung dieser Bedingung: Apache-2.0 verlangt in
Abschnitt 4(c), dass Urheber- und Zuschreibungshinweise erhalten bleiben,
und 4(b), dass Änderungen benannt werden.

Wer dieses Paket weitergibt, gibt diese Datei mit.

---

## KUKA KR 10 R1100 sixx

**Lizenz: Apache License 2.0**

| | |
|---|---|
| Quelle | [ros-industrial/kuka_experimental](https://github.com/ros-industrial/kuka_experimental), Paket `kuka_kr10_support` |
| Lizenz im Repository | Apache License 2.0 (`LICENSE` im Wurzelverzeichnis, geprüft am 09.11.2026) |
| Lizenz im Paketmanifest | `<license>BSD</license>` in `kuka_kr10_support/package.xml` |
| Autoren laut `package.xml` | Thibault Brevet (AATB GmbH), Christopher Schindlbeck (Universität Hannover), Simon Schmeisser (Optonic GmbH) |
| Betreuer | G.A. van der Hoorn (TU Delft Robotics Institute) |
| Zwischenschritt | [Daniella1/urdf_files_dataset](https://github.com/Daniella1/urdf_files_dataset) (MIT, Daniella Tola), Unterbaum `urdf_files/ros-industrial/xacro_generated/kuka/` |

### Was wir geändert haben

- Die STL-Netze sind in Unity-Netz-Assets **umgewandelt**.
- Ein Prefab mit Articulation Bodies ist hinzugefügt, mit den Gelenkgrenzen
  aus dem URDF des Quellpakets.
- Die STL-Quelldateien liegen **nicht** bei. Sie sind aus dem Quellrepo
  jederzeit zu beziehen; mitgeliefert ist nur das Ergebnis der Umwandlung.
- Sichtbare und Kollisionsnetze sind getrennt erhalten, wie im Quellpaket.

### Der Widerspruch in den Lizenzangaben

Das Repository deklariert Apache-2.0, `kuka_kr10_support/package.xml` sagt
weiter `BSD`. Beide Lizenzen sind freizügig und erlauben die
Weitergabe mit Hinweis. Der Widerspruch steht upstream; wir glätten ihn
nicht, sondern nennen beide Angaben.

---

## SO-101

**Lizenz: Apache License 2.0**

| | |
|---|---|
| Entwurf | [TheRobotStudio/SO-ARM100](https://github.com/TheRobotStudio/SO-ARM100), Apache-2.0 (`LICENSE` im Wurzelverzeichnis, geprüft am 09.11.2026) |
| ROS-Beschreibung | [Pavankv92/lerobot_ws](https://github.com/Pavankv92/lerobot_ws), Commit [`49686a8`](https://github.com/Pavankv92/lerobot_ws/commit/49686a8cec605f8744586bb19117ce2a69cef313), Apache-2.0 |

### Was wir geändert haben

- URDF-Import nach Unity, Articulation Bodies, Werkzeugpunkt ergänzt.
- Unsere Kopie der ROS-Beschreibung ist in sieben Dateien gepatcht; die
  Unterschiede sind dateiweise in `docs/Licensing.md` des SMART-XR-Repositorys aufgelistet.
- Die Netze liegen als Unity-Netze unter `Runtime/so101_description/meshes`,
  erzeugt beim URDF-Import aus den STL-Dateien der Quelle. Die STL-Dateien
  selbst liefern wir nicht mit: Unity importiert sie gar nicht, sie wären
  16 MB ohne Wirkung. Wer sie braucht, holt sie aus der Quelle.
- Am 11.11.2026 reparierte `Assets/Editor/SmartXrSo101Kur.cs` fünfundzwanzig
  Überschreibungen im Prefab, die jedem `MeshFilter` sein Netz auf `null`
  setzten. Das Modell war dadurch vollständig unsichtbar: Renderer da,
  Material da, Netz leer. Geändert wurde nur, welches Netz ein Renderer
  nimmt, nicht das Netz selbst.

---

## Was diese Prüfung **nicht** sagt

Geprüft wurde am 09.11.2026, was die Quellen **sagen**: Beide Repositories
tragen eine Apache-2.0-Lizenzdatei, und keines nimmt Netze, CAD-Dateien
oder 3D-Modelle davon aus. Weder ein README noch eine Notiz nennt einen
Hersteller als Rechteinhaber der Geometrie, und keine Quelle beschreibt,
woher die Netzdateien stammen.

Was daraus **nicht** folgt: dass die Beitragenden das Recht hatten, aus
Hersteller-CAD abgeleitete Geometrie zu lizenzieren. Diese Frage beantwortet
keine der Quellen, und beantworten könnte sie nur der Hersteller.

Zugrunde liegt eine ausdrückliche, freizügige Lizenz, erteilt von
langjährigen öffentlichen Projekten mit institutionellem Betreuer.

Das ist eine Abwägung und keine Gewissheit. Sie ist hier aufgeschrieben,
damit sie nachvollziehbar ist und jemand sie später anders treffen kann.
