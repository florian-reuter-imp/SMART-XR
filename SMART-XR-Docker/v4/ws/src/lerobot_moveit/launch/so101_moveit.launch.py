# Modified for SMART-XR by Hochschule Karlsruhe (HKA), IMP, 2026: Launch configuration extended; fake controller and RViz parts commented out. Original: github.com/Pavankv92/lerobot_ws, commit 49686a8, Apache License 2.0.
import os
from ament_index_python.packages import get_package_share_directory

from launch import LaunchDescription
from launch.actions import DeclareLaunchArgument
from launch.substitutions import LaunchConfiguration

from launch.conditions import IfCondition, UnlessCondition
from launch_ros.actions import Node
from moveit_configs_utils import MoveItConfigsBuilder


def generate_launch_description():
    # Runtime launch arguments
    is_sim_arg = DeclareLaunchArgument(
        name="is_sim",
        default_value="True"
    )

    use_fake_arg = DeclareLaunchArgument(
        name="use_fake",
        default_value="true",
        description="Use MoveIt fake controller instead of real controller"
    )

    # Get argument values
    is_sim = LaunchConfiguration("is_sim")
    use_fake = LaunchConfiguration("use_fake")

    # URDF
    lerobot_description_dir = get_package_share_directory("lerobot_description")
    so101_urdf_path = os.path.join(
        lerobot_description_dir,
        "urdf",
        "so101.urdf.xacro"
    )

    # # MoveIt configs with FAKE controller
    # moveit_config_fake = (
    #     MoveItConfigsBuilder("so101", package_name="lerobot_moveit")
    #     .robot_description(file_path=so101_urdf_path)
    #     .robot_description_semantic(file_path="config/so101.srdf")
    #     .trajectory_execution(file_path="config/moveit_controllers_fake.yaml")
    #     .to_moveit_configs()
    # )

    # MoveIt configs with REAL controller
    moveit_config_real = (
        MoveItConfigsBuilder("so101", package_name="lerobot_moveit")
        .robot_description(file_path=so101_urdf_path)
        .robot_description_semantic(file_path="config/so101.srdf")
        .trajectory_execution(file_path="config/moveit_controllers.yaml")
        .to_moveit_configs()
    )

    # # MoveIt core - FAKE controller
    # move_group_node_fake = Node(
    #     package="moveit_ros_move_group",
    #     executable="move_group",
    #     name="move_group",
    #     output="screen",
    #     parameters=[
    #         moveit_config_fake.to_dict(),
    #         {"use_sim_time": is_sim},
    #         {"publish_robot_description_semantic": True},
    #     ],
    #     arguments=["--ros-args", "--log-level", "info"],
    #     condition=IfCondition(use_fake),
    # )

    # MoveIt core - REAL controller
    move_group_node_real = Node(
        package="moveit_ros_move_group",
        executable="move_group",
        name="move_group",
        output="screen",
        parameters=[
            moveit_config_real.to_dict(),
            {"use_sim_time": is_sim},
            {"publish_robot_description_semantic": True},
        ],
        arguments=["--ros-args", "--log-level", "info"],
    )

    # Optional RViz (kept commented as in your original)
    # rviz_config_path = os.path.join(
    #     get_package_share_directory("lerobot_moveit"),
    #     "config",
    #     "moveit.rviz"
    # )
    #
    # rviz_node = Node(
    #     package="rviz2",
    #     executable="rviz2",
    #     name="rviz2",
    #     output="screen",
    #     arguments=["-d", rviz_config_path],
    #     parameters=[
    #         moveit_config_fake.robot_description,
    #         moveit_config_fake.robot_description_semantic,
    #         moveit_config_fake.robot_description_kinematics,
    #         moveit_config_fake.joint_limits,
    #     ],
    # )

    return LaunchDescription([
        is_sim_arg,
        use_fake_arg,
        # move_group_node_fake,
        move_group_node_real,
        # rviz_node,
    ])
