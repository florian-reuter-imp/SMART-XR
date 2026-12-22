from launch import LaunchDescription
from launch_ros.actions import Node


def generate_launch_description():
    return LaunchDescription([
        Node(
            package='unity_planner',
            executable='unity_planner_node',
            name='unity_planner',
            output='screen'
        )
    ])
