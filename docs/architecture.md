# Architecture

## Boundaries

`HookOps.Domain` owns event and delivery-attempt state. `HookOps.Application` owns validation, ingestion, retry policy, message contracts, and infrastructure ports. `HookOps.Infrastructure` implements those ports. API and Worker projects only compose and host behavior.

PostgreSQL is authoritative for lifecycle/history, API keys, event-type webhook routes, and the transactional outbox. Redis is a delivery coordination substrate: streams, short-lived leases, retry scheduling, and DLQ storage.

## Delivery semantics

HookOps provides at-least-once message consumption and best-effort effectively-once webhook invocation. No distributed system can atomically combine a remote HTTP side effect and Redis acknowledgement. A crash after the target accepts but before HookOps records success may cause another invocation after the lease expires. Targets should honor `X-HookOps-Event-Id` as an idempotency key.

The worker acquires a two-minute Redis lease, invokes the endpoint, records the attempt, then acknowledges. Completed keys are retained seven days. Failed transient invocations schedule an envelope with an incremented retry count before acknowledging the source message.

## Ingestion consistency

The ingestion use case writes event history and a serialized outbox envelope in one PostgreSQL transaction. A hosted outbox publisher appends unpublished envelopes to Redis and then marks them published. A crash after Redis append but before the mark can duplicate the stream entry, which is safe because workers acquire the event idempotency key. Workers reclaim abandoned pending entries with `XAUTOCLAIM` after the processing lease expires.

## Security and operations

Payload size and event type length are bounded. API keys are hashed in PostgreSQL, event ingestion is rate-limited, webhook hosts are allow-listed, and outbound requests are HMAC signed. The repository contains recognizable development-only placeholder credentials so the Compose stack can run locally. Deployment secrets must be injected through environment or a secret manager and never committed. Public deployments must terminate TLS, disable insecure webhook HTTP, replace the development bootstrap key and signing secret, and define a payload encryption and retention policy.

Structured Serilog logs and OpenTelemetry HTTP/runtime instrumentation are enabled. Configure `OTEL_EXPORTER_OTLP_ENDPOINT` to export to a collector. `/health` checks PostgreSQL and Redis.
