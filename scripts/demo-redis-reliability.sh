#!/usr/bin/env bash
set -euo pipefail

api_url="${HOOKOPS_URL:-http://localhost:8080}"
api_key="${HOOKOPS_API_KEY:-dev-hookops-key}"
retry_schedule="hookops:retries:schedule"

request_event() {
  curl -fsS "$api_url/api/events" \
    -H 'Content-Type: application/json' \
    -H "X-Api-Key: $api_key" \
    -d "$1"
}

event_id_from() { printf '%s' "$1" | sed -E 's/.*"eventId":"([^"]+)".*/\1/'; }
status_of() { curl -fsS "$api_url/api/events/$1" -H "X-Api-Key: $api_key" | sed -E 's/.*"status":"([^"]+)".*/\1/'; }

wait_for_status() {
  local event_id="$1" expected="$2"
  for _ in $(seq 1 60); do
    if [ "$(status_of "$event_id")" = "$expected" ]; then return 0; fi
    sleep 1
  done
  echo "Timed out waiting for $event_id to become $expected." >&2; return 1
}

wait_for_retry() {
  local event_id="$1"
  for _ in $(seq 1 30); do
    if docker compose exec -T redis redis-cli ZSCORE "$retry_schedule" "${event_id//-/}" | grep -qE '[0-9]'; then return 0; fi
    sleep 1
  done
  echo "Timed out waiting for retry schedule." >&2; return 1
}

echo '== 1. Stop the target and create a transient failure =='
docker compose stop webhook >/dev/null
failure_response=$(request_event '{"eventType":"demo.redis.failure","payload":{"scenario":"retry-to-dlq"}}')
failure_id=$(event_id_from "$failure_response")
wait_for_status "$failure_id" Retrying
docker compose exec -T redis redis-cli ZRANGE "$retry_schedule" 0 -1 WITHSCORES

echo '== 2. Force each scheduled retry due (avoids waiting 35 minutes in a demo) =='
for attempt in 1 2 3 4; do
  wait_for_retry "$failure_id"
  docker compose exec -T redis redis-cli ZADD "$retry_schedule" 0 "${failure_id//-/}" >/dev/null
  echo "Forced retry $attempt due"
  sleep 2
done
wait_for_status "$failure_id" DeadLettered
docker compose exec -T redis redis-cli XREVRANGE hookops:dead-letter + - COUNT 1

echo '== 3. Restore the target and prove successful delivery =='
docker compose start webhook >/dev/null
success_response=$(request_event '{"eventType":"demo.redis.success","payload":{"scenario":"healthy-target"}}')
success_id=$(event_id_from "$success_response")
wait_for_status "$success_id" Delivered
echo "Delivered event: $success_id"
echo 'Retry, DLQ, and recovery-to-success demo completed.'
