using HookOps.Domain.Events;

namespace HookOps.UnitTests;

public sealed class DomainTests
{
    [Fact]
    public void EventRecord_TracksLifecycle()
    {
        var now = DateTimeOffset.UtcNow; var value = new EventRecord(Guid.NewGuid(), "test", "{}", now);
        Assert.Equal(EventStatus.Accepted, value.Status);
        value.MarkProcessing(); Assert.Equal(EventStatus.Processing, value.Status);
        value.MarkRetrying(); Assert.Equal(EventStatus.Retrying, value.Status);
        value.MarkDelivered(now); Assert.Equal(EventStatus.Delivered, value.Status); Assert.Equal(now, value.CompletedAt);
        value.MarkDeadLettered(now.AddSeconds(1)); Assert.Equal(EventStatus.DeadLettered, value.Status);
    }
    [Fact]
    public void DeliveryAttempt_RecordsResult()
    {
        var now = DateTimeOffset.UtcNow; var value = new DeliveryAttempt(Guid.NewGuid(), 2, now);
        value.Complete(true, 204, null, now.AddSeconds(1));
        Assert.True(value.Succeeded); Assert.Equal(204, value.StatusCode); Assert.NotNull(value.CompletedAt); Assert.Equal(2, value.AttemptNumber);
    }
    [Fact]
    public void OutboxMessage_TracksSuccessAndBoundsError()
    {
        var value = new OutboxMessage(Guid.NewGuid(), "{}", DateTimeOffset.UtcNow);
        var now = DateTimeOffset.UtcNow; value.MarkFailed(new string('x', 2100), now); Assert.Equal(2000, value.LastError!.Length); Assert.Equal(1, value.PublishAttempts); Assert.Equal(now.AddSeconds(2), value.NextAttemptAt);
        value.MarkPublished(DateTimeOffset.UtcNow); Assert.NotNull(value.PublishedAt); Assert.Null(value.LastError); Assert.Equal(2, value.PublishAttempts);
    }
    [Fact]
    public void ApiKey_CanBeRevoked()
    {
        var value = new ApiKey(Guid.NewGuid(), "test", "hash", DateTimeOffset.UtcNow);
        Assert.True(value.IsActive); value.Revoke(); Assert.False(value.IsActive);
    }
    [Fact]
    public void WebhookRoute_CanBeUpdatedAndDisabled()
    {
        var value = new WebhookRoute(Guid.NewGuid(), "*", "https://old", DateTimeOffset.UtcNow);
        value.Update("https://new"); Assert.Equal("https://new", value.Url); value.Disable(); Assert.False(value.IsActive);
    }
}
