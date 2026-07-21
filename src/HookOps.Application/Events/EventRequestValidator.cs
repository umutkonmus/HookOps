using HookOps.Contracts.Events;

namespace HookOps.Application.Events;

public static class EventRequestValidator
{
    public const int MaxEventTypeLength = 200;
    public const int MaxPayloadBytes = 256 * 1024;
    public static IReadOnlyDictionary<string, string[]> Validate(IngestEventRequest? request)
    {
        var errors = new Dictionary<string, string[]>();
        if (request is null) return new Dictionary<string, string[]> { ["request"] = ["A request body is required."] };
        if (string.IsNullOrWhiteSpace(request.EventType)) errors["eventType"] = ["Event type is required."];
        else if (request.EventType.Length > MaxEventTypeLength) errors["eventType"] = [$"Event type cannot exceed {MaxEventTypeLength} characters."];
        if (request.Payload.ValueKind is System.Text.Json.JsonValueKind.Undefined or System.Text.Json.JsonValueKind.Null)
            errors["payload"] = ["Payload is required."];
        else if (System.Text.Encoding.UTF8.GetByteCount(request.Payload.GetRawText()) > MaxPayloadBytes)
            errors["payload"] = [$"Payload cannot exceed {MaxPayloadBytes} bytes."];
        return errors;
    }
}
