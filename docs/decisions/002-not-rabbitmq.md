# ADR 002: Do not introduce RabbitMQ

Status: Accepted

RabbitMQ has stronger broker-specific routing and mature dead-letter facilities, but adding it would create a second coordination system and obscure the project's Redis Streams focus. Redis is not claimed to be universally superior; teams already operating RabbitMQ may reasonably choose it instead.
