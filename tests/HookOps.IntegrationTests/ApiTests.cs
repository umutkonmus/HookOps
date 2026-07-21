using System.Net;
using System.Net.Http.Json;
using HookOps.Domain.Events;
using HookOps.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace HookOps.IntegrationTests;

public sealed class ApiTests : IClassFixture<ApiFactory>
{
    private readonly HttpClient _client;
    public ApiTests(ApiFactory factory) => _client = factory.CreateClient();
    [Fact]
    public async Task Events_RejectMissingApiKey()
    { using var response = await _client.GetAsync($"/api/events/{Guid.NewGuid()}"); Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode); }
    [Fact]
    public async Task IngestEvent_ReturnsValidationProblem_ForInvalidRequest()
    {
        using var request = Authorized(HttpMethod.Post, "/api/events", JsonContent.Create(new { eventType = "", payload = new { } }));
        using var response = await _client.SendAsync(request); Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
    [Fact]
    public async Task IngestEvent_PersistsEventAndOutbox()
    {
        using var request = Authorized(HttpMethod.Post, "/api/events", JsonContent.Create(new { eventType = "test.created", payload = new { id = 1 } }));
        using var response = await _client.SendAsync(request); Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<AcceptedResponse>(); Assert.NotNull(body);
        using var statusRequest = Authorized(HttpMethod.Get, $"/api/events/{body.EventId}"); using var status = await _client.SendAsync(statusRequest);
        Assert.Equal(HttpStatusCode.OK, status.StatusCode);
    }
    [Fact]
    public async Task GetEvent_ReturnsNotFound()
    { using var request = Authorized(HttpMethod.Get, $"/api/events/{Guid.NewGuid()}"); using var response = await _client.SendAsync(request); Assert.Equal(HttpStatusCode.NotFound, response.StatusCode); }
    [Fact]
    public async Task ApiKey_CanBeCreatedListedAndRevoked()
    {
        using var create = Authorized(HttpMethod.Post, "/api/api-keys", JsonContent.Create(new { name = "automation" })); using var created = await _client.SendAsync(create);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode); var body = await created.Content.ReadFromJsonAsync<CreatedKey>(); Assert.NotNull(body); Assert.StartsWith("hko_", body.ApiKey);
        using var list = Authorized(HttpMethod.Get, "/api/api-keys"); using var listed = await _client.SendAsync(list); Assert.Equal(HttpStatusCode.OK, listed.StatusCode);
        using var revoke = Authorized(HttpMethod.Delete, $"/api/api-keys/{body.Id}"); using var revoked = await _client.SendAsync(revoke); Assert.Equal(HttpStatusCode.NoContent, revoked.StatusCode);
    }
    [Fact]
    public async Task ApiKey_RejectsInvalidNameAndUnknownRevoke()
    {
        using var create = Authorized(HttpMethod.Post, "/api/api-keys", JsonContent.Create(new { name = "" })); using var created = await _client.SendAsync(create); Assert.Equal(HttpStatusCode.BadRequest, created.StatusCode);
        using var revoke = Authorized(HttpMethod.Delete, $"/api/api-keys/{Guid.NewGuid()}"); using var revoked = await _client.SendAsync(revoke); Assert.Equal(HttpStatusCode.NotFound, revoked.StatusCode);
    }
    [Fact]
    public async Task OperationsSummary_ReturnsCounts()
    { using var request = Authorized(HttpMethod.Get, "/api/operations/summary"); using var response = await _client.SendAsync(request); Assert.Equal(HttpStatusCode.OK, response.StatusCode); }
    [Fact]
    public async Task WebhookRoute_CanBeCreatedListedAndDisabled()
    {
        var eventType = $"route.{Guid.NewGuid():N}"; using var create = Authorized(HttpMethod.Post, "/api/webhook-routes", JsonContent.Create(new { eventType, url = "https://webhook/test" }));
        using var created = await _client.SendAsync(create); Assert.Equal(HttpStatusCode.Created, created.StatusCode); var route = await created.Content.ReadFromJsonAsync<CreatedRoute>(); Assert.NotNull(route);
        using var duplicate = Authorized(HttpMethod.Post, "/api/webhook-routes", JsonContent.Create(new { eventType, url = "https://webhook/test" })); using var conflict = await _client.SendAsync(duplicate); Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        using var list = Authorized(HttpMethod.Get, "/api/webhook-routes"); using var listed = await _client.SendAsync(list); Assert.Equal(HttpStatusCode.OK, listed.StatusCode);
        using var disable = Authorized(HttpMethod.Delete, $"/api/webhook-routes/{route.Id}"); using var disabled = await _client.SendAsync(disable); Assert.Equal(HttpStatusCode.NoContent, disabled.StatusCode);
    }
    [Fact]
    public async Task WebhookRoute_RejectsInvalidInputAndUnknownDelete()
    {
        using var create = Authorized(HttpMethod.Post, "/api/webhook-routes", JsonContent.Create(new { eventType = "", url = "relative" })); using var invalid = await _client.SendAsync(create); Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        using var remove = Authorized(HttpMethod.Delete, $"/api/webhook-routes/{Guid.NewGuid()}"); using var missing = await _client.SendAsync(remove); Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }
    private static HttpRequestMessage Authorized(HttpMethod method, string path, HttpContent? content = null)
    { var request = new HttpRequestMessage(method, path) { Content = content }; request.Headers.Add("X-Api-Key", ApiFactory.ApiKey); return request; }
    private sealed record AcceptedResponse(Guid EventId, string Status);
    private sealed record CreatedKey(Guid Id, string Name, string ApiKey);
    private sealed record CreatedRoute(Guid Id, string EventType, string Url);
}

public sealed class ApiFactory : WebApplicationFactory<Program>
{
    public const string ApiKey = "integration-key";
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<HookOpsDbContext>>(); services.RemoveAll<HookOpsDbContext>();
            services.RemoveAll<IDbContextOptionsConfiguration<HookOpsDbContext>>();
            services.AddDbContext<HookOpsDbContext>(options => options.UseInMemoryDatabase("hookops-tests"));
            services.RemoveAll<IHostedService>();
        });
    }
    protected override IHost CreateHost(IHostBuilder builder)
    {
        var host = base.CreateHost(builder); using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HookOpsDbContext>();
        db.ApiKeys.Add(new ApiKey(Guid.NewGuid(), "integration", ApiKeyService.Hash(ApiKey), DateTimeOffset.UtcNow)); db.SaveChanges();
        return host;
    }
}
