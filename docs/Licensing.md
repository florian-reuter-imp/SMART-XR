# Licensing and provenance

What in this repository is licensed how, what comes from third parties,
what is deliberately not included, and how to check it yourself. The short
list of third-party notices is in [NOTICE](../NOTICE); this document
explains the reasoning behind it.

This is not legal advice. Where a question could not be settled from the
sources, it says so.

## Our own work

| What | Licence | Where |
|---|---|---|
| Code: C#, Python, PowerShell, ROS packages written for SMART-XR | **Apache License 2.0** | [LICENSE](../LICENSE) |
| Teaching content: the JSON course chapters | **CC BY 4.0** | [LICENSE-CONTENT](../LICENSE-CONTENT); applies to `SMARTXR-Unity/Assets/StreamingAssets/TCS/**` and `SMARTXR-Unity/Assets/SmartXR.Module.*/tcs/**` |

Copyright holder: Hochschule Karlsruhe - University of Applied Sciences
(HKA), Institute of Materials and Processes (IMP).

Two licences because texts are not software: a lecturer who wants to
translate, shorten or reuse a chapter gets a clearer answer from CC BY 4.0.
Attribution for the content: *SMART-XR, Institute of Materials and
Processes, Karlsruhe University of Applied Sciences (HKA), CC BY 4.0.*

Our code in the embedded packages under
`SMARTXR-Unity/Packages/com.github.hka-imp.*` is under the same Apache-2.0
licence. The kinematics, XR controls and teaching content packages contain
their own `LICENSE.md` so that they can be used on their own; the teaching
content package also states the CC BY 4.0 rule for chapters there. The
robot models package contains third-party geometry, see below.

The closed-form inverse kinematics follows the OPW parametrisation of
M. Brandstötter, A. Angerer and M. Hofbaur (Austrian Robotics Workshop
2014). The implementation is our own and follows the derivation in that
paper.

## Third-party content contained in this repository

### Robot models (`SMARTXR-Unity/Packages/com.github.hka-imp.robotmodels`)

Two robots ship as Unity assets, converted from their ROS descriptions.
The package has its own `NOTICE.md` (in German) with the details; it must
be passed on with the package.

| Model | Source | Licence | What we changed |
|---|---|---|---|
| KUKA KR 10 R1100 sixx | [ros-industrial/kuka_experimental](https://github.com/ros-industrial/kuka_experimental), package `kuka_kr10_support` | Apache-2.0 (repository `LICENSE`); the package manifest says `BSD`. Both are permissive; we name both | STL meshes converted to Unity meshes; prefab with articulation bodies and the joint limits of the source URDF added; STL sources not included |
| SO-101 | Design: [TheRobotStudio/SO-ARM100](https://github.com/TheRobotStudio/SO-ARM100); ROS description: [Pavankv92/lerobot_ws](https://github.com/Pavankv92/lerobot_ws) at commit `49686a8` | Apache-2.0 | URDF imported into Unity, articulation bodies, tool point added; STL sources not included |

**What the check does not establish.** Both upstream repositories carry an
Apache-2.0 licence file and none of their documents excludes meshes or CAD
data from it. No source states where the mesh files originally came from.
Whether the contributors held the rights to geometry that may be derived
from manufacturer CAD data is a question only the manufacturers could
answer. We rely on the explicit licence of long-standing public projects and
say so here, so that anyone can make this call differently.

### ROS 2 stack (`SMART-XR-Docker/v4/ws/src`)

| Package | Source | Licence | Notes |
|---|---|---|---|
| `ros_tcp_endpoint` | [Unity-Technologies/ROS-TCP-Endpoint](https://github.com/Unity-Technologies/ROS-TCP-Endpoint), tag `ROS2v0.7.0` | Apache-2.0 | Unchanged; licence and notices included |
| `lerobot_description`, `lerobot_controller`, `lerobot_moveit` | [Pavankv92/lerobot_ws](https://github.com/Pavankv92/lerobot_ws), commit `49686a8cec605f8744586bb19117ce2a69cef313` | Apache-2.0 | Modified, see below. Contains the SO-101 STL meshes of the upstream package |
| `smartxr_bt`, `so101_bringup`, `so101_trajectory_executor`, `unity_planner` | our own | Apache-2.0 | `unity_planner/test` keeps the OSRF copyright and Apache-2.0 headers of its test templates |

Changes to the `lerobot_*` packages compared with the upstream commit. Each
modified file carries a notice in its first lines (Apache-2.0, section
4(b)), and each package contains the Apache-2.0 licence text:

| File | Change |
|---|---|
| `lerobot_description/urdf/so101.urdf.xacro` | Gazebo include commented out |
| `lerobot_description/urdf/so101_base.xacro` | TCP link added |
| `lerobot_description/urdf/so101_ros2_control.xacro` | Gazebo system replaced by `fake_components/GenericSystem`; state interfaces extended |
| `lerobot_controller/config/so101_controllers.yaml` | controller configuration adapted |
| `lerobot_moveit/config/kinematics.yaml` | `position_only_ik: True` with an explanation |
| `lerobot_moveit/config/moveit.rviz` | fixed frame and view |
| `lerobot_moveit/launch/so101_moveit.launch.py` | launch configuration extended; fake controller and RViz parts commented out |

Added for SMART-XR, not in upstream: `lerobot_description/urdf/so101_unity.urdf`
(generated with xacro from the files above),
`lerobot_moveit/config/moveit_controllers_fake.yaml`,
`lerobot_moveit/config/rviz/so101_default.rviz`.

The Docker image is built from `ros:humble-ros-base-jammy` (pinned by
digest) and installs ROS 2, MoveIt, ros2_control and BehaviorTree.CPP from
the ROS package archive at build time. These keep their own licences and
are not part of this repository; each build writes the resolved package
versions to `/opt/smartxr/ros-packages.txt` inside the image.

### Unity assets in the project

| What | Licence | Notes |
|---|---|---|
| TextMesh Pro essential resources (`SMARTXR-Unity/Assets/TextMesh Pro`) | Unity Companion License (part of Unity's uGUI package) | Imported into every Unity project that uses TextMesh Pro; may be distributed with Unity projects |
| Liberation Sans font (in the same folder) | SIL Open Font License 1.1 | Licence text included next to the font |

## Fetched, not contained

These are referenced by the project but downloaded by Unity, Docker or the
user. They are not redistributed here.

| What | Licence | How it gets there |
|---|---|---|
| Unity packages (URP, Input System, XR Interaction Toolkit, XR Hands, OpenXR, ...) | Unity licences (mostly Unity Companion License) | Unity Package Manager, from `SMARTXR-Unity/Packages/manifest.json` |
| ROS-TCP-Connector, URDF-Importer | Apache-2.0, Unity Technologies | Package Manager, from GitHub (tags `v0.7.0`, `v0.5.2`) |
| XR Interaction Toolkit samples (Starter Assets, XR Interaction Simulator, Hands Interaction Demo) | Unity Companion License | Imported by the user in the Package Manager (see README) |
| XR Hands sample (HandVisualizer) | Unity Package Distribution License | Imported by the user in the Package Manager |
| [urdf_files_dataset](https://github.com/Daniella1/urdf_files_dataset) | MIT (Daniella Tola); the individual robot models carry the licences of their sources | Cloned by `roboterbibliothek-holen.ps1` at commit `81f4cdac42c3a51ba88833180db5bf3697988c87` |
| realvirtual Starter (optional) | proprietary, free on the Unity Asset Store | Not needed. Two adapters compile only with the symbol `SMARTXR_REALVIRTUAL` |

## Deliberately not included

- **The URDF dataset and everything generated from it**: imported prefabs,
  thumbnails, asset bundles, import logs. The dataset README lists many
  original sources for its models; their terms apply, and we do not pass
  the files on. You clone the dataset yourself and the import runs on your
  machine. The paths are in `.gitignore` (`Assets/Robots/`,
  `Assets/SmartXR.Showcase.Robots/`, `Assets/StreamingAssets/roboter/`,
  `RobotImportLogs/`, `RobotLibraryBundles/`).
- **Generated ROS and MoveIt packages** (`tools/roboter-nach-ros.py`, output
  in `SMART-XR-Docker/v4/ws/src/generated/`, ignored). The tool writes the
  licence it finds next to the source into each `package.xml`
  (`NOASSERTION` where none is recognisable), copies the licence texts and
  adds a `NOTICE.md`. Even so, whether those licence files really cover
  meshes from manufacturer CAD is not established, so do not redistribute
  generated packages without checking each robot.
- **Unity's XR samples**, see above.
- **Vendor packages** that may not be redistributed (Asset Store content).

## How to check

From the repository root:

```powershell
python tools/check-publication.py   # licence files present, no restricted paths tracked
python tools/check-repo.py          # .meta files, file sizes, no Asset Store archives
```

`check-publication.py` fails if anything from the robot dataset, generated
bundles or import logs is tracked by git, wherever the Unity project sits.
