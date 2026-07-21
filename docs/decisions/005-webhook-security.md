# ADR 005: Authenticate ingress and sign egress

Status: Accepted

Event APIs require an API key whose SHA-256 digest is stored in PostgreSQL. Newly generated raw keys are returned only in the creation response; the development bootstrap key is supplied through configuration and must be replaced in deployed environments. Webhook destinations must match an explicit host allow-list and use HTTPS outside local development. Each request is signed with HMAC-SHA256 over `<unix timestamp>.<body>` so targets can validate authenticity and reject stale replays.
