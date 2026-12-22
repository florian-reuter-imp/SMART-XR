from launch import LaunchDescription
from launch_ros.actions import Node
from launch.actions import IncludeLaunchDescription, DeclareLaunchArgument
from launch.launch_description_sources import PythonLaunchDescriptionSource
from launch.conditions import IfCondition, UnlessCondition
from launch.substitutions import LaunchConfiguration, Command
from launch_ros.parameter_descriptions import ParameterValue
from ament_index_python.packages import get_package_share_directory
import os


def generate_launch_description():

    # Arguments
    use_fake_arg = DeclareLaunchArgument(
        "use_fake",
        default_value="true",
        description="Use MoveIt fake controller instead of real ros2_control"
    )

    use_fake = LaunchConfiguration("use_fake")

    # Package paths
    description_pkg = get_package_share_directory('lerobot_description')
    moveit_pkg = get_package_share_directory('lerobot_moveit')

    # URDF
    robot_description_file = os.path.join(
        description_pkg, 'urdf', 'so101.urdf.xacro'
    )

    robot_description = {
        'robot_description': ParameterValue(
            Command(['xacro ', robot_description_file]),
            value_type=str
        )
    }

    # ------------------------------------------------------------
    # Robot State Publisher (always needed)
    # ------------------------------------------------------------
    robot_state_publisher = Node(
        package='robot_state_publisher',
        executable='robot_state_publisher',
        output='screen',
        parameters=[robot_description]
    )

    # ------------------------------------------------------------
    # ros2_control stack (ONLY when use_fake == false)
    # ------------------------------------------------------------
    controller_manager = Node(
        package='controller_manager',
        executable='ros2_control_node',
        parameters=[
            robot_description,
            os.path.join(
                get_package_share_directory('lerobot_controller'),
                'config',
                'so101_controllers.yaml'
            )
        ],
        output='screen',
    )

    joint_state_broadcaster = Node(
        package='controller_manager',
        executable='spawner',
        arguments=['joint_state_broadcaster'],
        output='screen',
    )

    # The controllers are spawned in both cases. The hardware behind them is
    # mock either way (fake_components/GenericSystem in the xacro), and
    # without them nothing offers /arm_controller/follow_joint_trajectory --
    # MoveIt and the trajectory executor would wait for a server that never
    # appears. use_fake stays as the argument that will later switch the
    # hardware interface itself.
    arm_controller = Node(
        package='controller_manager',
        executable='spawner',
        arguments=['arm_controller'],
        output='screen',
    )

    gripper_controller = Node(
        package='controller_manager',
        executable='spawner',
        arguments=['gripper_controller'],
        output='screen',
    )

    # ------------------------------------------------------------
    # MoveIt (fake or real controller selected inside its own launch)
    # ------------------------------------------------------------
    move_group_launch = IncludeLaunchDescription(
        PythonLaunchDescriptionSource(
            os.path.join(moveit_pkg, 'launch', 'so101_moveit.launch.py')
        ),
        launch_arguments={
            "use_fake": use_fake
        }.items()
    )


    # ------------------------------------------------------------
    # Unity → MoveIt planner
    # ------------------------------------------------------------
    unity_planner_launch = IncludeLaunchDescription(
        PythonLaunchDescriptionSource(
            os.path.join(
                get_package_share_directory('unity_planner'),
                'launch',
                'unity_planner.launch.py'
            )
        )
    )

    # ------------------------------------------------------------
    # Trajectory executor (MoveIt → ros2_control or fake controller)
    # ------------------------------------------------------------
    trajectory_executor_launch = IncludeLaunchDescription(
        PythonLaunchDescriptionSource(
            os.path.join(
                get_package_share_directory('so101_trajectory_executor'),
                'launch',
                'trajectory_executor.launch.py'
            )
        )
    )

    # ------------------------------------------------------------
    # Unity TCP endpoint
    # ------------------------------------------------------------
    #
    # WARUM respawn (gemessen am 02.12.)
    # ----------------------------------
    # Verband sich Unity nach einem Abbruch neu und meldete seine Abos
    # wieder an (RosLive-Test VerbindungBrichtAbMittenImLauf), starb der
    # Endpunkt gelegentlich mit "InvalidHandle: cannot use Destroyable"
    # und kam nicht wieder. Der Container blieb noch fuenf Minuten
    # "healthy", und jeder neue Versuch aus Unity wurde abgewiesen. Die
    # Ursache ist in ros_tcp_endpoint/server.py behoben (siehe dessen
    # CHANGELOG); respawn faengt alles Uebrige ab: launch startet den
    # Endpunkt nach einer Sekunde neu, Unity verbindet sich von selbst.
    # ------------------------------------------------------------
    ros_tcp_endpoint_node = Node(
        package='ros_tcp_endpoint',
        executable='default_server_endpoint',
        name='ros_tcp_endpoint',
        output='screen',
        respawn=True,
        respawn_delay=1.0,
        parameters=[{
            'ROS_IP': '0.0.0.0',
            'ROS_TCP_PORT': 10000
        }]
    )

    # ------------------------------------------------------------
    # Verhaltensbaum-Server
    #
    # Nimmt Ablaeufe als XML von Unity entgegen und fuehrt sie mit
    # BehaviorTree.CPP aus. Laeuft hier mit, weil seine Bewegungsknoten
    # dieselben Topics benutzen wie die uebrige Unity-Anbindung.
    # ------------------------------------------------------------
    bt_server = Node(
        package='smartxr_bt',
        executable='bt_server',
        name='smartxr_bt_server',
        output='screen',
        parameters=[{
            'arm_joints': ['1', '2', '3', '4', '5'],
            'tick_rate': 20.0,
            'groot2_port': 1667,
            'motion_timeout': 30.0,
        }]
    )

    # ------------------------------------------------------------
    # Final LaunchDescription
    # ------------------------------------------------------------
    return LaunchDescription([
        use_fake_arg,

        robot_state_publisher,

        # Real robot controllers (disabled when use_fake=true)
        controller_manager,
        joint_state_broadcaster,
        arm_controller,
        gripper_controller,

        # MoveIt (fake or real controller chosen inside its own launch)
        move_group_launch,

        # Unity integration
        unity_planner_launch,
        ros_tcp_endpoint_node,
        trajectory_executor_launch,
        bt_server,
    ])
