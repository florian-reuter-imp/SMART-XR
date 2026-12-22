#!/usr/bin/env python3
import rclpy
from rclpy.node import Node
from rclpy.action import ActionClient

from geometry_msgs.msg import PoseArray
from sensor_msgs.msg import JointState
from std_msgs.msg import Bool
from trajectory_msgs.msg import JointTrajectory, JointTrajectoryPoint
from builtin_interfaces.msg import Duration

from moveit_msgs.action import MoveGroup
from moveit_msgs.msg import (
    MotionPlanRequest,
    Constraints,
    JointConstraint,
    PositionConstraint,
    OrientationConstraint,
)
from moveit_msgs.srv import GetPositionIK
from shape_msgs.msg import SolidPrimitive


class UnityPlanner(Node):
    def __init__(self):
        super().__init__("unity_planner")

        # Store last waypoints from Unity
        self.waypoints = []

        # Latest joint state, used as the seed for IK. Without it MoveIt
        # complains "Found empty JointState message" and solves from an
        # undefined state.
        self.joint_state = None

        # MoveGroup action client (planning only)
        self.movegroup_client = ActionClient(
            self,
            MoveGroup,
            "/move_action"
        )

        # IK service client
        self.ik_client = self.create_client(GetPositionIK, "/compute_ik")

        # Subscribers
        self.create_subscription(
            PoseArray,
            "/unity_waypoints",
            self.waypoints_cb,
            10,
        )

        self.create_subscription(
            Bool,
            "/unity_start_planning",
            self.start_cb,
            10,
        )

        self.create_subscription(
            JointState,
            "/joint_states",
            self.joint_state_cb,
            10,
        )

        # Unity kann die Gelenkwinkel auch selbst rechnen und direkt
        # schicken. Fuer Arme mit weniger als sechs Gelenken ist das der
        # bessere Weg: Dort laesst sich keine volle Pose vorgeben, und was
        # von der Ausrichtung uebrig bleibt, entscheidet besser die Szene --
        # dort sieht der Mensch, was moeglich ist.
        self.create_subscription(
            JointState,
            "/unity_joint_goal",
            self.joint_goal_cb,
            10,
        )

        # Planning failures are reported to the behaviour tree at once, on
        # the same topic the executor uses for its result. Otherwise a move
        # node would only fail after the server's 30 s timeout.
        self.done_pub = self.create_publisher(Bool, "/smartxr/motion_done", 10)

        # Publisher for planned trajectory (for Unity + executor)
        self.traj_pub = self.create_publisher(
            JointTrajectory,
            "/unity_planned_trajectory",
            10,
        )

        # Every planning request gets a number. A halted behaviour-tree move
        # sends /smartxr/cancel_motion; that makes the request in flight
        # stale, and its trajectory or failure is dropped. Otherwise a late
        # result would land in the NEXT move: a stale trajectory would be
        # executed for it, or a stale failure would fail it.
        self.request_gen = 0

        # Joint goal tolerance and IK collision check as parameters, so they
        # can be tried out with "ros2 param set" without a restart.
        self.declare_parameter("joint_tolerance", self.JOINT_TOLERANCE)
        self.declare_parameter("ik_avoid_collisions", True)
        self.create_subscription(Bool, "/smartxr/cancel_motion", self.cancel_cb, 10)

        self.get_logger().info("UnityPlanner (MoveGroup + IK hints) ready.")

    def _fail(self, text):
        """Log a planning failure and report it on /smartxr/motion_done."""
        self.get_logger().error(text)
        msg = Bool()
        msg.data = False
        self.done_pub.publish(msg)

    def _new_request(self):
        self.request_gen += 1
        return self.request_gen

    def _stale(self, gen):
        if gen != self.request_gen:
            self.get_logger().info("Dropping the result of a cancelled planning request.")
            return True
        return False

    def cancel_cb(self, msg: Bool):
        if msg.data:
            self.request_gen += 1

    def joint_state_cb(self, msg: JointState):
        self.joint_state = msg

    def waypoints_cb(self, msg: PoseArray):
        self.waypoints = msg.poses
        self.get_logger().info(f"Received {len(self.waypoints)} waypoints from Unity.")

    # ------------------------------------------------------------------
    # Waypoints: through ALL of them, in order
    #
    # Finding from the headset: the planner used to plan to the LAST
    # waypoint only. The default path of Unity's ROS station ends where the
    # arm stands after one execution, so executing it again barely moved
    # the arm ("arm bewegt sich nicht"), and the other points were only
    # decoration.
    #
    # Now: IK per waypoint, each seeded with the solution of the previous
    # one (position only, see kinematics.yaml: a five-axis arm cannot hold
    # every orientation). Then one joint-space segment per waypoint, each
    # starting where the previous one ends, all concatenated into ONE
    # JointTrajectory with monotonically increasing time_from_start. The
    # first segment starts at the current state. A single waypoint (the
    # behaviour tree's pose move) is the special case with one segment.

    # Joint goal tolerance per joint in rad. It was 0.01 rad: OMPL samples
    # the goal state anywhere inside that box, and over four joints with
    # lever arms of 0.1 to 0.3 m that is up to about 1 to 2 cm at the tool,
    # the gap seen between TCP and last waypoint after execution.
    JOINT_TOLERANCE = 0.001

    def start_cb(self, msg: Bool):
        if not msg.data:
            return

        if not self.waypoints:
            self._fail("Start requested but no waypoints received.")
            return

        poses = list(self.waypoints)
        gen = self._new_request()
        self.get_logger().info(
            f"Start signal received. Planning through {len(poses)} waypoint(s) in order...")

        # service_is_ready instead of wait_for_service: we are inside a
        # subscription callback, so blocking here blocks the whole node.
        if not self.ik_client.service_is_ready():
            self._fail("IK service /compute_ik not available.")
            return

        # Seed the first IK with where the robot actually is.
        self._ik_waypoint(gen, poses, 0, self.joint_state, [])

    def _state_with(self, names, positions):
        """The latest joint state with the given joints overwritten.

        Used as IK seed and as start state of a segment: a full state, so
        MoveIt does not fill the gripper with a default value.
        """
        js = JointState()
        if self.joint_state is not None:
            js.name = list(self.joint_state.name)
            js.position = list(self.joint_state.position)
        for n, p in zip(names, positions):
            if n in js.name:
                js.position[js.name.index(n)] = p
            else:
                js.name.append(n)
                js.position.append(p)
        return js

    def _ik_waypoint(self, gen, poses, i, seed, solutions):
        ik_req = GetPositionIK.Request()
        ik_req.ik_request.group_name = "arm"
        # Solve for the tool frame, not for the roll servo. "tcp" sits on
        # the roll axis of joint 5 (see so101_base.xacro), so rolling does
        # not move it.
        ik_req.ik_request.ik_link_name = "tcp"
        ik_req.ik_request.pose_stamped.header.frame_id = "base"
        ik_req.ik_request.pose_stamped.pose = poses[i]
        ik_req.ik_request.timeout.sec = 1
        ik_req.ik_request.avoid_collisions = self.get_parameter("ik_avoid_collisions").value
        if seed is not None:
            ik_req.ik_request.robot_state.joint_state = seed

        # Never spin from inside a callback: rclpy.spin_until_future_complete
        # would re-enter the executor that is already running this callback,
        # and the node deadlocks on the first request. Continue in a
        # done-callback instead, the same way the MoveGroup goal below does.
        self.ik_client.call_async(ik_req).add_done_callback(
            lambda f: self._ik_waypoint_done(f, gen, poses, i, solutions))

    def _waypoint_name(self, i, n):
        return f"waypoint {i + 1} of {n} (index {i})"

    def _ik_waypoint_done(self, future, gen, poses, i, solutions):
        if self._stale(gen):
            return
        ik_res = future.result()
        where = self._waypoint_name(i, len(poses))

        if ik_res is None:
            self._fail(f"IK call failed for {where}: no response.")
            return

        if ik_res.error_code.val != 1:
            p = poses[i].position
            self._fail(
                f"IK failed for {where} at ({p.x:.3f}, {p.y:.3f}, {p.z:.3f}) m in 'base': "
                f"unreachable. Error code: {ik_res.error_code.val}")
            return

        ik_joints = ik_res.solution.joint_state
        if not ik_joints.name:
            self._fail(f"IK returned an empty JointState for {where}.")
            return

        # Only the joints of the group go into the goal. The solution
        # carries the whole robot (gripper included), and a goal constraint
        # on the gripper would plan for a joint the arm group cannot move.
        names, positions = self._arm_joints(ik_joints)
        solutions.append((names, positions))
        self.get_logger().info(
            f"IK for {where}: " + ", ".join(f"{n}={q:.3f}" for n, q in zip(names, positions)))

        if i + 1 < len(poses):
            self._ik_waypoint(gen, poses, i + 1, self._state_with(names, positions), solutions)
            return

        self._plan_segment(gen, poses, solutions, 0, None, None)

    # Joints of the group "arm" (lerobot_moveit/config, srdf); "6" is the gripper.
    ARM_JOINTS = ("1", "2", "3", "4", "5")

    def _arm_joints(self, js):
        names, positions = [], []
        for n, p in zip(js.name, js.position):
            if n in self.ARM_JOINTS:
                names.append(n)
                positions.append(p)
        if not names:  # unknown naming: keep everything as before
            return list(js.name), list(js.position)
        return names, positions

    def _plan_segment(self, gen, poses, solutions, k, start, combined):
        """Plans segment k: from the end of segment k-1 (or the current
        state) to the IK solution of waypoint k."""
        names, positions = solutions[k]
        req = self._joint_request(names, positions, poses[k])
        if start is not None:
            req.start_state.joint_state = self._state_with(start[0], start[1])
            req.start_state.is_diff = False
        where = self._waypoint_name(k, len(poses))
        self._send(req, gen,
                   lambda traj: self._segment_done(traj, gen, poses, solutions, k, combined),
                   f"Planning the segment to {where} failed")

    def _segment_done(self, traj, gen, poses, solutions, k, combined):
        combined = self._append(combined, traj)
        last = combined.points[-1]
        end = (list(combined.joint_names), list(last.positions))
        if k + 1 < len(solutions):
            self._plan_segment(gen, poses, solutions, k + 1, end, combined)
            return

        # How far the end of the trajectory is from the IK solution of the
        # last waypoint, per joint. Kept in the log: it is the joint part of
        # the gap between TCP and last waypoint after execution.
        names, positions = solutions[-1]
        gaps = [abs(end[1][end[0].index(n)] - q) for n, q in zip(names, positions) if n in end[0]]
        self.get_logger().info(
            f"Trajectory through {len(poses)} waypoint(s): {len(combined.points)} points, "
            f"{self._seconds(last.time_from_start):.2f} s; end vs. IK of the last waypoint "
            f"max {max(gaps) if gaps else 0.0:.4f} rad.")
        self._publish(combined)

    @staticmethod
    def _seconds(d):
        return d.sec + d.nanosec * 1e-9

    @staticmethod
    def _duration(t):
        sec = int(t)
        nanosec = int(round((t - sec) * 1e9))
        if nanosec >= 1000000000:
            sec += 1
            nanosec -= 1000000000
        d = Duration()
        d.sec = sec
        d.nanosec = nanosec
        return d

    def _append(self, combined, traj):
        """Appends a segment. Its first point equals the end of the previous
        segment and is dropped; its times are shifted to follow on."""
        if combined is None:
            combined = JointTrajectory()
            combined.header = traj.header
            combined.joint_names = list(traj.joint_names)
            offset = 0.0
            points = list(traj.points)
        else:
            offset = self._seconds(combined.points[-1].time_from_start)
            points = list(traj.points)[1:]

        order = [traj.joint_names.index(n) for n in combined.joint_names]
        last_t = self._seconds(combined.points[-1].time_from_start) if combined.points else -1.0
        for p in points:
            q = JointTrajectoryPoint()
            q.positions = [p.positions[j] for j in order]
            if len(p.velocities) == len(traj.joint_names):
                q.velocities = [p.velocities[j] for j in order]
            if len(p.accelerations) == len(traj.joint_names):
                q.accelerations = [p.accelerations[j] for j in order]
            t = offset + self._seconds(p.time_from_start)
            if t <= last_t:  # strictly increasing, or the controller rejects it
                t = last_t + 0.001
            q.time_from_start = self._duration(t)
            last_t = t
            combined.points.append(q)
        return combined

    def joint_goal_cb(self, msg: JointState):
        """Gelenkwinkel aus Unity: planen, nicht nochmal rueckwaerts rechnen."""
        if not msg.name or len(msg.name) != len(msg.position):
            self._fail("Joint goal from Unity is empty or inconsistent.")
            return

        self.get_logger().info(
            f"Joint goal from Unity with {len(msg.name)} joints. Planning without IK.")
        gen = self._new_request()
        self._send(self._joint_request(msg.name, msg.position, None), gen,
                   self._publish, "MoveGroup planning failed for the joint goal")

    def _joint_request(self, names, positions, goal_pose):
        """Planungsanfrage zu einer Gelenkstellung.

        Kommt eine Zielpose mit, wird zusaetzlich ein weiter Kasten um sie
        gelegt -- als Plausibilitaetspruefung. Beim Gelenkziel aus Unity
        entfaellt das: Dort ist die Stellung die Vorgabe, nicht die Pose.
        """
        req = MotionPlanRequest()
        req.group_name = "arm"
        req.allowed_planning_time = 5.0

        goal = Constraints()

        # Joint-space goal
        for name, pos in zip(names, positions):
            jc = JointConstraint()
            jc.joint_name = name
            jc.position = pos
            tol = self.get_parameter("joint_tolerance").value
            jc.tolerance_above = tol
            jc.tolerance_below = tol
            jc.weight = 1.0
            goal.joint_constraints.append(jc)

        # Optional: loose position box around the target pose (for sanity / robustness)
        if goal_pose is not None:
            goal = self._add_pose_hints(goal, goal_pose)

        req.goal_constraints = [goal]
        return req

    def _add_pose_hints(self, goal, goal_pose):
        pos_c = PositionConstraint()
        pos_c.header.frame_id = "base"
        pos_c.link_name = "tcp"  # same link the IK solved for

        box = SolidPrimitive()
        box.type = SolidPrimitive.BOX
        box.dimensions = [0.10, 0.10, 0.10]  # 10 cm cube
        pos_c.constraint_region.primitives.append(box)
        pos_c.constraint_region.primitive_poses.append(goal_pose)
        pos_c.weight = 1.0

        goal.position_constraints.append(pos_c)

        # Optional: very loose orientation constraint (basically unconstrained)
        ori = OrientationConstraint()
        ori.header.frame_id = "base"
        ori.link_name = "tcp"  # same link the IK solved for
        ori.orientation = goal_pose.orientation
        ori.absolute_x_axis_tolerance = 3.14
        ori.absolute_y_axis_tolerance = 3.14
        ori.absolute_z_axis_tolerance = 3.14
        ori.weight = 0.1  # low weight, joint goal dominates

        goal.orientation_constraints.append(ori)
        return goal

    def _send(self, req, gen, on_success, what):
        """Sends a plan-only request. on_success gets the JointTrajectory;
        a failure is reported with 'what' in front."""
        goal_msg = MoveGroup.Goal()
        goal_msg.request = req
        # Plan only. Without this flag MoveGroup plans AND executes (seen in
        # the log as 'Combined planning and execution request'): the arm
        # moved before Unity pressed Execute, and the executor then replayed
        # the same trajectory a second time. Execution belongs to
        # so101_trajectory_executor, on request from Unity or the tree.
        goal_msg.planning_options.plan_only = True

        if not self.movegroup_client.wait_for_server(timeout_sec=5.0):
            self._fail("MoveGroup action server not available.")
            return

        future = self.movegroup_client.send_goal_async(goal_msg)
        future.add_done_callback(lambda f: self._goal_response_cb(f, gen, on_success, what))

    def _goal_response_cb(self, future, gen, on_success, what):
        goal_handle = future.result()
        if self._stale(gen):
            if goal_handle is not None and goal_handle.accepted:
                goal_handle.cancel_goal_async()
            return
        if goal_handle is None or not goal_handle.accepted:
            self._fail(f"{what}: MoveGroup goal rejected.")
            return

        result_future = goal_handle.get_result_async()
        result_future.add_done_callback(lambda f: self._result_cb(f, gen, on_success, what))

    def _result_cb(self, future, gen, on_success, what):
        if self._stale(gen):
            return
        result = future.result().result

        if result is None:
            self._fail(f"{what}: MoveGroup returned no result.")
            return

        # 1 = SUCCESS in moveit_msgs/MoveItErrorCodes.
        if result.error_code.val != 1:
            self._fail(f"{what}: error code {result.error_code.val}.")
            return

        traj = result.planned_trajectory.joint_trajectory

        if not traj.points:
            self._fail(f"{what}: MoveGroup returned an empty trajectory.")
            return

        on_success(traj)

    def _publish(self, traj):
        self.traj_pub.publish(traj)
        self.get_logger().info(
            f"Published trajectory with {len(traj.points)} points to /unity_planned_trajectory."
        )


def main(args=None):
    rclpy.init(args=args)
    node = UnityPlanner()
    rclpy.spin(node)
    node.destroy_node()
    rclpy.shutdown()


if __name__ == "__main__":
    main()
