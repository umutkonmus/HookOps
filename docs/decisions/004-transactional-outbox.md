# ADR 004: PostgreSQL transactional outbox

Status: Accepted

The API must not attempt a PostgreSQL/Redis dual write. Event history and an outbox envelope are committed together. A background publisher retries unpublished rows until Redis accepts them. Publishing is at least once: a crash between Redis append and marking the row can create a duplicate, which downstream idempotency handles safely.
