# Rebuild the images from scratch and start the ROS stack.
# Usage: docs/Docker.md
Set-Location -Path $PSScriptRoot

Write-Host "Stopping containers..."
docker compose --profile "*" down

Write-Host "Rebuilding images (no cache)..."
docker compose --profile gui build --no-cache --pull
if ($LASTEXITCODE -ne 0) { Write-Host "Build failed."; exit $LASTEXITCODE }

Write-Host "Starting stack..."
docker compose up -d

Write-Host "Following sim logs (Ctrl+C stops following, not the stack)..."
docker compose logs -f sim
