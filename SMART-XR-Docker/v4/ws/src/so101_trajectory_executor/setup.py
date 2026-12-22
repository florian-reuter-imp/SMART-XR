from setuptools import setup
from glob import glob

package_name = 'so101_trajectory_executor'

setup(
    name=package_name,
    version='0.0.1',
    packages=[package_name],
    data_files=[
        ('share/ament_index/resource_index/packages',
            ['resource/' + package_name]),
        ('share/' + package_name, ['package.xml']),
        ('share/' + package_name + '/launch', glob('launch/*.launch.py')),
    ],
    install_requires=['setuptools'],
    zip_safe=True,
    maintainer='Florian Reuter',
    maintainer_email='florian.reuter@h-ka.de',
    description='SO101 trajectory executor node (Unity → MoveIt2 → controller)',
    license='Apache-2.0',
    entry_points={
        'console_scripts': [
            # module path: function
            'trajectory_executor = so101_trajectory_executor.trajectory_executor:main',
        ],
    },
)
