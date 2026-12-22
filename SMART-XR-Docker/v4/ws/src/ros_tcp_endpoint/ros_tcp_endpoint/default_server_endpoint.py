#!/usr/bin/env python
#  Modified for SMART-XR by Hochschule Karlsruhe (HKA), IMP, 2026: no second rclpy.shutdown after a SIGINT shutdown. Original: github.com/Unity-Technologies/ROS-TCP-Endpoint, v0.7.0, Apache License 2.0.

import rclpy

from ros_tcp_endpoint import TcpServer


def main(args=None):
    rclpy.init(args=args)
    tcp_server = TcpServer("UnityEndpoint")

    tcp_server.start()

    tcp_server.setup_executor()

    tcp_server.destroy_nodes()
    if rclpy.ok():
        rclpy.shutdown()


if __name__ == "__main__":
    main()
