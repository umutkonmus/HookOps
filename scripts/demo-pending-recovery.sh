#!/usr/bin/env bash
set -euo pipefail

api_url="${HOOKOPS_URL:-http://localhost:8080}"
api_key="${HOOKOPS_API_KEY:-dev-hookops-key}"
demo_container="hookops-recovery-demo"

cleanup() {
  docker rm -f "$demo_container" >/dev/null 2>&1 || true
  docker compose up -d worker >/dev/null
}
trap cleanup EXIT

status_of() { curl -fsS "$api_url/api/events/$1" -H "X-Api-Key: $api_key" | sed -E 's/.*"status":"([^"]+)".*/\1/'; }

echo '== 1. Stop the worker and enqueue an event =='
docker compose stop worker >/dev/null
response=$(curl -fsS "$api_url/api/events" -H 'Content-Type: application/json' -H "X-Api-Key: $api_key" \
  -d '{"eventType":"demo.redis.pending-recovery","payload":{"scenario":"consumer-crash"}}')
event_id=$(printf '%s' "$response" | sed -E 's/.*"eventId":"([^"]+)".*/\1/')
sleep 2

echo '== 2. Simulate a consumer receiving the message and crashing before XACK =='
docker compose exec -T redis redis-cli XREADGROUP GROUP hookops-workers crashed-demo COUNT 1 STREAMS hookops:events '>'
docker compose exec -T redis redis-cli XPENDING hookops:events hookops-workers

echo '== 3. Start a recovery worker with a one-second XAUTOCLAIM threshold =='
docker compose run -d --no-deps --name "$demo_container" -e HookOps__PendingClaimIdleSeconds=1 worker >/dev/null
for _ in $(seq 1 30); do
  if [ "$(status_of "$event_id")" = "Delivered" ]; then
    docker logs "$demo_container" --tail 30
    echo "Recovered and delivered event: $event_id"
    exit 0
  fi
  sleep 1
done
echo 'Pending recovery timed out.' >&2
exit 1
