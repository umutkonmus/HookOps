using System.Net;
using HookOps.Application.Events;
using HookOps.Infrastructure;
using HookOps.Infrastructure.Delivery;
using Microsoft.Extensions.Options;

namespace HookOps.UnitTests;

public sealed class WebhookDeliveryClientTests
{
    private static readonly EventEnvelope Envelope = new(Guid.NewGuid(), "test", "{\"id\":1}", DateTimeOffset.UtcNow);
    [Theory] [InlineData(200, true, false)] [InlineData(204, true, false)] [InlineData(400, false, false)]
    [InlineData(408, false, true)] [InlineData(429, false, true)] [InlineData(500, false, true)]
    public async Task Deliver_ClassifiesStatusCodes(int status, bool success, bool transient)
    {
        var handler = new StubHandler(_ => new HttpResponseMessage((HttpStatusCode)status)); var client = Create(handler);
        var result = await client.DeliverAsync(Envelope, default);
        Assert.Equal(success, result.Succeeded); Assert.Equal(transient, result.IsTransient); Assert.Equal(status, result.StatusCode);
        Assert.NotNull(handler.LastRequest); Assert.True(handler.LastRequest!.Headers.Contains("X-HookOps-Signature")); Assert.True(handler.LastRequest.Headers.Contains("X-HookOps-Timestamp"));
    }
    [Fact]
    public async Task Deliver_ClassifiesNetworkFailureAsTransient()
    {
        var client = Create(new StubHandler(_ => throw new HttpRequestException("offline")));
        var result = await client.DeliverAsync(Envelope, default); Assert.False(result.Succeeded); Assert.True(result.IsTransient); Assert.Contains("offline", result.Error!);
    }
    [Fact]
    public async Task Deliver_ClassifiesTimeoutAsTransient()
    {
        var client = Create(new StubHandler(_ => throw new TaskCanceledException("timeout")));
        var result = await client.DeliverAsync(Envelope, default); Assert.True(result.IsTransient); Assert.Contains("timed out", result.Error!);
    }
    [Fact]
    public void Validator_RejectsNonHttpsNonAbsoluteAndNonAllowListedHosts()
    {
        Assert.Throws<InvalidOperationException>(() => Validator(new() { AllowedWebhookHosts = ["example.com"], AllowInsecureWebhookHttp = false }).Validate("http://example.com"));
        Assert.Throws<InvalidOperationException>(() => Validator(new() { AllowedWebhookHosts = ["good.example"] }).Validate("https://evil.example"));
        Assert.Throws<InvalidOperationException>(() => Validator(new()).Validate("relative/path"));
    }
    [Fact]
    public async Task Deliver_ReturnsPermanentFailureWhenNoRouteExists()
    { var result = await Create(new StubHandler(_ => new()), null, null).DeliverAsync(Envelope, default); Assert.False(result.Succeeded); Assert.False(result.IsTransient); Assert.Contains("No active", result.Error!); }
    private static WebhookDeliveryClient Create(HttpMessageHandler handler, HookOpsOptions? options = null) =>
        Create(handler, options, "https://hooks.example/test");
    private static WebhookDeliveryClient Create(HttpMessageHandler handler, HookOpsOptions? options, string? route)
    {
        var value = options ?? new HookOpsOptions { AllowedWebhookHosts = ["hooks.example"], WebhookSigningSecret = "secret" };
        return new(new HttpClient(handler), Options.Create(value), new RouteStub(route), Validator(value));
    }
    private static WebhookTargetValidator Validator(HookOpsOptions value) => new(Options.Create(value));
    private sealed class RouteStub(string? url) : IWebhookRouteProvider { public Task<string?> ResolveUrlAsync(string eventType, CancellationToken ct) => Task.FromResult(url); }
    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> response) : HttpMessageHandler
    {
        public HttpRequestMessage? LastRequest { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        { LastRequest = request; return Task.FromResult(response(request)); }
    }
}
