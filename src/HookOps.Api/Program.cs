using HookOps.Application.Events;
using HookOps.Contracts.Events;
using HookOps.Infrastructure;
using HookOps.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Serilog;
using System.Threading.RateLimiting;
using HookOps.Domain.Events;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using HookOps.Infrastructure.Delivery;

Log.Logger = new LoggerConfiguration().WriteTo.Console().CreateBootstrapLogger();
try
{
    var builder = WebApplication.CreateBuilder(args);
    builder.Host.UseSerilog((context, configuration) => configuration.ReadFrom.Configuration(context.Configuration));
    builder.Services.AddProblemDetails();
    builder.Services.AddHookOpsInfrastructure(builder.Configuration, "HookOps.Api");
    builder.Services.AddHostedService<OutboxPublisher>();
    var redis = builder.Configuration.GetConnectionString("Redis")!;
    var postgres = builder.Configuration.GetConnectionString("PostgreSql")!;
    builder.Services.AddHealthChecks().AddRedis(redis).AddNpgSql(postgres);
    builder.Services.AddRateLimiter(options =>
    {
        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        options.AddPolicy("events", context => RateLimitPartition.GetFixedWindowLimiter(
            context.Request.Headers["X-Api-Key"].ToString(), _ => new FixedWindowRateLimiterOptions
            { PermitLimit = 100, Window = TimeSpan.FromMinutes(1), QueueLimit = 0, AutoReplenishment = true }));
    });
    var app = builder.Build();
    app.UseExceptionHandler(); app.UseSerilogRequestLogging(); app.UseStaticFiles(); app.UseRateLimiter();
    app.Use(async (context, next) =>
    {
        if (context.Request.Path.StartsWithSegments("/health")) { await next(); return; }
        var rawKey = context.Request.Headers["X-Api-Key"].ToString();
        if (!await context.RequestServices.GetRequiredService<ApiKeyService>().IsValidAsync(rawKey, context.RequestAborted))
        { context.Response.StatusCode = StatusCodes.Status401Unauthorized; await context.Response.WriteAsJsonAsync(new { error = "A valid X-Api-Key header is required." }); return; }
        await next();
    });
    app.MapPost("/api/events", async (IngestEventRequest request, IngestEventHandler handler, CancellationToken ct) =>
    {
        var errors = EventRequestValidator.Validate(request);
        if (errors.Count > 0) return Results.ValidationProblem(errors);
        var response = await handler.HandleAsync(request, ct);
        return Results.Accepted($"/api/events/{response.EventId}", response);
    }).WithName("IngestEvent").RequireRateLimiting("events");
    app.MapGet("/api/events/{id:guid}", async (Guid id, HookOpsDbContext db, CancellationToken ct) =>
    {
        var value = await db.Events.AsNoTracking().Where(x => x.Id == id)
            .Select(x => new { eventId = x.Id, x.EventType, status = x.Status.ToString(), x.CreatedAt, x.CompletedAt,
                attempts = x.DeliveryAttempts.OrderBy(a => a.AttemptNumber).Select(a => new { a.AttemptNumber, a.StartedAt, a.CompletedAt, a.StatusCode, a.Succeeded, a.Error }) }).SingleOrDefaultAsync(ct);
        return value is null ? Results.NotFound() : Results.Ok(value);
    });
    app.MapGet("/api/operations/summary", async (HookOpsDbContext db, CancellationToken ct) =>
    {
        var statuses = await db.Events.AsNoTracking().GroupBy(x => x.Status).Select(g => new { status = g.Key.ToString(), count = g.Count() }).ToListAsync(ct);
        var unpublished = await db.OutboxMessages.AsNoTracking().CountAsync(x => x.PublishedAt == null, ct);
        var attempts = await db.DeliveryAttempts.AsNoTracking().CountAsync(ct);
        return Results.Ok(new { statuses, unpublishedOutboxMessages = unpublished, deliveryAttempts = attempts });
    });
    app.MapGet("/api/api-keys", async (HookOpsDbContext db, CancellationToken ct) => Results.Ok(await db.ApiKeys.AsNoTracking()
        .OrderBy(x => x.Name).Select(x => new { x.Id, x.Name, x.CreatedAt, x.IsActive }).ToListAsync(ct)));
    app.MapPost("/api/api-keys", async (CreateApiKeyRequest request, HookOpsDbContext db, CancellationToken ct) =>
    {
        if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Length > 200) return Results.ValidationProblem(new Dictionary<string, string[]> { ["name"] = ["Name is required and must not exceed 200 characters."] });
        var rawKey = $"hko_{Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)).ToLowerInvariant()}";
        var key = new ApiKey(Guid.NewGuid(), request.Name.Trim(), ApiKeyService.Hash(rawKey), DateTimeOffset.UtcNow);
        db.ApiKeys.Add(key); await db.SaveChangesAsync(ct); return Results.Created($"/api/api-keys/{key.Id}", new { key.Id, key.Name, apiKey = rawKey });
    });
    app.MapDelete("/api/api-keys/{id:guid}", async (Guid id, HookOpsDbContext db, CancellationToken ct) =>
    {
        var key = await db.ApiKeys.SingleOrDefaultAsync(x => x.Id == id, ct); if (key is null) return Results.NotFound();
        key.Revoke(); await db.SaveChangesAsync(ct); return Results.NoContent();
    });
    app.MapGet("/api/webhook-routes", async (HookOpsDbContext db, CancellationToken ct) => Results.Ok(await db.WebhookRoutes.AsNoTracking()
        .OrderBy(x => x.EventType).Select(x => new { x.Id, x.EventType, x.Url, x.CreatedAt, x.IsActive }).ToListAsync(ct)));
    app.MapPost("/api/webhook-routes", async (CreateWebhookRouteRequest request, HookOpsDbContext db, WebhookTargetValidator validator, CancellationToken ct) =>
    {
        if (string.IsNullOrWhiteSpace(request.EventType) || request.EventType.Length > 200) return Results.ValidationProblem(new Dictionary<string, string[]> { ["eventType"] = ["Event type is required and must not exceed 200 characters."] });
        try { validator.Validate(request.Url); } catch (InvalidOperationException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["url"] = [ex.Message] }); }
        var normalizedType = request.EventType.Trim(); if (await db.WebhookRoutes.AnyAsync(x => x.EventType == normalizedType, ct)) return Results.Conflict(new { error = "A route for this event type already exists." });
        var route = new WebhookRoute(Guid.NewGuid(), normalizedType, request.Url, DateTimeOffset.UtcNow); db.WebhookRoutes.Add(route); await db.SaveChangesAsync(ct);
        return Results.Created($"/api/webhook-routes/{route.Id}", new { route.Id, route.EventType, route.Url });
    });
    app.MapDelete("/api/webhook-routes/{id:guid}", async (Guid id, HookOpsDbContext db, CancellationToken ct) =>
    {
        var route = await db.WebhookRoutes.SingleOrDefaultAsync(x => x.Id == id, ct); if (route is null) return Results.NotFound();
        route.Disable(); await db.SaveChangesAsync(ct); return Results.NoContent();
    });
    app.MapHealthChecks("/health");
    if (!app.Environment.IsEnvironment("Testing"))
    {
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<HookOpsDbContext>();
        await db.Database.MigrateAsync();
        var options = scope.ServiceProvider.GetRequiredService<IOptions<HookOpsOptions>>().Value;
        var keyHash = ApiKeyService.Hash(options.BootstrapApiKey);
        if (!await db.ApiKeys.AnyAsync(x => x.KeyHash == keyHash))
        { db.ApiKeys.Add(new ApiKey(Guid.NewGuid(), "bootstrap", keyHash, DateTimeOffset.UtcNow)); await db.SaveChangesAsync(); }
        if (!await db.WebhookRoutes.AnyAsync(x => x.EventType == "*"))
        { db.WebhookRoutes.Add(new WebhookRoute(Guid.NewGuid(), "*", options.WebhookUrl, DateTimeOffset.UtcNow)); await db.SaveChangesAsync(); }
    }
    app.Run();
}
catch (Exception ex) { Log.Fatal(ex, "API terminated unexpectedly"); }
finally { await Log.CloseAndFlushAsync(); }

public partial class Program;
public sealed record CreateApiKeyRequest(string Name);
public sealed record CreateWebhookRouteRequest(string EventType, string Url);
