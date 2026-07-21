using System.Text.Json;
using HookOps.Application.Abstractions;
using HookOps.Application.Events;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System.Diagnostics.CodeAnalysis;

namespace HookOps.Infrastructure.Persistence;

public sealed class OutboxDispatcher(HookOpsDbContext db, IEventStream stream, IClock clock, ILogger<OutboxDispatcher> logger)
{
    public async Task<int> DispatchBatchAsync(int batchSize, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var messages = await db.OutboxMessages.Where(x => x.PublishedAt == null && (x.NextAttemptAt == null || x.NextAttemptAt <= now)).OrderBy(x => x.OccurredAt).Take(batchSize).ToListAsync(ct);
        foreach (var message in messages)
        {
            try
            {
                var envelope = JsonSerializer.Deserialize<EventEnvelope>(message.Payload) ?? throw new JsonException("Invalid outbox payload.");
                await stream.PublishAsync(envelope, ct); message.MarkPublished(clock.UtcNow);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            { message.MarkFailed(ex.Message, clock.UtcNow); logger.LogWarning(ex, "Outbox publish failed for {EventId}", message.Id); }
        }
        if (messages.Count > 0) await db.SaveChangesAsync(ct);
        return messages.Count;
    }
}

[ExcludeFromCodeCoverage(Justification = "Thin infinite host loop; OutboxDispatcher contains the testable behavior.")]
public sealed class OutboxPublisher(IServiceScopeFactory scopeFactory, ILogger<OutboxPublisher> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var count = await scope.ServiceProvider.GetRequiredService<OutboxDispatcher>().DispatchBatchAsync(100, stoppingToken);
                await Task.Delay(count == 0 ? TimeSpan.FromMilliseconds(500) : TimeSpan.FromMilliseconds(50), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogError(ex, "Outbox publisher loop failed"); await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken); }
        }
    }
}
