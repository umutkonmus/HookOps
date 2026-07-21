namespace HookOps.Infrastructure;

public sealed class HookOpsOptions
{
    public const string SectionName = "HookOps";
    public string StreamName { get; init; } = "hookops:events";
    public string DeadLetterStreamName { get; init; } = "hookops:dead-letter";
    public string ConsumerGroup { get; init; } = "hookops-workers";
    public string WebhookUrl { get; init; } = "http://localhost:9080/webhook";
    public int BatchSize { get; init; } = 10;
    public int PollIntervalMilliseconds { get; init; } = 500;
    public int DeliveryTimeoutSeconds { get; init; } = 15;
    public string WebhookSigningSecret { get; init; } = "development-signing-secret-change-me";
    public string[] AllowedWebhookHosts { get; init; } = ["webhook"];
    public bool AllowInsecureWebhookHttp { get; init; } = true;
    public int StreamMaxLength { get; init; } = 100_000;
    public int PendingClaimIdleSeconds { get; init; } = 120;
    public string RetryScheduleKey { get; init; } = "hookops:retries:schedule";
    public string RetryPayloadsKey { get; init; } = "hookops:retries:payloads";
    public string BootstrapApiKey { get; init; } = "dev-hookops-key";
}
