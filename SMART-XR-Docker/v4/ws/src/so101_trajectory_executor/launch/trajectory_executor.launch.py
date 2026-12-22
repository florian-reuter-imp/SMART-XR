from launch import LaunchDescription
from launch_ros.actions import Node

def generate_launch_description():
    return LaunchDescription([
        Node(
            package='so101_trajectory_executor',
            executable='trajectory_executor',
            output='screen'
        )
    ])
