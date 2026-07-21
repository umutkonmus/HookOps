namespace HookOps.Domain.Events;

public enum EventStatus { Accepted, Processing, Delivered, Retrying, DeadLettered }
