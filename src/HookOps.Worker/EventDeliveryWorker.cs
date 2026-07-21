using HookOps.Application.Abstractions;
using HookOps.Infrastructure;
using HookOps.Infrastructure.Delivery;
using Microsoft.Extensions.Options;
using System.Diagnostics.CodeAnalysis;

namespace HookOps.Worker;

[ExcludeFromCodeCoverage(Justification = "Thin infinite host loop; EventProcessor and stream operations are tested independently.")]
public sealed class EventDeliveryWorker(IServiceScopeFactory scopeFactory, IEventStream stream, IOptions<HookOpsOptions> options, ILogger<EventDeliveryWorker> logger) : BackgroundService
{
    private readonly string _consumer = $"{Environment.MachineName}-{Environment.ProcessId}";
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await stream.EnsureConsumerGroupAsync(stoppingToken);
        logger.LogInformation("Worker {Consumer} started", _consumer);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await stream.MoveDueRetriesAsync(DateTimeOffset.UtcNow, stoppingToken);
                var messages = await stream.ClaimStaleAsync(_consumer, TimeSpan.FromSeconds(options.Value.PendingClaimIdleSeconds), options.Value.BatchSize, stoppingToken);
                if (messages.Count == 0)
                    messages = await stream.ReadAsync(_consumer, options.Value.BatchSize, stoppingToken);
                if (messages.Count == 0) { await Task.Delay(options.Value.PollIntervalMilliseconds, stoppingToken); continue; }
                foreach (var message in messages)
                {
                    await using var scope = scopeFactory.CreateAsyncScope();
                    await scope.ServiceProvider.GetRequiredService<EventProcessor>().ProcessAsync(message, stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogError(ex, "Worker loop failed; retrying"); await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken); }
        }
    }
}
