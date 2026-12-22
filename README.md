# SMART-XR

**Scalable Machine Automation Robotics Training in XR**

> **Status: public beta (v0.1.0-beta).** The showcase, the feature modules
> and the kinematics package build and pass their tests in Unity
> 6000.3.11f1. Expect rough edges, German-only documentation in places and
> items that have not been validated on every device. See
> [Known limitations](#known-limitations).

SMART-XR is a modular VR framework for robotics education in manufacturing
contexts. This beta ships the **SMART-XR showcase**: a ring of fifteen
stations you walk around in VR, each showing one idea from robot kinematics,
from forward kinematics through singularities and workspace to path
planning, behaviour trees and a live ROS 2 connection. Every station is built
from reusable packages and feature modules that you can take into your own
Unity project.

Developed at the Institute of Materials and Processes (IMP), Karlsruhe
University of Applied Sciences (HKA), funded through Open Call 2 of the EU
project **MASTER** (see [Acknowledgment](#acknowledgment)).

## The fifteen stations

| Station | What you see |
|---|---|
| Forward kinematics | Joint angles in, tool pose out, frame by frame along the chain |
| Inverse kinematics | Pose in, joint angles out: the closed-form OPW solution follows a moving target |
| Eight configurations | One tool pose, eight postures (shoulder, elbow, wrist), and which of them the joint limits allow |
| Jacobian and manipulability | The velocity ellipsoid at the tool and how it changes with the posture |
| Cartesian compliance | How far the tool yields under a force; the long axis is the soft direction |
| Singularities | Where the arm loses a direction of motion, and which kind of singularity it is |
| Workspace | Where the hand can get to: reachable and dexterous workspace, as points and as a cut-open surface |
| Five-axis arm | What a five-axis arm (SO-101) can and cannot reach of a six-number pose |
| Matrix board | The tool pose as a live 4x4 homogeneous matrix |
| Velocity vector | The velocity of the moving tool point as an arrow along its travelled path |
| URDF versus DH | The same robot described as a URDF chain and with Denavit-Hartenberg parameters |
| Behavior trees | A small pick-and-place tree on the SO-101, ticked live, with sequence and fallback; runs in Unity or in the ROS stack |
| Robot library | The same scene with different robots; the kinematics is read off the chain |
| Path planning | Place, move and reorder target points, choose point-to-point or linear motion, run the path |
| ROS interface | Set waypoints, plan with MoveIt, execute: the SO-101 follows `/joint_states` of a ROS 2 stack live |

Only the station you stand in front of is awake; the others wait.

## Requirements

- **Unity 6000.3.11f1** with the Universal Render Pipeline (the project is
  set up for it). Windows is the tested editor platform.
- An **OpenXR** headset (developed with a Meta Quest 3 over Link), or no
  headset at all: the XR Interaction Simulator lets you walk the ring with
  mouse and keyboard in the editor.
- **Git**, to clone this repository and, optionally, the robot dataset.
- **Docker**, only for the ROS station.

No commercial package and no account is required.

## Quick start

1. Clone and open:

   ```powershell
   git clone https://github.com/florian-reuter-imp/SMART-XR.git
   ```

   Open the folder `SMARTXR-Unity` with Unity 6000.3.11f1. The first import
   takes a while (about 20 minutes on a fresh machine).

2. Import Unity's XR samples. They are not part of this repository because
   Unity publishes them under its own licences. In **Window > Package
   Manager**:
   - *XR Interaction Toolkit* 3.5.1, tab *Samples*: import **Starter
     Assets**, **XR Interaction Simulator** and **Hands Interaction Demo**.
   - *XR Hands* 1.7.3, tab *Samples*: import **HandVisualizer** (the hands
     demo needs it).

   That is all. The XR rig of the showcase
   (`Assets/Resources/showcase/rig.prefab`) ships with the repository and
   is built on *XR Origin Hands (XR Rig)* from these samples; once they are
   imported, it works without further steps. Until then the editor says
   which samples are missing (console and a dialog on opening the project;
   check again with **SMART-XR > Showcase > Check XR samples**), the
   showcase runs with a plain camera at the centre of the ring, and a player
   build stops with the same message. The menu **SMART-XR > Showcase >
   Register rig** is no longer needed; it only recreates the rig file if
   you deleted it or want a different rig.

3. Open the scene
   `Packages/com.github.hka-imp.showcase/Scenes/FeatureShowcase.unity` and
   press Play. The scene is almost empty on purpose: the stations are built
   at runtime. You start in the centre of the ring; walk (or teleport) to a
   station to wake it.

`setup.ps1` in the repository root checks the prerequisites and can fetch
the optional robot dataset (see below).

### Building a player

The menu **SMART-XR > Build** has entries for a Windows player and an
Android (Quest) APK. Both write to `SMARTXR-Unity/Builds/`. In batch mode:

```powershell
Unity.exe -batchmode -quit -projectPath SMARTXR-Unity -buildTarget Win64 -executeMethod SmartXrBuild.Windows -logFile build-win.log
```

## Optional parts

**Robot library.** Two robots ship with the project, a KUKA KR 10 R1100
sixx (six axes) and the SO-101 (five axes), in the package
`com.github.hka-imp.robotmodels`. More robots come from the public
[urdf_files_dataset](https://github.com/Daniella1/urdf_files_dataset) by
Daniella Tola, which you clone and import yourself; nothing of it is
redistributed here. With the project closed in the editor:

```powershell
& '.\SMARTXR-Unity\Assets\SmartXR.RobotImport\Tools~\roboterbibliothek-holen.ps1'
```

The script clones the dataset at a pinned commit and runs the batch import.
Details (in German): [docs/Roboter-holen.md](docs/Roboter-holen.md).

**ROS 2 and MoveIt.** The ROS station talks to a Docker Compose stack in
`SMART-XR-Docker/v4` (ROS 2 Humble, MoveIt, ros2_control, BehaviorTree.CPP).
Build, run, connect Unity or the headset, troubleshoot:
[docs/Docker.md](docs/Docker.md). Its ports bind to localhost by default,
because the Unity endpoint and the container desktop have no authentication
of their own. How the container is built, how to make your own with other
robots or services, and how to point a scene object at it:
[SMART-XR-Docker/README.md](SMART-XR-Docker/README.md).

**Feature modules in your own project.** Each module under
`SMARTXR-Unity/Assets/SmartXR.Module.*` brings code, teaching chapter and
tests, and declares what it needs in `modul.json`. `tools/modul-pruefen.py`
checks that a module is self-contained. Background (in German):
[docs/Module.md](docs/Module.md),
[docs/Modul-Vertraeglichkeit.md](docs/Modul-Vertraeglichkeit.md).

## Repository layout

| Path | Content |
|---|---|
| `SMARTXR-Unity/` | The Unity project |
| `SMARTXR-Unity/Packages/com.github.hka-imp.*` | Six embedded packages: robot kinematics, XR controls, teaching content system (TCS), showcase, robot models, building blocks (activation and shared resources) |
| `SMARTXR-Unity/Assets/SmartXR.Module.*` | Eight feature modules: behaviour trees, compliance, forward kinematics, Jacobian, path planning, ROS bridge, safety zones, workspace |
| `SMARTXR-Unity/Assets/StreamingAssets/TCS/` | Teaching content as JSON chapters, English and German |
| `SMART-XR-Docker/v4/` | ROS 2 stack |
| `docs/` | Documentation |
| `tools/` | Python checks for the repository and the modules, `check-local.ps1` |

## Checks

```powershell
python tools/check-repo.py          # .meta files, file sizes, required files
python tools/check-publication.py   # licence files, no restricted content
python tools/modul-pruefen.py --alle
```

The Unity tests run in the Test Runner (EditMode and PlayMode). Tests that
need the robot dataset are skipped when it is not there.

## Contributing

Run `tools/check-local.ps1` before pushing. The Unity tests run on your
machine, not in GitHub Actions: CI would need a Unity licence stored as a
repository secret, and that question is still open. CI runs only the
repository checks and shows whether a commit was checked locally.

```powershell
git commit -m "..."
powershell -ExecutionPolicy Bypass -File tools/check-local.ps1 -Unity EditMode,PlayMode -Amend
git push
```

The script runs the checks above and the Unity tests in batch mode (close
the project in the editor first), lists every failure by name and adds two
trailers to your last commit, for example
`Checks: repo ok; EditMode 361/361; PlayMode 13/15 (2 skipped); Unity 6000.3.11f1`
and `Checks-Tree: <tree hash>`. It labels only a commit that is not pushed
yet and only when the working tree matches it; without `-Amend` it just
prints the trailers. Expected failures go into `tools/checks-known.txt`.
`tools/check-local.ps1 -InstallHook` adds a pre-push hook that warns when a
commit has not been checked.

## Known limitations

- **Language.** The showcase itself and the course chapters are available
  in English (the chapters also in German). Most documents under `docs/`
  (all except [docs/Docker.md](docs/Docker.md) and
  [docs/Licensing.md](docs/Licensing.md)), the README and changelog files of
  the packages and modules, the messages of `setup.ps1` and many code
  comments are in **German** only.
- **Devices.** Developed and tested with a Meta Quest 3, over Link and as a
  standalone Android build, and with the XR Interaction Simulator. Lesson
  boards are drawn as compositor layers (sharper text) only while a headset
  session runs; in the simulator they are ordinary scene objects.
- **ROS.** The standalone headset build cannot reach the ROS stack yet; use
  the editor or the Windows player on the PC that runs Docker (Quest over
  Link works). One stack serves one user and one ROS feature at a time: the
  ROS interface and the behaviour-tree station share the same arm, and the
  station you stand at owns it. There is no multi-user mode.
- **XR rig.** The rig ships with the project, but it is a variant of a
  Unity sample and stays empty until the XR samples are imported; see
  Quick start, step 2.
- **Robot library.** Only two robots are bundled. The dataset import is a
  long batch job and has been tested on Windows only.
- **Path planning** with the dataset robots depends on how well a model
  maps to a kinematic chain; some models do not.
- **realvirtual.** Two optional adapters for the realvirtual Starter asset
  are included but switched off (they compile only when the symbol
  `SMARTXR_REALVIRTUAL` is set). The beta does not need or test them.

## Related publication

F. Reuter, K. Maass, M. Kipfmüller, F. Bellalouna, "SMART-XR: A Modular VR
Framework for Scalable Robotics Training in Manufacturing," presented at IEEE
MetroXRAINE 2026, Chemnitz, Germany, 21 October 2026. DOI to be added upon
publication.

## Acknowledgment

<img src="eu-emblem.svg" alt="European Union emblem" height="60">

**Co-funded by the European Union.**

SMART-XR was awarded funding through **Open Call 2** of the MASTER project
(*Mixed reality ecosystem for teaching robotics in manufacturing*,
[master-xr.eu](https://master-xr.eu/)). MASTER has received funding from the
European Union's Horizon Europe research and innovation programme under grant
agreement No 101093079.

Views and opinions expressed are however those of the author(s) only and do
not necessarily reflect those of the European Union or the European
Commission. Neither the European Union nor the granting authority can be held
responsible for them.

## Licence

**Code: Apache License 2.0**, see [LICENSE](LICENSE).

**Teaching content: CC BY 4.0**, see [LICENSE-CONTENT](LICENSE-CONTENT). The
JSON course chapters are texts, not software; a Creative Commons licence
states more clearly that lecturers may use, adapt and translate them.

**Third-party components** keep their own licences. [NOTICE](NOTICE) lists
them; [docs/Licensing.md](docs/Licensing.md) explains what is included, what
is not, and why.

The closed-form kinematics follows the OPW parametrisation of Brandstötter,
Angerer and Hofbaur (Austrian Robotics Workshop 2014), using the derivation in
that paper.
