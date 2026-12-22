# ROS 2 stack in Docker

**What the image contains.** It starts from the official ROS image
`ros:humble-ros-base-jammy`, pinned by digest in
`SMART-XR-Docker/v4/Dockerfile`. On top it installs the apt packages listed
there (MoveIt, ros2_control with ros2_controllers, BehaviorTree.CPP, ros_gz,
CycloneDDS, the robot and joint state publishers, colcon and a few tools),
then builds the packages from `SMART-XR-Docker/v4/ws/src` (our own plus the
adapted `lerobot_*` packages and Unity's `ros_tcp_endpoint`); an optional
`gui` stage adds a browser desktop for RViz.

SMART-XR can hand motion planning and execution to a real ROS 2 stack:
MoveIt plans, ros2_control executes, and Unity shows the result. Everything
on the ROS side runs in Docker. Unity talks to it over one TCP port.

This page is the user guide for that stack. Background, topic flow and
history are in [ROS-Stapel.md](ROS-Stapel.md) (German).

You only need this for the **ROS interface** stand in the showcase and for
the **ROS backend** of the behaviour tree module. Everything else in
SMART-XR runs without Docker.

## What runs where

One image, built from `SMART-XR-Docker/v4`, one service for normal use:

| Service | Profile | Image | Ports (host) | What it does |
|---|---|---|---|---|
| `sim` | default | `smartxr-ros:humble` | 10000, 1667 | MoveIt `move_group`, ros2_control with fake hardware, `unity_planner`, `so101_trajectory_executor`, `smartxr_bt_server`, and the Unity endpoint `ros_tcp_endpoint` |
| `test_gui` | `gui` | `smartxr-ros-gui:humble` | 6080 | RViz on a desktop in your browser (noVNC) |
| `build_ws` | dev override | `smartxr-ros:humble` | none | builds `./ws` live for development, then exits |

Ports:

- **10000**: Unity ROS-TCP-Endpoint. The only port Unity needs.
- **1667**: Groot2 monitor for a running behaviour tree. Optional.
- **6080**: noVNC desktop with RViz (`gui` profile only).

All three are published on `127.0.0.1` unless you change it (see
[Headset on the network](#headset-on-the-network)).

Topics Unity uses (all relayed by `ros_tcp_endpoint`):

| Topic | Type | Direction | Unity side |
|---|---|---|---|
| `/joint_states` | `sensor_msgs/JointState` | ROS to Unity | `RosArmService` (one subscription, shared by `RosArticulationStateReceiver` and `RosBtBackend`) |
| `/unity_waypoints` | `geometry_msgs/PoseArray` | Unity to ROS | ROS interface stand, `UnityWaypointSender` |
| `/unity_start_planning` | `std_msgs/Bool` | Unity to ROS | ROS interface stand, `UnityPlanningTrigger` |
| `/unity_planned_trajectory` | `trajectory_msgs/JointTrajectory` | ROS to Unity | `RosArmService`, `UnityTrajectoryReceiver` |
| `/unity_execute_trajectory` | `std_msgs/Bool` | Unity to ROS | ROS interface stand, `UnityExecuteTrigger` |
| `/unity_joint_goal` | `sensor_msgs/JointState` | Unity to ROS | ROS interface stand, `RobotJointGoalSender` |
| `/smartxr/motion_done` | `std_msgs/Bool` | ROS to Unity | `RosArmService`, `UnityMotionDoneReceiver` (ROS interface stand) |
| `/smartxr/cancel_motion` | `std_msgs/Bool` | Unity to ROS | `RosArmService`, when the arm changes owner |
| `/smartxr/bt_tree`, `/smartxr/bt_command` | `std_msgs/String` | Unity to ROS | `RosBtBackend`; `RosArmService` sends `stop` when the arm changes owner |
| `/smartxr/bt_status` | `std_msgs/String` | ROS to Unity | `RosArmService`, `RosBtBackend` |
| `/smartxr/signal/<name>` | `std_msgs/Bool` | Unity to ROS | `RosBtBackend` |

No ROS services are called from Unity; MoveIt's `/compute_ik` and
`/move_action` are used only inside the container.

`/smartxr/motion_done` is **not** internal: the planner reports a failed
plan there, the executor the end of a motion (success or failure), and both
the behaviour tree server and Unity listen. The ROS interface stand uses it
to say "Planning failed" or "Execution finished". The message is a bare
`Bool` without a sender; that is one reason why only one feature drives the
arm at a time (see [One user, one ROS feature at a time](../SMART-XR-Docker/README.md#one-user-one-ros-feature-at-a-time)).

`/smartxr/cancel_motion` cancels a running motion: the executor cancels the
controller goal (the arm stops and holds) and the planner drops a plan still
in progress. The behaviour tree server sends it when a move node is halted,
Unity when the arm changes owner. One topic stays inside the container:
`/smartxr/execute_trajectory` (the behaviour tree server hands the
trajectory planned for a move node to the executor).

How the container is built, how to build your own for another robot, and how
to connect it to a scene object by port or namespace:
[SMART-XR-Docker/README.md](../SMART-XR-Docker/README.md#how-the-container-is-built).

How a motion flows: Unity sends a goal (waypoint pose or joint goal),
`unity_planner` asks MoveIt for inverse kinematics and a collision-free
trajectory, the trajectory goes back to Unity for display and, on request,
to `so101_trajectory_executor`, which hands it to the ros2_control
`arm_controller`. The resulting `/joint_states` stream back to Unity, so
the model in the scene always shows what ROS believes the robot is doing.

**Simulation and real robot.** Today ros2_control runs with fake hardware
(`USE_FAKE=true`, `fake_components/GenericSystem`): joint states are
simulated and no robot is needed. The design keeps everything else (Unity,
MoveIt, topics, RViz) identical for a real SO-101; only the ros2_control
hardware interface would change. That driver for the Feetech servo bus does
not exist yet, see [ROS-Stapel.md](ROS-Stapel.md).

## Prerequisites

- **Docker Desktop** on Windows (WSL 2 backend) or Docker Engine with the
  Compose plugin on Linux. Compose v2.20 or newer (for `--profile "*"`).
- About **12 GB** free disk space for the images and the build cache. The
  runtime image is roughly 5 GB, the GUI image a bit more.
- Network access during the build (Docker Hub, `packages.ros.org`,
  `raw.githubusercontent.com` for rosdep). Running needs no network.
- A checkout of this repository. Nothing else: the ROS sources, including
  the Unity endpoint, are in `SMART-XR-Docker/v4/ws/src`.

## Build

```
cd SMART-XR-Docker/v4
docker compose --profile gui build
```

Without `--profile gui` only the headless image is built, which is all
Unity needs. The first build takes 10 to 20 minutes, later builds are cached.

A `.env` file is **optional**. Every setting has a default; copy
`.env.example` to `.env` only if you want to change one.

## Run

```
docker compose up -d                 # ROS stack for Unity
docker compose ps                    # wait until sim shows "healthy"
docker compose logs -f sim           # follow the log (Ctrl+C stops following only)
```

`healthy` means the endpoint process runs and listens on port 10000, and
`move_group` runs. That usually takes 15 to 30 seconds. The check reads
`/proc/net/tcp` instead of connecting, because the endpoint sends to its
newest client and a probe would take the stream from Unity.

If the endpoint process ends, `ros2 launch` starts it again after one second
(`respawn` in `sim_bringup.launch.py`), and Unity reconnects by itself. Only
if it does not come back does `sim` turn `unhealthy`, after three failed
checks (about 15 s). Startup has its own window of 180 s that does not count.

With RViz in the browser:

```
docker compose --profile gui up -d
```

then open <http://localhost:6080/vnc.html>.

## Point Unity at it

The scripts get their connection from the field **Connection** on each
component; empty means `ROSConnection.GetOrCreateInstance()` of the
ROS-TCP-Connector, the scene's default connection. A second container on
another port gets its own `ROSConnection` object, see
[Connect it to the right scene object](../SMART-XR-Docker/README.md#connect-it-to-the-right-scene-object).
If the project contains
`Assets/Resources/ROSConnectionPrefab.prefab`, that prefab supplies the
settings; otherwise the connector creates a connection with its defaults,
ROS IP `127.0.0.1` and port `10000`. The SMART-XR showcase ships without the
prefab and therefore uses the defaults. To change address or port, open
**Robotics > ROS Settings** in the editor: it creates the prefab, and your
values apply from then on.

The connector must be compiled for **ROS 2**: the scripting define symbol
`ROS2` has to be set for the platform you build for (Project Settings >
Player > Other Settings > Scripting Define Symbols, or the protocol choice
in Robotics > ROS Settings, which sets it for the active platform only).
Without it the connector speaks the ROS 1 wire format, and messages with a
header, such as `/joint_states`, arrive garbled or not at all. Check this
separately for **Windows** and **Android**: a standalone Quest build is an
Android build.

- **Unity editor, or Quest over Link / Air Link:** Unity runs on this PC.
  Keep `127.0.0.1`. Nothing else to do.
- **Quest running the app standalone:** set the ROS IP to the LAN address
  of the PC that runs Docker (`ipconfig`, the IPv4 address of the Wi-Fi or
  Ethernet adapter), rebuild the app, and follow
  [Headset on the network](#headset-on-the-network). Private network only.

In the scene the connector shows a small HUD in the top left corner with
the address and the connection state. In the showcase, open the **ROS interface** stand: the
SO-101 follows `/joint_states`, and the readout says how many joints matched.

## Check that it works

From the host:

```powershell
Test-NetConnection 127.0.0.1 -Port 10000     # TcpTestSucceeded : True
```

Inside the container:

```
docker compose exec sim bash -lc "source /ws/install/setup.bash && ros2 node list"
docker compose exec sim bash -lc "source /ws/install/setup.bash && ros2 topic list"
docker compose exec sim bash -lc "source /ws/install/setup.bash && ros2 run smartxr_bt selbsttest.py"
```

Expect, among others, the nodes `/move_group`, `/ros_tcp_endpoint`,
`/unity_planner`, `/smartxr_bt_server`, `/controller_manager`, and the
topics listed above. The self test sends a small behaviour tree, runs it and
reads the status back, without Unity and without a robot. If it passes,
the ROS side is fine and any remaining problem is on the Unity side.

Two further checks, both without Unity:

```
# A behaviour tree moves the arm: two MoveToJoints, tree must end in success
docker compose exec sim bash -lc "source /ws/install/setup.bash && python3 /ws/src/smartxr_bt/test/motion_check.py"

# The Unity tree runner gives the same node states as BehaviorTree.CPP
docker compose run --rm --no-deps -v "../../SMARTXR-Unity/Assets/SmartXR.Module.BehaviorTrees/BehaviorTrees.Tests/Equivalence:/cases:ro" sim bash -lc "source /ws/install/setup.bash && python3 /ws/src/smartxr_bt/test/equivalence.py /cases -q"
```

The first needs the running stack and prints `PASS`. Add `--halt` to check
that halting a move stops the arm and the next move still works, or
`--unreachable` to check that an impossible goal fails at once. The second starts its
own server on a private ROS domain (no MoveIt, no running stack needed),
replays the golden traces of the Unity tests tick by tick against the real
library and prints a table of mismatches; `All cases match
BehaviorTree.CPP.` is the expected end.

**Behaviour tree commands.** `/smartxr/bt_command` accepts `start`,
`pause`, `tick` (one tick, then paused), `tick_rate <hz>`, `stop` and
`reset`. **Groot2** can watch a running tree on port 1667; it is optional
and follows the same `BIND` setting as port 10000. Details in
[Verhaltensbaeume.md](Verhaltensbaeume.md) (German).

The versions that went into the image are recorded inside it:

```
docker compose exec sim cat /opt/smartxr/build-info.txt
docker compose exec sim cat /opt/smartxr/ros-packages.txt
```

## Stop

```
docker compose --profile "*" down
```

This stops and removes the containers of all profiles. Images stay, so the
next start is fast.

The clean shutdown comes from this container definition, not from the TCP
endpoint: `compose.yaml` runs `ros2 launch` as the main process and stops it
with SIGINT, so every node is taken down in order. The endpoint package itself
(`ros_tcp_endpoint` v0.7.0, with the small SMART-XR patch described under
versions) has no signal handler of its own and
cleans up only after its spin loop returns. If you start it natively without
this container and kill it hard, its nodes stay registered and show up again
as several `/ros_tcp_endpoint` entries in `ros2 node list`. End a native run
with Ctrl+C.

## Headset on the network

**Default: do not open the endpoint.** `BIND=127.0.0.1` covers the Unity
editor and a Quest over Link or Air Link, because Unity then runs on the PC.
Note that Air Link itself already needs a private network: on eduroam or any
other university, company or public Wi-Fi it usually does not work, and
neither does anything below.

Opening the port is only for a Quest that runs the app **standalone**, and
only on a **private network you control**: your own router, or a phone
hotspot that only the PC and the headset use.

> **Risks of `BIND=0.0.0.0`**
>
> - The ROS endpoint has **no authentication and no encryption**. Everyone
>   who can reach port 10000 on that network can publish into the ROS graph,
>   send motion goals and read all robot data. With a real robot attached,
>   that means anyone on the network can move it.
> - Port 1667 (Groot2 monitor) opens with it.
> - On a university, company or public network this exposes the stack to
>   everyone there, and the PC may even have a publicly routed address.
>   **Never do this on eduroam or any network you do not control.**

If those conditions hold:

1. Create or edit `SMART-XR-Docker/v4/.env` and set `BIND=0.0.0.0`.
2. Restart: `docker compose up -d`.
3. Make sure Windows treats this network as **Private**
   (Settings > Network & internet > your connection > Network profile type),
   then allow the port for private networks only (PowerShell as administrator):

   ```powershell
   New-NetFirewallRule -DisplayName "SMART-XR ROS endpoint" -Direction Inbound `
     -Protocol TCP -LocalPort 10000 -Action Allow -Profile Private
   ```

   With `-Profile Private` the rule does nothing on a network Windows
   classes as Public, which is the intended safety net.
4. Check from another device on the same network, for example
   `Test-NetConnection <pc-ip> -Port 10000` on a second PC.

The browser desktop has its own setting, `GUI_BIND`, and stays on
`127.0.0.1` when you open 10000 for the headset. If you open it too, set
`VNC_PASSWORD`; the same risks apply.

**Close it again when you are done:** remove `BIND` from `.env`, run
`docker compose up -d`, and delete the firewall rule
(`Remove-NetFirewallRule -DisplayName "SMART-XR ROS endpoint"`).

## Development

To work on the ROS packages without rebuilding the image each time, use the
override file. It bind-mounts `./ws`, builds it with
`colcon build --symlink-install` in a one-shot `build_ws` service, and
starts `sim` from that build:

```
docker compose -f compose.yaml -f compose.dev.yaml up
```

Python changes take effect when `sim` restarts; C++ changes need the
command again. The build output lands in `ws/build` and `ws/install`
(gitignored). This setup also sees the generated robot packages in
`ws/src/generated` (from `tools/roboter-nach-ros.py`); the image does not.

## Rebuild from scratch

Everything needed is in the repository. On a machine that has never built
the stack:

```
git clone <repository-url>
cd SMART-XR/SMART-XR-Docker/v4
docker compose --profile gui build --no-cache --pull
docker compose up -d
```

`run.ps1` does the same on Windows and then follows the log.

What the build uses:

| Input | Where it comes from | Pinned how |
|---|---|---|
| Base image `ros:humble-ros-base-jammy` | Docker Hub (OSRF official image) | tag **and** digest in `Dockerfile`, `compose.yaml`, `.env.example` |
| ROS and Ubuntu packages | `packages.ros.org`, Ubuntu archive | not pinned (the ROS repository keeps only the newest build); resolved versions are written to `/opt/smartxr/ros-packages.txt` |
| rosdep database | `raw.githubusercontent.com/ros/rosdistro` | latest at build time |
| `ros_tcp_endpoint` | vendored in `ws/src`, upstream tag `ROS2v0.7.0` (commit `54c1a64b`) of Unity-Technologies/ROS-TCP-Endpoint with one SMART-XR patch in `server.py` and `default_server_endpoint.py` (marked in the file headers, listed in the package `CHANGELOG.md`): a re-registered topic no longer ends the endpoint with `InvalidHandle` | in the repository |
| SO-101 packages `lerobot_*` | vendored in `ws/src`, from Pavankv92/lerobot_ws at `49686a8` with local patches (see [Licensing.md](Licensing.md)) | in the repository |
| SMART-XR packages | `ws/src` | in the repository |

## Updating the pins

**Why the apt packages are not pinned.** The ROS apt repository keeps only
the newest build of each package, so exact version pins would break the
build within weeks. The base image is pinned by digest instead, and every
build records the versions it actually installed in
`/opt/smartxr/ros-packages.txt`, so any two builds can be compared.


To move to a newer base image (security fixes) or another ROS distribution:

```
docker pull ros:humble-ros-base-jammy
docker image inspect ros:humble-ros-base-jammy --format "{{index .RepoDigests 0}}"
```

Put the printed `ros@sha256:...` digest after the tag in `Dockerfile`,
`compose.yaml`, `compose.dev.yaml` and `.env.example`, then rebuild with
`--no-cache` and run the checks above. For Jazzy set `ROS_DISTRO=jazzy` and
`ROS_BASE_IMAGE=ros:jazzy-ros-base-noble@sha256:...` in `.env`; the build
stops early with a clear message if the two do not match. The steps for the
Jazzy move are in [ROS-Stapel.md](ROS-Stapel.md).

## Troubleshooting

| Symptom | Cause and fix |
|---|---|
| `failed to connect to the docker API ... dockerDesktopLinuxEngine` | Docker Desktop is not running. Start it and wait until it says "Engine running". |
| `sim` stays `starting`, then `unhealthy` | Look at `docker compose logs sim`. Usually `move_group` failed to start; the first error line names the cause. |
| `Bind for 127.0.0.1:10000 failed: port is already allocated` | Another stack (an older `so101_sim_v4` container, a second checkout) holds the port. `docker ps` shows it; stop it. |
| Unity HUD stays red | Endpoint not reachable. Check `Test-NetConnection` (above) and the ROS IP in `ROSConnectionPrefab`. In a standalone Quest build, `127.0.0.1` is the headset itself. |
| Quest cannot connect, PC can | `BIND` still `127.0.0.1`, firewall rule missing, network profile "Public", the PC and headset are on different (guest) networks, or a managed network (eduroam, company Wi-Fi) isolates clients. Use your own router or hotspot. |
| `exec /entrypoint.sh: no such file or directory` | The script has Windows line endings. The `.gitattributes` and the Dockerfile now prevent this; if it still happens, re-checkout with `git checkout -- SMART-XR-Docker` and rebuild. |
| Several `/ros_tcp_endpoint` nodes in `ros2 node list` | Leftovers from containers killed without a clean shutdown (before 13.11.2026 every `docker stop` ended in SIGKILL, see `stop_signal` in `compose.yaml`). `docker compose --profile "*" down` and start again. Two `/move_group` entries are normal in MoveIt 2 Humble. |
| Unity reconnects after a dropped connection, but the HUD stays red and the log shows `InvalidHandle: cannot use Destroyable` | Fixed on 02.12.2026 in the vendored endpoint, and the endpoint now respawns. If it still happens, the `sim` container runs an old launch file or endpoint: `docker compose up -d sim` (with `-f compose.dev.yaml` for the dev setup) recreates it. |
| `docker stop` takes 30 s and the exit code is 137 | `stop_signal: SIGINT` is missing; `ros2 launch` ignores SIGTERM as PID 1. |
| Build fails at `rosdep install` | A package declares a dependency rosdep does not know. The message names the key and the package; fix the `package.xml`. |
| Build fails at `apt-get` with a GPG or signature error | The ROS apt key in the base image has expired. Update the base image digest (see above). |

## Licences of what the image pulls in

| Component | Licence |
|---|---|
| ROS 2, MoveIt, ros2_control, BehaviorTree.CPP, Gazebo bridge | Apache-2.0, BSD-3-Clause, MIT (per package) |
| `ros_tcp_endpoint` (Unity Technologies) | Apache-2.0, `LICENSE` in the package |
| `lerobot_*` (Pavankv92/lerobot_ws) | Apache-2.0 |
| SO-101 model (TheRobotStudio/SO-ARM100) | Apache-2.0 |
| SMART-XR packages `smartxr_bt`, `so101_bringup`, `unity_planner`, `so101_trajectory_executor` | Apache-2.0, like the rest of the SMART-XR code |
| Ubuntu base, XFCE, TigerVNC, noVNC (GUI image only) | various open source (GPL-2.0, MPL-2.0 and others) |

SMART-XR itself: code is Apache-2.0 (`LICENSE`), teaching content (the
JSON course chapters) is CC BY 4.0 (`LICENSE-CONTENT`). The teaching
content is not part of the image.

The images are built locally and not published to any registry. If you
publish one, the usual obligations for the GPL parts of the base system
apply (source availability).
