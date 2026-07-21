using HookOps.Application.Abstractions;
using HookOps.Application.Events;
using HookOps.Infrastructure.Delivery;
using HookOps.Infrastructure.Persistence;
using HookOps.Infrastructure.Redis;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using StackExchange.Redis;

namespace HookOps.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddHookOpsInfrastructure(this IServiceCollection services, IConfiguration configuration, string serviceName)
    {
        services.AddOptions<HookOpsOptions>().Bind(configuration.GetSection(HookOpsOptions.SectionName)).ValidateDataAnnotations().ValidateOnStart();
        var postgres = configuration.GetConnectionString("PostgreSql") ?? throw new InvalidOperationException("PostgreSql connection string is required.");
        var redis = configuration.GetConnectionString("Redis") ?? throw new InvalidOperationException("Redis connection string is required.");
        services.AddDbContext<HookOpsDbContext>(options => options.UseNpgsql(postgres));
        services.AddSingleton<IConnectionMultiplexer>(_ => ConnectionMultiplexer.Connect(redis));
        services.AddScoped<IEventRepository, EventRepository>(); services.AddSingleton<IEventStream, RedisEventStream>();
        services.AddScoped<ApiKeyService>();
        services.AddScoped<OutboxDispatcher>();
        services.AddScoped<IWebhookRouteProvider, WebhookRouteProvider>(); services.AddSingleton<WebhookTargetValidator>();
        services.AddSingleton<IIdempotencyStore, RedisIdempotencyStore>(); services.AddSingleton<IClock, SystemClock>();
        services.AddSingleton<RetryPolicy>(); services.AddScoped<EventProcessor>(); services.AddScoped<IngestEventHandler>();
        services.AddHttpClient<IWebhookDeliveryClient, WebhookDeliveryClient>((provider, client) =>
            client.Timeout = TimeSpan.FromSeconds(provider.GetRequiredService<IOptions<HookOpsOptions>>().Value.DeliveryTimeoutSeconds));
        services.AddOpenTelemetry().ConfigureResource(r => r.AddService(serviceName))
            .WithTracing(t => t.AddAspNetCoreInstrumentation().AddHttpClientInstrumentation().AddOtlpExporter())
            .WithMetrics(m => m.AddMeter(HookOpsMetrics.MeterName).AddAspNetCoreInstrumentation().AddHttpClientInstrumentation().AddRuntimeInstrumentation().AddOtlpExporter());
        return services;
    }
}
