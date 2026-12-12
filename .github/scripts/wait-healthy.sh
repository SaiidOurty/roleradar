#!/usr/bin/env bash
# Waits for a container's HEALTHCHECK (the one Coolify relies on) to report healthy; prints its logs and fails otherwise.
# Usage: wait-healthy.sh <container>
container="$1"
for i in $(seq 1 45); do
  status=$(docker inspect --format '{{.State.Health.Status}}' "$container")
  echo "health: $status"
  if [ "$status" = healthy ]; then exit 0; fi
  if [ "$status" = unhealthy ]; then break; fi
  sleep 2
done
docker logs "$container" | tail -50
exit 1
