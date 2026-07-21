namespace HookOps.Application.Events;

public sealed class RetryPolicy
{
    private static readonly TimeSpan[] Delays =
        [TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(30)];
    public int MaxRetries => Delays.Length;
    public TimeSpan GetDelay(int retryNumber) => retryNumber is >= 1 and <= 4
        ? Delays[retryNumber - 1]
        : throw new ArgumentOutOfRangeException(nameof(retryNumber), "Retry number must be between 1 and 4.");
}
