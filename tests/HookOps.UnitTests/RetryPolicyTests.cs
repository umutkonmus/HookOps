using HookOps.Application.Events;

namespace HookOps.UnitTests;

public sealed class RetryPolicyTests
{
    [Fact]
    public void MaxRetries_MatchesConfiguredSchedule() => Assert.Equal(4, new RetryPolicy().MaxRetries);
    [Theory]
    [InlineData(1, 10)] [InlineData(2, 30)] [InlineData(3, 300)] [InlineData(4, 1800)]
    public void GetDelay_ReturnsConfiguredBackoff(int attempt, int seconds) =>
        Assert.Equal(TimeSpan.FromSeconds(seconds), new RetryPolicy().GetDelay(attempt));
    [Theory] [InlineData(0)] [InlineData(5)]
    public void GetDelay_RejectsUnsupportedAttempt(int attempt) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new RetryPolicy().GetDelay(attempt));
}
