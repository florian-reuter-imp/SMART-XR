# SMART-XR ROS 2 stack (Docker)

The image starts from the official ROS image `ros:humble-ros-base-jammy`,
pinned by digest in [`v4/Dockerfile`](v4/Dockerfile).
On top it installs the apt packages listed there: MoveIt, ros2_control with
ros2_controllers, BehaviorTree.CPP, ros_gz, CycloneDDS
(`rmw_cyclonedds_cpp`), the robot and joint state publishers, colcon and a
few command line tools.
Then it builds the packages from [`v4/ws/src`](v4/ws/src) (our own
`smartxr_bt`, `so101_bringup`, `so101_trajectory_executor` and
`unity_planner`, plus the adapted `lerobot_*` packages and Unity's
`ros_tcp_endpoint`), and an optional `gui` stage adds a browser desktop
(XFCE, noVNC) for RViz.

Build, run, connect Unity and troubleshoot: [docs/Docker.md](../docs/Docker.md).

## How the container is built

One service, `sim` in [`v4/compose.yaml`](v4/compose.yaml), starts
`so101_bringup/launch/sim_bringup.launch.py`. That launch file brings up:

| Node | Package | What it does |
|---|---|---|
| `robot_state_publisher` | `robot_state_publisher` | publishes the SO-101 description and TF |
| `ros2_control_node` with `joint_state_broadcaster`, `arm_controller`, `gripper_controller` | `controller_manager` | fake hardware by default (`USE_FAKE=true`), publishes `/joint_states` |
| `move_group` | `lerobot_moveit` | MoveIt planning, `/compute_ik`, `/move_action` |
| `unity_planner` | `unity_planner` | turns waypoints or a joint goal from Unity into one trajectory through all points |
| `so101_trajectory_executor` | `so101_trajectory_executor` | sends a trajectory to the `arm_controller` on request and reports the result |
| `smartxr_bt_server` | `smartxr_bt` | runs behaviour trees (BehaviorTree.CPP) sent from Unity |
| `default_server_endpoint` | `ros_tcp_endpoint` | the Unity endpoint, port 10000 in the container |

Topics between Unity and the container:

| Topic | Type | Direction | Used by |
|---|---|---|---|
| `/joint_states` | `sensor_msgs/JointState` | ROS to Unity | everyone who shows the arm |
| `/unity_waypoints` | `geometry_msgs/PoseArray` | Unity to ROS | ROS interface stand, behaviour tree server |
| `/unity_start_planning` | `std_msgs/Bool` | Unity to ROS | ROS interface stand, behaviour tree server |
| `/unity_joint_goal` | `sensor_msgs/JointState` | Unity to ROS | ROS interface stand, behaviour tree server |
| `/unity_planned_trajectory` | `trajectory_msgs/JointTrajectory` | ROS to Unity | ROS interface stand |
| `/unity_execute_trajectory` | `std_msgs/Bool` | Unity to ROS | ROS interface stand |
| `/smartxr/motion_done` | `std_msgs/Bool` | ROS to Unity | ROS interface stand, behaviour tree server |
| `/smartxr/cancel_motion` | `std_msgs/Bool` | Unity to ROS | handover of the arm, halted tree nodes |
| `/smartxr/bt_tree`, `/smartxr/bt_command` | `std_msgs/String` | Unity to ROS | behaviour tree stand |
| `/smartxr/bt_status` | `std_msgs/String` | ROS to Unity | behaviour tree stand, handover of the arm |
| `/smartxr/signal/<name>` | `std_msgs/Bool` | Unity to ROS | behaviour tree signals |

The behaviour tree server drives the arm through the same planning topics as
the ROS interface stand (`smartxr_bt/src/bt_server.cpp`, the constructor).
That is why Unity lets only one feature at a time drive the arm, see
[One user, one ROS feature at a time](#one-user-one-ros-feature-at-a-time).

## Your own container: other robots, other services

The demo container covers the SO-101. For another robot or another service,
build a second container instead of extending this one. It is the simpler
way: MoveIt, ros2_control and TF can be put into ROS namespaces, but every
launch file has to pass the namespace on, and `/tf` stays global.

1. **Packages.** A `<robot>_description` (URDF and meshes), a
   `<robot>_moveit` (SRDF, kinematics, controllers) and a `<robot>_bringup`
   with a launch file like `so101_bringup/launch/sim_bringup.launch.py`.
   `tools/roboter-nach-ros.py` generates description and MoveIt packages
   from the robot library into `v4/ws/src/generated`.
2. **Services.** Keep `ros_tcp_endpoint` (Unity needs it) and the nodes
   whose topics your scene uses. `smartxr_bt` takes the arm joints as a
   parameter (`arm_joints` in `smartxr_bt/launch/bt.launch.py`).
   `unity_planner` plans for the MoveIt group `arm` and filters the
   SO-101 joints `1` to `5` (`ARM_JOINTS` in `unity_planner_node.py`;
   with other names it keeps all joints). Name the group `arm` in your
   SRDF, or adapt the planner.
3. **Compose.** A second project with its own name and its own host port,
   for example:

```yaml
name: kr10_stack

services:
  sim:
    image: smartxr-ros:humble
    environment:
      ROS_DOMAIN_ID: "43"          # its own ROS graph, apart from the demo
      RMW_IMPLEMENTATION: rmw_cyclonedds_cpp
    command:
      - bash
      - -lc
      - >-
        source /opt/ros/humble/setup.bash &&
        source /ws/install/setup.bash &&
        exec ros2 launch kr10_bringup sim_bringup.launch.py
    ports:
      - "127.0.0.1:10010:10000"    # host port 10010, endpoint port 10000 inside
    stop_signal: SIGINT
```

A different `ROS_DOMAIN_ID` keeps the two ROS graphs apart; with the same
one, both containers would see each other's `/joint_states`.

## Connect it to the right scene object

Every ROS component in Unity has two fields:

- **Connection** (`ROSConnection`): empty means the scene's default
  connection, as before (`127.0.0.1:10000` unless *Robotics > ROS Settings*
  says otherwise). For a second container, add a second GameObject with a
  `ROSConnection` (ROS IP `127.0.0.1`, port `10010`) and drag it into this
  field.
- **Namespace**: a prefix for all topics, for example `/kr10` turns
  `/joint_states` into `/kr10/joint_states`. Empty means none. Use it when
  one container runs several robots under namespaces.

The components with these fields: `RosArticulationStateReceiver`,
`UnityWaypointSender`, `UnityPlanningTrigger`, `UnityExecuteTrigger`,
`UnityTrajectoryReceiver`, `UnityMotionDoneReceiver`, `RobotJointGoalSender`
and the behaviour tree bridge `RosBtBackend`. Behind them sits one
`RosArmService` per connection and namespace (it creates itself on the
connection's GameObject): one subscription per topic, and it decides who may
drive the arm.

So two scene objects that share a connection and a namespace share one arm.
Two objects with different connections (or namespaces) drive two arms and do
not get in each other's way.

## One user, one ROS feature at a time

This is a documented limitation, not a bug:

- **One ROS stack, one user.** The container has no notion of users or
  sessions. A second Unity instance (a second headset, a second PC) that
  connects to the same container sees the arm move but cannot claim it: the
  ownership lives inside each Unity process.
- **One ROS feature at a time per arm.** Unity gives each arm exactly one
  owner (`ResourceArbiter` in the package `com.github.hka-imp.blocks`). In
  the showcase it is the station you stand in front of. When you walk from
  the behaviour tree stand to the ROS interface stand, the tree is stopped
  (`/smartxr/bt_command stop`), a running motion is cancelled
  (`/smartxr/cancel_motion`), and the new station shows "ROS arm ready" only
  after fresh `/smartxr/bt_status` and `/joint_states` arrived. Others show
  "ROS arm in use by X" with a **Take over** button.
- **No multiplayer.** Nothing coordinates two Unity processes, and
  `/smartxr/motion_done` carries no sender: with two owners it could not be
  told whose motion ended.
- **Reconnect.** If the connection drops or the container restarts, Unity
  notices the silence (no message for 2 s), waits for fresh state when the
  connection is back, and the owner sends its state again (the behaviour
  tree stand reloads and restarts its tree; the ROS interface stand drops
  its plan and asks you to plan again).
