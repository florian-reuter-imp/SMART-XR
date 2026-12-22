#!/bin/bash
# run_rviz.sh
# Start the ROS stack plus RViz and open the browser desktop (noVNC).

cd "$(dirname "$0")" || exit 1

docker compose --profile gui up -d || exit $?

URL="http://localhost:6080/vnc.html"
if command -v xdg-open >/dev/null; then
    xdg-open "$URL"
elif command -v open >/dev/null; then
    open "$URL"
else
    echo "Open your browser at $URL"
fi

echo "RViz should now be visible in your browser (noVNC)."
echo "To stop everything, run: docker compose --profile \"*\" down"
