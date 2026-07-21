# HookOps

[![.NET](https://img.shields.io/badge/.NET-10.0-512BD4)](https://dotnet.microsoft.com/)
[![Redis](https://img.shields.io/badge/Redis-7.4-DC382D)](https://redis.io/)
[![Tests](https://img.shields.io/badge/tests-66%20passing-brightgreen)](#tests-and-coverage)
[![Line coverage](https://img.shields.io/badge/line%20coverage-98.6%25-brightgreen)](#tests-and-coverage)
[![CI](https://github.com/umutkonmus/HookOps/actions/workflows/ci.yml/badge.svg)](https://github.com/umutkonmus/HookOps/actions/workflows/ci.yml)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)

HookOps is a production-oriented reference implementation for reliable webhook delivery. An ASP.NET Core API commits events to a PostgreSQL transactional outbox, an outbox publisher appends them to Redis Streams, and independently scalable workers deliver them with bounded retry, crash recovery, idempotency leases, and dead-letter isolation.

## What this proves

- Transactional event ingestion without a PostgreSQL/Redis dual-write gap.
- At-least-once processing with Redis Streams consumer groups and explicit acknowledgement.
- Worker crash recovery through the Pending Entries List and `XAUTOCLAIM`.
- Atomic distributed processing leases with `SET NX EX`.
- Durable retry scheduling with Sorted Sets, Hashes, and Redis transactions.
- Dead-letter isolation with enough metadata for diagnosis and replay tooling.
- Real Redis and PostgreSQL integration tests, not only mocked unit tests.

## Redis concepts demonstrated

| Redis capability | How HookOps uses it |
|---|---|
| Streams (`XADD`, `XREADGROUP`, `XACK`) | Durable at-least-once event dispatch with explicit acknowledgement |
| Consumer groups | Work sharing across independently scalable workers |
| Pending Entries List | Keeps delivered-but-unacknowledged work visible after crashes |
| `XAUTOCLAIM` | Reassigns stale pending messages from failed consumers |
| Atomic `SET NX EX` | Distributed idempotency/processing lease per event |
| Sorted Sets | Retry scheduler ordered by due timestamp |
| Hashes | Stores retry envelopes separately from scheduling scores |
| Redis transactions | Keeps retry payload and due-time updates together |
| Dead-letter stream | Isolates permanent failures while preserving forensic metadata |
| Approximate `MAXLEN` | Bounds stream memory without exact-trim overhead on every append |
| AOF persistence | Makes the development Redis instance restart-resilient |

The design is intentionally at-least-once. PostgreSQL remains the lifecycle source of truth, while Redis coordinates delivery. An event-scoped Redis lease prevents concurrent processing, but a crash after the target accepts and before HookOps records success can still cause another invocation. Webhook targets should deduplicate the `X-HookOps-Event-Id` value; completed Redis keys are retained for seven days.

## Architecture

```mermaid
flowchart LR
  P[Producer] -->|POST /api/events| A[HookOps API]
  A -->|single transaction| D[(PostgreSQL<br/>events + outbox)]
  D -->|unpublished rows| O[Outbox publisher]
  O -->|XADD| S[(Redis Stream)]
  S -->|XREADGROUP| W[Worker]
  W --> T[Webhook target]
  W -->|delivery history| D
  W -->|transient failure| R[(Retry ZSET + Hash)]
  R -->|due envelope| S
  W -->|permanent / exhausted| Q[(Dead-letter stream)]
```

Dependencies point inward: Domain has no infrastructure references; Application owns use cases and ports; Infrastructure implements PostgreSQL, Redis, and HTTP; API and Worker are composition roots.

## Redis reliability demos

The following snapshot summarizes the two executable demonstrations verified against the Compose stack:

![Redis retry, dead-letter, and pending recovery demonstration](docs/assets/redis-reliability-demo.svg)

Demonstrate retry scheduling, forced retry progression, DLQ isolation, and recovery to a successful target:

```bash
bash scripts/demo-redis-reliability.sh
```

Demonstrate a consumer crash after `XREADGROUP` but before `XACK`, inspect the Pending Entries List, and recover the event through a real worker `XAUTOCLAIM`:

```bash
bash scripts/demo-pending-recovery.sh
```

Both scripts use only demo events and preserve the normal PostgreSQL and Redis volumes. See [Redis reliability demonstration](docs/redis-demo.md) for the expected state transitions and a short recording sequence.

## Run with Docker

Prerequisite: Docker with Compose. The stack uses .NET 10, PostgreSQL 17, and Redis 7.4; no local .NET installation is required for the Docker workflow.

```bash
docker compose up --build
```

This starts the API at `http://localhost:8080`, PostgreSQL at `5432`, Redis at `6379`, and an echo webhook at `http://localhost:9080`. The operations dashboard is available at `http://localhost:8080/dashboard.html`; enter the development API key `dev-hookops-key` to load its data.

```bash
curl -i http://localhost:8080/api/events \
  -H 'Content-Type: application/json' \
  -H 'X-Api-Key: dev-hookops-key' \
  -d '{"eventType":"payment.completed","payload":{"orderId":123,"amount":100}}'
```

The response is `202 Accepted`. Use the returned location to inspect status:

```bash
curl -H 'X-Api-Key: dev-hookops-key' http://localhost:8080/api/events/<event-id>
```

Stop services with `docker compose down`. Add `-v` only when you intentionally want to delete persisted development data.

## API surface

All routes except health require `X-Api-Key`.

| Method and route | Purpose |
|---|---|
| `POST /api/events` | Accept an event for asynchronous delivery |
| `GET /api/events/{id}` | Inspect lifecycle and delivery attempts |
| `GET /api/operations/summary` | Read dashboard delivery and outbox totals |
| `GET/POST/DELETE /api/api-keys` | List, create, and revoke API keys |
| `GET/POST/DELETE /api/webhook-routes` | Manage event-type destination routes |
| `GET /health` | Check PostgreSQL and Redis connectivity |

## Local development

Install the .NET 10 SDK, PostgreSQL, and Redis, then update the connection strings and webhook settings in each `appsettings.json`.

```bash
dotnet restore
dotnet test
dotnet run --project src/HookOps.Api
dotnet run --project src/HookOps.Worker
```

The API applies EF Core migrations at startup outside the `Testing` environment. Production deployments should run migrations as a separate controlled release step.

## Redis design

- `hookops:events`: length-bounded input stream; consumer group `hookops-workers`.
- `idempotency:event:{eventId}`: acquired with atomic `SET NX EX`; successful IDs remain for seven days.
- `hookops:retries:schedule`: sorted set scored by due Unix time; envelope bodies are stored in `hookops:retries:payloads`.
- `hookops:dead-letter`: preserves the original envelope, retry count, reason, last error, and timestamp.

Messages are acknowledged only after a successful delivery, durable retry scheduling, or durable dead-letter append. Retry delays are 10 seconds, 30 seconds, 5 minutes, and 30 minutes. HTTP 408, 429, 5xx, timeouts, and network failures are transient; other 4xx responses go directly to the dead-letter stream.

## Failure scenarios

- **API cannot persist:** the request fails and no stream message is published.
- **Redis is unavailable during ingestion:** event history and its outbox message commit atomically in PostgreSQL; the publisher resumes Redis delivery when connectivity returns.
- **Worker crashes before acknowledgement:** pending work is reclaimed with `XAUTOCLAIM` after two minutes; the idempotency lease prevents concurrent duplicate delivery.
- **Target is temporarily unavailable:** the event is scheduled with bounded exponential backoff.
- **Target permanently rejects or retries exhaust:** the envelope moves to the DLQ and history becomes `DeadLettered`.
- **Redis restarts:** append-only persistence is enabled in Compose; PostgreSQL remains the lifecycle source of truth.

See [architecture.md](docs/architecture.md) and the ADRs in [docs/decisions](docs/decisions). Operational metrics, alert guidance, retention, and the k6 load profile are documented in [operations.md](docs/operations.md).

## Scope and limitations

HookOps is a runnable reference project, not a hosted multi-tenant webhook product. It includes the delivery core, security controls, an operations dashboard, metrics, reliability demonstrations, and a repeatable load profile. The Compose setup intentionally runs single Redis and PostgreSQL instances with development credentials; production operators must provide high availability, TLS termination, secret management, backup/restore, and an explicit payload retention or encryption policy.

At-least-once delivery cannot atomically combine a remote HTTP side effect with Redis acknowledgement. Consumers that require effectively-once behavior must persist and deduplicate `X-HookOps-Event-Id`.

## Security

- Every event and management endpoint requires `X-Api-Key`; only `/health` is anonymous.
- API keys are SHA-256 hashed in PostgreSQL, and ingestion is limited to 100 requests per minute per key.
- The Compose bootstrap key and signing secret are development-only and must be rotated for deployments.
- Event-type webhook routes live in PostgreSQL; an exact event type wins over the `*` fallback.
- Outbound hosts are allow-listed, and HTTPS is mandatory unless development HTTP is explicitly enabled.
- Requests carry `X-HookOps-Timestamp` and an `X-HookOps-Signature: sha256=...` HMAC signature.

## Tests and coverage

The current verified result is **66/66 passing tests**: 49 unit tests and 17 integration tests. Merged coverage is **98.6% lines**, **96.8% branches**, and **96.6% methods**. Integration tests exercise the API plus real Redis 7.4 and PostgreSQL 17 services. GitHub Actions repeats the build and tests on every push and pull request and fails when line coverage drops below 90%.

```bash
bash scripts/check-coverage.sh
```

The text/XML coverage artifacts are generated under `coverage-report/` and uploaded by CI.

## License

HookOps is available under the [MIT License](LICENSE).
