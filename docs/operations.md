# Operations

## Health and status

`GET /health` checks PostgreSQL and Redis and is intentionally anonymous for orchestrator probes. Authenticated `GET /api/operations/summary` reports event counts by state, delivery-attempt count, and unpublished outbox backlog.

OpenTelemetry exports ASP.NET Core, HTTP client, runtime, and HookOps business metrics through OTLP when `OTEL_EXPORTER_OTLP_ENDPOINT` is configured. Business counters are `hookops.events.accepted`, `hookops.deliveries.succeeded`, `hookops.deliveries.retried`, and `hookops.deliveries.dead_lettered`.

Recommended alerts:

- health endpoint unavailable for two consecutive probe intervals;
- unpublished outbox backlog grows for five minutes;
- Redis group pending or lag grows continuously;
- dead-letter rate is non-zero over a deployment-specific window;
- retry/success ratio crosses the service baseline;
- delivery p95 or API ingestion p95 breaches the SLO.

## Capacity and retention

The main stream uses approximate `MAXLEN` trimming, defaulting to 100,000 entries. Choose the value from peak event rate, maximum recovery time, and available Redis memory. PostgreSQL event, attempt, outbox, and API-key retention should be implemented as a scheduled policy appropriate to regulatory requirements; never delete unpublished outbox rows.

## Load test

Install k6 and run:

```bash
HOOKOPS_API_KEY=dev-hookops-key k6 run benchmarks/ingest.js
```

The checked-in profile sends 50 events/second for one minute and requires fewer than 1% request failures and ingestion p95 below 250 ms. Treat these as development baselines, not universal production SLOs.
