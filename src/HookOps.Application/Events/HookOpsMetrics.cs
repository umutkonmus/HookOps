using System.Diagnostics.Metrics;

namespace HookOps.Application.Events;

public static class HookOpsMetrics
{
    public const string MeterName = "HookOps";
    private static readonly Meter Meter = new(MeterName);
    public static readonly Counter<long> EventsAccepted = Meter.CreateCounter<long>("hookops.events.accepted");
    public static readonly Counter<long> DeliveriesSucceeded = Meter.CreateCounter<long>("hookops.deliveries.succeeded");
    public static readonly Counter<long> DeliveriesRetried = Meter.CreateCounter<long>("hookops.deliveries.retried");
    public static readonly Counter<long> DeliveriesDeadLettered = Meter.CreateCounter<long>("hookops.deliveries.dead_lettered");
}
