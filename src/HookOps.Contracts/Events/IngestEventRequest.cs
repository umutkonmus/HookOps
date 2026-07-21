using System.Text.Json;

namespace HookOps.Contracts.Events;

public sealed record IngestEventRequest(string EventType, JsonElement Payload);
public sealed record IngestEventResponse(Guid EventId, string Status);
