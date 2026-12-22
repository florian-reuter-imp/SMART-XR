from setuptools import setup

package_name = 'so101_bringup'

setup(
    name=package_name,
    version='0.0.1',
    packages=[package_name],
    data_files=[
        ('share/ament_index/resource_index/packages',
            ['resource/' + package_name]),
        ('share/' + package_name, ['package.xml']),
        ('share/' + package_name + '/launch', ['launch/sim_bringup.launch.py']),
    ],
    install_requires=['setuptools'],
    zip_safe=True,
    maintainer='Florian Reuter',
    maintainer_email='florian.reuter@h-ka.de',
    description='Bringup launch files for SO-101 robot',
    license='Apache-2.0',
)
