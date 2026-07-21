using HookOps.Application.Abstractions;
using HookOps.Contracts.Events;
using HookOps.Domain.Events;

namespace HookOps.Application.Events;

public sealed class IngestEventHandler(IEventRepository repository, IClock clock)
{
    public async Task<IngestEventResponse> HandleAsync(IngestEventRequest request, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var envelope = new EventEnvelope(Guid.NewGuid(), request.EventType.Trim(), request.Payload.GetRawText(), now);
        await repository.AddWithOutboxAsync(new EventRecord(envelope.EventId, envelope.EventType, envelope.Payload, now), envelope, cancellationToken);
        HookOpsMetrics.EventsAccepted.Add(1, new KeyValuePair<string, object?>("event.type", envelope.EventType));
        return new IngestEventResponse(envelope.EventId, "accepted");
    }
}
