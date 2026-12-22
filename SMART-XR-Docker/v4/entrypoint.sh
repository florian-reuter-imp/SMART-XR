#!/bin/bash
set -e

# ----------------------------------------------------------------------
# Force ROS Humble globally
# ----------------------------------------------------------------------
export ROS_DISTRO="${ROS_DISTRO:-humble}"
export ROS_VERSION=2

# ----------------------------------------------------------------------
# Source ROS 2
# ----------------------------------------------------------------------
if [ -f "/opt/ros/${ROS_DISTRO}/setup.bash" ]; then
  source "/opt/ros/${ROS_DISTRO}/setup.bash"
else
  echo "[entrypoint] Warning: /opt/ros/${ROS_DISTRO}/setup.bash not found"
fi

# ----------------------------------------------------------------------
# Source workspace overlay if it exists
# ----------------------------------------------------------------------
if [ -f /ws/install/setup.bash ]; then
  echo "[entrypoint] Sourcing /ws/install/setup.bash"
  source /ws/install/setup.bash
fi

# ----------------------------------------------------------------------
# Start desktop (VNC + noVNC + XFCE) unless explicitly disabled
# ----------------------------------------------------------------------
if [ -z "$NO_GUI" ] && ! command -v vncserver >/dev/null 2>&1; then
    # Das headless Abbild (Stufe runtime) hat keinen Desktop. Statt am
    # fehlenden vncserver zu scheitern, ohne GUI weitermachen.
    echo "[entrypoint] NO_GUI is empty, but this image has no desktop (use the gui image)"
    NO_GUI=1
fi

if [ -z "$NO_GUI" ]; then
    echo "[entrypoint] GUI enabled — starting VNC + noVNC + XFCE"

    # Anmeldung am VNC-Server.
    #
    # Vorher stand hier ein festes Passwort "1234" -- zusammen mit
    # -SecurityTypes None war das Theater: Das Passwort wurde nie geprueft.
    # Jetzt ist es ehrlich. Ohne VNC_PASSWORD bleibt es offen, aber nur auf
    # der lokalen Schleife (compose.yaml bindet auf 127.0.0.1), und es steht
    # im Protokoll, dass es so ist.
    mkdir -p ~/.vnc
    if [ -n "$VNC_PASSWORD" ]; then
        echo "$VNC_PASSWORD" | vncpasswd -f > ~/.vnc/passwd
        chmod 600 ~/.vnc/passwd
        VNC_SECURITY="VncAuth"
        echo "[entrypoint] VNC mit Passwort (VNC_PASSWORD ist gesetzt)"
    else
        VNC_SECURITY="None"
        echo "[entrypoint] VNC OHNE Anmeldung. Das ist in Ordnung, solange der"
        echo "[entrypoint] Port nur auf 127.0.0.1 liegt -- so macht es die"
        echo "[entrypoint] mitgelieferte compose.yaml. Fuer Zugriff aus dem"
        echo "[entrypoint] Netz VNC_PASSWORD setzen."
    fi

    echo "[entrypoint] Starting VNC server on :1"
    vncserver :1 \
      -geometry 1920x1080 \
      -depth 24 \
      -localhost yes \
      -SecurityTypes "$VNC_SECURITY" \
      --I-KNOW-THIS-IS-INSECURE

    echo "[entrypoint] Starting noVNC on :6080"
    websockify -D --web=/usr/share/novnc/ 6080 localhost:5901 &

    export DISPLAY=:1
    echo "[entrypoint] Starting XFCE4 desktop"
    startxfce4 &
else
    echo "[entrypoint] NO_GUI=1 — skipping VNC/noVNC/XFCE"
fi

# ----------------------------------------------------------------------
# Execute the command passed by docker-compose
# ----------------------------------------------------------------------
echo "[entrypoint] Executing: $@"
exec "$@"
