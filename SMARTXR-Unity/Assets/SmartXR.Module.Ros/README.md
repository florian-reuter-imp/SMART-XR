# Modul ROS-Anbindung (Ros)

Die Brücke zu einem ROS-2-Stapel über den ROS-TCP-Connector. Keines der
Skripte ist an ein bestimmtes Modell gebunden: Sie arbeiten über
Gelenknamen und Transforms. In der Schau trägt das Modul den Stand
*ROS interface* und die Bahnplanung mit MoveIt.

| Datei | Richtung | Thema |
|---|---|---|
| `UnityWaypointSender.cs` | Unity nach ROS | `/unity_waypoints` (`PoseArray`) |
| `UnityPlanningTrigger.cs` | Unity nach ROS | `/unity_start_planning` (`Bool`) |
| `UnityExecuteTrigger.cs` | Unity nach ROS | `/unity_execute_trajectory` (`Bool`) |
| `UnityTrajectoryReceiver.cs` | ROS nach Unity | `/unity_planned_trajectory` (`JointTrajectory`) |
| `RobotJointGoalSender.cs` | Unity nach ROS | `/unity_joint_goal` (`JointState`), Aktion `Roboter/ZielSenden` |
| `UrdfJointNames.cs` | | URDF-Gelenkname einer Komponente, ohne die Laufzeit des URDF-Importers (Android) |

Assembly: `SmartXR.Ros`. Die Sender und Empfänger liegen ohne Namensraum
wie vorher, `UrdfJointNames` im Namensraum `SmartXR.Ros` (vorher
`SmartXR.Showcase.Integration`).

**Verbindung und Namensraum (seit 26.11.).** Jede Komponente hat die Felder
`Connection` (leer: die Standardverbindung der Szene, wie vorher) und
`Namespace` (leer: keiner; `/so101_b` macht aus `/joint_states`
`/so101_b/joint_states`). Aufgelöst wird über `RosEndpoint` in der Assembly
`SmartXR.Ros.Service`; niemand ruft mehr `ROSConnection.GetOrCreateInstance()`
selbst. Damit kann eine Szene zwei Container anbinden, je eine
`ROSConnection` mit eigenem Port.

Herkunft: die fünf Skripte aus `Assets/00-work-here/Florian/ROS Interface`
und `UrdfJointNames` aus der Integrationsschicht, am 24.11.2026 mit
unveränderten GUIDs hierher umgezogen. Den Zuschnitt beschreibt
`docs/Module.md` ("Und die ROS-Schnittstelle?").

## Einbauen

1. Pakete aus `modul.json` ins Projektmanifest, den ROS-TCP-Connector per
   Git-URL.
2. Diesen Ordner nach `Assets/` kopieren.
3. Sender und Empfänger an ein Objekt hängen; die Themen stehen als Felder
   an den Komponenten. `RobotJointGoalSender` legt sich selbst an.
4. ROS-Seite: der Stapel in `SMART-XR-Docker/v4`, Anleitung `docs/Docker.md`.

## Ein Besitzer für den Arm (seit 26.11.)

Assembly `SmartXR.Ros.Service` (braucht nur den Connector und das Paket
`com.github.hka-imp.blocks`): `RosArmService`, einer je Verbindung und
Namensraum, legt sich über `RosArmService.For` selbst am Objekt der
Verbindung an. Er abonniert `/joint_states`, `/smartxr/motion_done`,
`/unity_planned_trajectory` und `/smartxr/bt_status` je einmal und
verteilt über Ereignisse; nie `Unsubscribe`. Gesendet wird nur für den
Besitzer des Arms (`ResourceArbiter`, Schlüssel `RosEndpoint.ArmKey`); die
einfachen Komponenten oben senden ohne Besitzer und dann nur, solange niemand
den Arm hält, oder für ihren `Owner`. Beim Besitzerwechsel hält der Dienst
Baum und Bahn an und wartet auf frischen Zustand; nach einem
Verbindungsabbruch ebenso. Anleitung für eigene Container und die Grenze
„ein Nutzer, ein ROS-Feature zur Zeit“: `SMART-XR-Docker/README.md`.

## Offen

- `RosArticulationStateReceiver` (`/joint_states` nach Unity) liegt noch in
  `SmartXR.Showcase.Integration`; er gehört hierher (Konzept Schritt 13).
