from setuptools import setup

package_name = 'unity_planner'

setup(
    name=package_name,
    version='0.0.1',
    packages=[package_name],
    data_files=[
        ('share/ament_index/resource_index/packages',
         ['resource/' + package_name]),
        ('share/' + package_name, ['package.xml']),
        ('share/' + package_name + '/launch', ['launch/unity_planner.launch.py']),
    ],
    install_requires=['setuptools'],
    zip_safe=True,
    maintainer='Florian Reuter',
    maintainer_email='florian.reuter@h-ka.de',
    description='Unity -> MoveIt planner node for SO-101 simulation.',
    license='Apache-2.0',
    tests_require=['pytest'],
    entry_points={
        'console_scripts': [
            'unity_planner_node = unity_planner.unity_planner_node:main',
        ],
    },
)
