using System.Net;
using System.Net.Http.Json;
using HookOps.Application.Abstractions;
using HookOps.Application.Events;
using Microsoft.Extensions.Options;
using System.Security.Cryptography;
using System.Text;

namespace HookOps.Infrastructure.Delivery;

public sealed class WebhookDeliveryClient : IWebhookDeliveryClient
{
    private readonly HttpClient _client;
    private readonly HookOpsOptions _options;
    private readonly IWebhookRouteProvider _routes;
    private readonly WebhookTargetValidator _validator;
    public WebhookDeliveryClient(HttpClient client, IOptions<HookOpsOptions> options, IWebhookRouteProvider routes, WebhookTargetValidator validator)
    {
        _client = client; _options = options.Value; _routes = routes; _validator = validator;
    }
    public async Task<DeliveryResult> DeliverAsync(EventEnvelope envelope, CancellationToken ct)
    {
        try
        {
            var routeUrl = await _routes.ResolveUrlAsync(envelope.EventType, ct);
            if (routeUrl is null) return DeliveryResult.Failure(null, $"No active webhook route for event type '{envelope.EventType}'.", false);
            var endpoint = _validator.Validate(routeUrl);
            var body = System.Text.Json.JsonSerializer.Serialize(new { envelope.EventId, envelope.EventType, payload = System.Text.Json.JsonDocument.Parse(envelope.Payload).RootElement, envelope.CreatedAt });
            using var request = new HttpRequestMessage(HttpMethod.Post, endpoint) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
            request.Headers.Add("X-HookOps-Event-Id", envelope.EventId.ToString());
            var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture);
            var signature = Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(_options.WebhookSigningSecret), Encoding.UTF8.GetBytes($"{timestamp}.{body}"))).ToLowerInvariant();
            request.Headers.Add("X-HookOps-Timestamp", timestamp); request.Headers.Add("X-HookOps-Signature", $"sha256={signature}");
            using var response = await _client.SendAsync(request, ct);
            var status = (int)response.StatusCode;
            if (response.IsSuccessStatusCode) return DeliveryResult.Success(status);
            var error = $"Webhook returned HTTP {status}.";
            var transient = response.StatusCode is HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests || status >= 500;
            return DeliveryResult.Failure(status, error, transient);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return DeliveryResult.Failure(null, "Webhook request timed out.", true); }
        catch (HttpRequestException ex) { return DeliveryResult.Failure(null, ex.Message, true); }
    }
}
