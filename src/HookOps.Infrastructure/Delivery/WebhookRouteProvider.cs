using HookOps.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HookOps.Infrastructure.Delivery;

public interface IWebhookRouteProvider { Task<string?> ResolveUrlAsync(string eventType, CancellationToken ct); }

public sealed class WebhookRouteProvider(HookOpsDbContext db) : IWebhookRouteProvider
{
    public async Task<string?> ResolveUrlAsync(string eventType, CancellationToken ct)
    {
        var exact = await db.WebhookRoutes.AsNoTracking().Where(x => x.IsActive && x.EventType == eventType).Select(x => x.Url).SingleOrDefaultAsync(ct);
        return exact ?? await db.WebhookRoutes.AsNoTracking().Where(x => x.IsActive && x.EventType == "*").Select(x => x.Url).SingleOrDefaultAsync(ct);
    }
}

public sealed class WebhookTargetValidator(Microsoft.Extensions.Options.IOptions<HookOpsOptions> options)
{
    private readonly HookOpsOptions _options = options.Value;
    public Uri Validate(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var endpoint)) throw new InvalidOperationException("Webhook URL must be absolute.");
        if (endpoint.Scheme != Uri.UriSchemeHttps && !(_options.AllowInsecureWebhookHttp && endpoint.Scheme == Uri.UriSchemeHttp))
            throw new InvalidOperationException("Webhook URL must use HTTPS.");
        if (!_options.AllowedWebhookHosts.Contains(endpoint.Host, StringComparer.OrdinalIgnoreCase))
            throw new InvalidOperationException($"Webhook host '{endpoint.Host}' is not allow-listed.");
        return endpoint;
    }
}
