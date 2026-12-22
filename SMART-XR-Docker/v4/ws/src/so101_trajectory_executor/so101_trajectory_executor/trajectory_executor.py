import rclpy
from rclpy.node import Node
from std_msgs.msg import Bool
from trajectory_msgs.msg import JointTrajectory
from control_msgs.action import FollowJointTrajectory
from rclpy.action import ActionClient


class TrajectoryExecutor(Node):
    """Takes the trajectory planned for Unity and hands it to the controller.

    Two things used to be wrong here: the action name did not match any
    controller (the one configured in so101_controllers.yaml is
    'arm_controller'), and waiting for the server had no timeout, so the
    first trajectory blocked the node forever.
    """

    # Controller name from lerobot_controller/config/so101_controllers.yaml.
    ACTION = '/arm_controller/follow_joint_trajectory'

    def __init__(self):
        super().__init__('so101_trajectory_executor')

        self.trajectory = None
        self.execution_in_progress = False

        # Every goal gets a number. A result, rejection or failure is only
        # reported if it belongs to the newest goal and that goal was not
        # cancelled. Without this a cancelled move would report failure
        # late, into the next move of the behaviour tree, and fail it.
        self.generation = 0
        self.goal_handle = None

        # Action client for ros2_control trajectory execution
        self.trajectory_client = ActionClient(self, FollowJointTrajectory, self.ACTION)

        # Subscribe to the trajectory planned by MoveIt
        self.sub = self.create_subscription(
            JointTrajectory,
            '/unity_planned_trajectory',
            self.trajectory_callback,
            10
        )

        # Unity's execute button. Without this nobody listened to the topic.
        self.execute_sub = self.create_subscription(
            Bool,
            '/unity_execute_trajectory',
            self.execute_callback,
            10
        )

        # Bahnen aus dem Verhaltensbaum: sofort ausfuehren. bt_server reicht
        # hierher genau die Bahn weiter, die fuer einen wartenden
        # Bewegungsknoten geplant wurde. Der Weg von Hand (zwischenspeichern,
        # dann /unity_execute_trajectory) bleibt daneben unveraendert.
        self.bt_sub = self.create_subscription(
            JointTrajectory,
            '/smartxr/execute_trajectory',
            self.bt_trajectory_callback,
            10
        )

        # Abbruch aus dem Verhaltensbaum: ein Bewegungsknoten wurde angehalten
        # (Stopp, reaktiver Elternknoten, Reset). Der laufende Auftrag am
        # Regler wird abgebrochen; der joint_trajectory_controller haelt dann
        # die aktuelle Stellung. Gemeldet wird dafuer nichts: Der Knoten, der
        # die Quittung erwartete, laeuft nicht mehr.
        self.cancel_sub = self.create_subscription(
            Bool,
            '/smartxr/cancel_motion',
            self.cancel_callback,
            10
        )

        # Quittung fuer den Verhaltensbaum. Ohne sie wuesste ein
        # Bewegungsknoten nicht, wann er fertig ist, und muesste blind
        # warten. Der Wert sagt zusaetzlich, ob es geklappt hat -- damit
        # scheitert ein Ablauf sofort statt erst in der Zeitueberschreitung.
        self.done_pub = self.create_publisher(Bool, '/smartxr/motion_done', 10)

        self.get_logger().info(
            f'TrajectoryExecutor ready. Trajectories on /unity_planned_trajectory '
            f'go to {self.ACTION}; /unity_execute_trajectory replays the last one. '
            f'Completion is reported on /smartxr/motion_done.')

    def trajectory_callback(self, traj: JointTrajectory):
        if not traj.points:
            self.get_logger().warn('Received empty trajectory.')
            return

        self.trajectory = traj
        self.get_logger().info(
            f"Received trajectory with {len(traj.points)} points. "
            "Cached; waiting for /unity_execute_trajectory."
        )

    def bt_trajectory_callback(self, traj: JointTrajectory):
        if not traj.points:
            self.get_logger().warn('Behaviour tree sent an empty trajectory.')
            self.report(False)
            return
        if self.execution_in_progress:
            # The tree only starts a move when the previous one ended or was
            # halted, so a running goal here is a leftover: replace it. The
            # controller preempts the old goal anyway; its result is dropped.
            self.get_logger().warn('Behaviour tree trajectory while another one runs; replacing it.')
            self.cancel_current(report=False)
        self.get_logger().info(
            f'Executing trajectory with {len(traj.points)} points for the behaviour tree.')
        self.execution_in_progress = True
        self.send(traj)

    def cancel_callback(self, msg: Bool):
        if not msg.data:
            return
        if not self.execution_in_progress:
            self.get_logger().info('Cancel requested, but no trajectory is running.')
            return
        self.get_logger().info('Cancel requested by the behaviour tree; stopping the arm.')
        self.cancel_current(report=False)

    def cancel_current(self, report: bool):
        """Cancel the running goal. Its result will not be reported."""
        self.generation += 1          # results of the old goal are now stale
        self.execution_in_progress = False
        handle = self.goal_handle
        self.goal_handle = None
        if handle is not None:
            handle.cancel_goal_async()
        if report:
            self.report(False)

    def execute_callback(self, msg: Bool):
        if not msg.data:
            return

        if self.trajectory is None:
            self.get_logger().warn('Execute requested, but no trajectory has been planned yet.')
            return

        if self.execution_in_progress:
            self.get_logger().warn('Execution requested while a trajectory is already running.')
            return

        self.get_logger().info('Execute requested from Unity. Replaying the last trajectory.')
        self.execution_in_progress = True
        self.send(self.trajectory)

    def send(self, traj: JointTrajectory):
        self.generation += 1
        gen = self.generation
        # With a timeout: a missing controller must be reported, not waited
        # for. Blocking here would deafen the node for good.
        if not self.trajectory_client.wait_for_server(timeout_sec=2.0):
            self.get_logger().error(
                f'No action server on {self.ACTION}. Is the controller spawned? '
                'Check with: ros2 control list_controllers')
            self.execution_in_progress = False
            self.report(False)
            return

        goal_msg = FollowJointTrajectory.Goal()
        goal_msg.trajectory = traj

        self.trajectory_client.send_goal_async(goal_msg).add_done_callback(
            lambda f: self.goal_response(f, gen))

    def goal_response(self, future, gen):
        handle = future.result()
        if gen != self.generation:
            # Cancelled or replaced while the goal was on its way.
            if handle is not None and handle.accepted:
                handle.cancel_goal_async()
            return
        if handle is None or not handle.accepted:
            self.get_logger().warn('Controller rejected the trajectory.')
            self.execution_in_progress = False
            self.report(False)
            return

        self.goal_handle = handle
        self.get_logger().info('Trajectory accepted by the controller.')
        handle.get_result_async().add_done_callback(lambda f: self.result_cb(f, gen))

    def result_cb(self, future, gen):
        result = future.result()
        code = getattr(getattr(result, 'result', None), 'error_code', None)
        status = getattr(result, 'status', None)
        if gen != self.generation:
            self.get_logger().info(
                f'Cancelled trajectory ended (status={status}, error_code={code}); not reported.')
            return
        self.get_logger().info(f'Trajectory finished, error_code={code}.')
        self.execution_in_progress = False
        self.goal_handle = None
        self.report(code == 0)

    def report(self, ok: bool):
        """Meldet dem Verhaltensbaum, dass die Bewegung beendet ist."""
        msg = Bool()
        msg.data = bool(ok)
        self.done_pub.publish(msg)


def main(args=None):
    rclpy.init(args=args)
    node = TrajectoryExecutor()
    rclpy.spin(node)
    node.destroy_node()
    rclpy.shutdown()
