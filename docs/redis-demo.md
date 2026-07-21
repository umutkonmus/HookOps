# Redis reliability demonstration

These demos are intended for code review, interviews, and terminal recording. They turn HookOps reliability behavior into observable Redis state instead of relying only on source-code claims.

## Retry and dead-letter flow

Run `bash scripts/demo-redis-reliability.sh` while the Compose stack is healthy. The script stops the webhook target, sends a demo event, and shows its member in `hookops:retries:schedule`. It advances the existing sorted-set score to zero before each attempt so the demonstration does not wait through the production backoff schedule. After retry exhaustion it prints the newest `hookops:dead-letter` entry, restores the target, and proves a new event reaches `Delivered`.

This exercises the normal Worker, retry scheduler, idempotency release/acquisition, stream acknowledgement, DLQ append, and PostgreSQL history paths. Only wall-clock due times are accelerated.

## Pending-message recovery

Run `bash scripts/demo-pending-recovery.sh`. It stops the normal Worker, enqueues an event, and uses `XREADGROUP` as a deliberately crashing consumer. `XPENDING` then proves the message remains owned but unacknowledged. A disposable Worker starts with a one-second stale threshold and performs the application's normal `XAUTOCLAIM` recovery path. The script prints its delivery log and restores the regular Worker even if interrupted.

## Suggested recording sequence

Record a split terminal with the demo output and a second terminal for `redis-cli` inspection:

1. Show an empty retry sorted set and the consumer group.
2. Run the retry/DLQ demo and inspect each state transition.
3. Run the pending recovery demo and highlight the PEL count before and after recovery.
4. Finish on the operations dashboard with `Delivered`, `Retrying`, and `DeadLettered` counts.

If publishing an optional video alongside the verified README snapshot, keep it under two minutes and link it near the Redis concepts table.
