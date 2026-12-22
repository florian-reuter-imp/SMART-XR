# run_rviz.ps1
# Start the ROS stack plus RViz and open the browser desktop (noVNC).
Set-Location -Path $PSScriptRoot

docker compose --profile gui up -d
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Start-Process "http://localhost:6080/vnc.html"

Write-Host "RViz should now be visible in your browser (noVNC)."
Write-Host "To stop everything, run: docker compose --profile `"*`" down"
