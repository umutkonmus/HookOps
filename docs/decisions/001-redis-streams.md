# ADR 001: Redis Streams for event dispatch

Status: Accepted

Redis Streams provides durable append, consumer groups, explicit acknowledgement, pending-entry tracking, and operational simplicity while also supporting retry scheduling and idempotency. It fits this reference project's goal of exploring Redis reliability patterns. Persistence must use AOF and production Redis must be replicated and monitored.
