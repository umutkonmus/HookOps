# ADR 003: Bounded scheduled retries

Status: Accepted

Retry transient failures after 10 seconds, 30 seconds, 5 minutes, and 30 minutes. A sorted set prevents workers from sleeping while holding stream messages. HTTP 408, 429, 5xx, timeouts, and network failures are transient; other 4xx responses and exhausted retries go to a dead-letter stream. The fixed schedule is predictable and testable; jitter should be added at larger scale to avoid synchronized retry bursts.
