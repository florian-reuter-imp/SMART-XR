# syntax=docker/dockerfile:1
#
# SMART-XR ROS 2 stack: SO-101 description, MoveIt, ros2_control,
# BehaviorTree.CPP and the Unity ROS-TCP-Endpoint. Usage: docs/Docker.md.
#
# Stages
#   deps     ROS and system packages only, no workspace.
#   runtime  deps + ws/src built into /ws/install. Headless. Used by `sim`.
#   gui      runtime + XFCE/VNC/noVNC desktop for RViz. Used by `test_gui`.
#
# The ROS distribution is set in one place: ROS_DISTRO (compose passes it
# from .env, default humble). Humble ends in May 2027; the move to Jazzy is
# meant to be a variable, not a search. See docs/ROS-Stapel.md.

ARG ROS_DISTRO=humble

# Base image pinned by tag AND digest (multi-arch index, amd64 + arm64).
# The digest makes the build reproducible; the tag says what it is.
# When changing ROS_DISTRO, change this too (compose: ROS_BASE_IMAGE).
# How to refresh the digest: docs/Docker.md, "Updating the pins".
ARG BASE_IMAGE=ros:humble-ros-base-jammy@sha256:d9f14e84747bea639a65e00cf871d2c68ae55385d2acf6239614de0cadb41dcc

# ---------------------------------------------------------------------
# deps
# ---------------------------------------------------------------------
FROM ${BASE_IMAGE} AS deps

# Re-declare after FROM, otherwise the argument is not visible here.
ARG ROS_DISTRO
ARG BASE_IMAGE

LABEL org.opencontainers.image.title="SMART-XR ROS 2 stack" \
      org.opencontainers.image.description="SO-101 with MoveIt, ros2_control, BehaviorTree.CPP and the Unity ROS-TCP-Endpoint for SMART-XR" \
      org.opencontainers.image.source="https://github.com/florian-reuter-imp/SMART-XR" \
      org.opencontainers.image.vendor="SMART-XR" \
      org.opencontainers.image.licenses="Apache-2.0 AND MIT" \
      org.opencontainers.image.base.name="${BASE_IMAGE}"

ENV DEBIAN_FRONTEND=noninteractive \
    ROS_DISTRO=${ROS_DISTRO}

SHELL ["/bin/bash", "-o", "pipefail", "-c"]

# Fail early and clearly if BASE_IMAGE and ROS_DISTRO do not match.
RUN test -f "/opt/ros/${ROS_DISTRO}/setup.bash" \
    || { echo "BASE_IMAGE (${BASE_IMAGE}) does not contain ROS ${ROS_DISTRO}" >&2; exit 1; }

# ROS packages come from packages.ros.org, which keeps only the newest
# build of each package. Pinning apt versions here would break the build
# within weeks; instead the resolved versions are recorded in
# /opt/smartxr/ros-packages.txt (see the runtime stage).
RUN apt-get update && apt-get install -y \
      python3-pip python3-colcon-common-extensions git \
      ros-${ROS_DISTRO}-moveit \
      ros-${ROS_DISTRO}-joint-state-publisher ros-${ROS_DISTRO}-joint-state-publisher-gui \
      ros-${ROS_DISTRO}-robot-state-publisher \
      ros-${ROS_DISTRO}-ros2-control ros-${ROS_DISTRO}-ros2-controllers \
      ros-${ROS_DISTRO}-rmw-cyclonedds-cpp \
      ros-${ROS_DISTRO}-behaviortree-cpp \
      ros-${ROS_DISTRO}-ros-gz ros-${ROS_DISTRO}-ros-gz-sim \
      wget curl procps \
    && rm -rf /var/lib/apt/lists/*

WORKDIR /ws

COPY entrypoint.sh /entrypoint.sh
# Strip CR in case the file was checked out with CRLF on Windows; a CR in
# the shebang line makes the container fail with "no such file".
RUN sed -i 's/\r$//' /entrypoint.sh && chmod +x /entrypoint.sh

# Headless by default. The gui stage clears this.
ENV NO_GUI=1

ENTRYPOINT ["/entrypoint.sh"]
CMD ["bash"]

# ---------------------------------------------------------------------
# runtime: the workspace is part of the image
# ---------------------------------------------------------------------
FROM deps AS runtime

COPY ws/src /ws/src

# Same CR guard for scripts that are executed through their shebang.
RUN find /ws/src -type f \( -name '*.py' -o -name '*.sh' \) -exec sed -i 's/\r$//' {} +

# rosdep without -r: an unresolved key fails the build instead of being
# skipped silently.
RUN apt-get update \
    && rosdep update --rosdistro "${ROS_DISTRO}" \
    && rosdep install --from-paths src --ignore-src -y --rosdistro "${ROS_DISTRO}" \
    && rm -rf /var/lib/apt/lists/*

RUN source "/opt/ros/${ROS_DISTRO}/setup.bash" \
    && colcon build --event-handlers console_cohesion+ \
    && rm -rf /ws/build /ws/log

# Record what was actually installed, for bug reports and rebuilds.
RUN mkdir -p /opt/smartxr \
    && echo "base_image=${BASE_IMAGE}" > /opt/smartxr/build-info.txt \
    && echo "ros_distro=${ROS_DISTRO}" >> /opt/smartxr/build-info.txt \
    && echo "built=$(date -u +%Y-%m-%dT%H:%M:%SZ)" >> /opt/smartxr/build-info.txt \
    && dpkg-query -W -f='${Package}=${Version}\n' 'ros-*' > /opt/smartxr/ros-packages.txt

# 10000: Unity ROS-TCP-Endpoint. 1667: Groot2 monitor of a running tree.
EXPOSE 10000 1667

# ---------------------------------------------------------------------
# gui: desktop in the browser for RViz
# ---------------------------------------------------------------------
FROM runtime AS gui

RUN apt-get update && apt-get install -y \
      xfce4 xfce4-terminal \
      tigervnc-standalone-server \
      novnc websockify \
    && rm -rf /var/lib/apt/lists/*

ENV NO_GUI=

# 6080: noVNC in the browser. VNC itself (5901) listens only inside the
# container and is reached through noVNC.
EXPOSE 6080
