using System.Text.Json;
using HookOps.Application.Events;
using HookOps.Contracts.Events;

namespace HookOps.UnitTests;

public sealed class EventRequestValidatorTests
{
    [Fact]
    public void Validate_AcceptsWellFormedEvent()
    {
        using var json = JsonDocument.Parse("{\"orderId\":123}");
        Assert.Empty(EventRequestValidator.Validate(new IngestEventRequest("payment.completed", json.RootElement)));
    }
    [Fact]
    public void Validate_RejectsMissingTypeAndPayload()
    {
        var errors = EventRequestValidator.Validate(new IngestEventRequest(" ", default));
        Assert.Contains("eventType", errors.Keys); Assert.Contains("payload", errors.Keys);
    }
    [Fact]
    public void Validate_RejectsNullRequest() => Assert.Contains("request", EventRequestValidator.Validate(null).Keys);
    [Fact]
    public void Validate_RejectsOversizedType()
    {
        using var json = JsonDocument.Parse("{}");
        Assert.Contains("eventType", EventRequestValidator.Validate(new IngestEventRequest(new string('x', 201), json.RootElement)));
    }
    [Fact]
    public void Validate_RejectsOversizedPayload()
    {
        using var json = JsonDocument.Parse($"{{\"value\":\"{new string('x', EventRequestValidator.MaxPayloadBytes)}\"}}");
        Assert.Contains("payload", EventRequestValidator.Validate(new IngestEventRequest("test", json.RootElement)));
    }
}
