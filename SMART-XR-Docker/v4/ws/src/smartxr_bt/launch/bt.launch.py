"""Startet den Verhaltensbaum-Server.

Absichtlich eigenstaendig: Der Server braucht weder MoveIt noch den
Bahnausfuehrer, um zu laufen. Fehlen sie, scheitern die Bewegungsknoten in
die Zeitueberschreitung -- der Ablauf selbst, die Signale und die Anzeige in
Unity funktionieren trotzdem. Das ist beim Bauen eines Ablaufs nuetzlich.
"""

from launch import LaunchDescription
from launch.actions import DeclareLaunchArgument
from launch.substitutions import LaunchConfiguration
from launch_ros.actions import Node


def generate_launch_description():
    tree_file = DeclareLaunchArgument(
        'tree_file', default_value='',
        description='Baum, der beim Start geladen wird. Leer = auf Unity warten.')
    groot2_port = DeclareLaunchArgument(
        'groot2_port', default_value='1667',
        description='Port, auf dem Groot2 mitlesen kann.')
    tick_rate = DeclareLaunchArgument(
        'tick_rate', default_value='20.0',
        description='Takt des Baums in Hertz.')

    server = Node(
        package='smartxr_bt',
        executable='bt_server',
        name='smartxr_bt_server',
        output='screen',
        parameters=[{
            'tree_file': LaunchConfiguration('tree_file'),
            'groot2_port': LaunchConfiguration('groot2_port'),
            'tick_rate': LaunchConfiguration('tick_rate'),
            'arm_joints': ['1', '2', '3', '4', '5'],
            'motion_timeout': 30.0,
        }],
    )

    return LaunchDescription([tree_file, groot2_port, tick_rate, server])
