# Shortcuts for compose.yaml. Usage: docs/Docker.md

# Build the images (sim + gui)
build:
	docker compose --profile gui build

# Start the ROS stack for Unity (port 10000)
up:
	docker compose up -d

# Start the stack plus RViz in the browser (http://localhost:6080/)
gui:
	docker compose --profile gui up -d

# Development: build ./ws live and run from it
dev:
	docker compose -f compose.yaml -f compose.dev.yaml up

# Stop and remove all containers of this project, every profile
down:
	docker compose --profile "*" down

# Follow sim logs
logs:
	docker compose logs -f sim

# Remove the workspace build from the dev setup (host side)
clean:
	rm -rf ws/build ws/install ws/log

# Full rebuild without cache, then start
rebuild: down
	docker compose --profile gui build --no-cache --pull
	docker compose up -d
