using HookOps.Application.Abstractions;

namespace HookOps.Infrastructure;
public sealed class SystemClock : IClock { public DateTimeOffset UtcNow => DateTimeOffset.UtcNow; }
