cmake_minimum_required(VERSION 3.8)
project(smartxr_bt)

if(CMAKE_COMPILER_IS_GNUCXX OR CMAKE_CXX_COMPILER_ID MATCHES "Clang")
  add_compile_options(-Wall -Wextra -Wpedantic)
endif()

find_package(ament_cmake REQUIRED)
find_package(rclcpp REQUIRED)
find_package(std_msgs REQUIRED)
find_package(sensor_msgs REQUIRED)
find_package(geometry_msgs REQUIRED)
find_package(trajectory_msgs REQUIRED)
find_package(behaviortree_cpp REQUIRED)

add_executable(bt_server src/bt_server.cpp)
target_compile_features(bt_server PUBLIC cxx_std_17)
ament_target_dependencies(bt_server
  rclcpp
  std_msgs
  sensor_msgs
  geometry_msgs
  trajectory_msgs
  behaviortree_cpp
)

install(TARGETS bt_server DESTINATION lib/${PROJECT_NAME})
install(DIRECTORY launch trees DESTINATION share/${PROJECT_NAME})

# Der Selbsttest wird mitgeliefert: Wenn in der Szene nichts passiert,
# beantwortet er die Frage, ob es an der ROS-Seite liegt.
install(PROGRAMS scripts/selbsttest.py DESTINATION lib/${PROJECT_NAME})

ament_package()
