using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ProjectSphere.Application.Operations;
using ProjectSphere.Contracts.Operations;
using Xunit;

namespace ProjectSphere.Integration.Tests;

public sealed class PlatformEndpointAuthorizationTests
{
    public static TheoryData<string, string> PlatformEndpoints => new()
    {
        { "GET", "/api/v1/platform/tenants" },
        { "GET", $"/api/v1/platform/tenants/{Guid.NewGuid()}/diagnostics" }
    };

    [Theory]
    [MemberData(nameof(PlatformEndpoints))]
    public async Task PlatformRoutes_WithoutTenantHeader_DoNotReturn400_AndDenyNonOperator(string method, string path)
    {
        await using var factory = new PlatformTestFactory();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        // Explicitly omit X-Tenant-Id and authenticate as a regular tenant user
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            ProjectSphereTestFactory.TestAuthHandler.SchemeName, "user-a");

        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        var response = await client.SendAsync(request);

        Assert.NotEqual(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(factory.TenantDbFactory.RequestedTenantIds);
    }

    [Fact]
    public async Task PlatformTenants_WithoutTenantHeader_AllowsPlatformOperator()
    {
        await using var factory = new PlatformTestFactory();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            ProjectSphereTestFactory.TestAuthHandler.SchemeName, "ops-user|PlatformOperator");

        var response = await client.GetAsync("/api/v1/platform/tenants");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(factory.TenantDbFactory.RequestedTenantIds);
    }

    [Fact]
    public async Task PlatformLifecyclePost_WithoutTenantHeader_Returns403ForNonOperator()
    {
        await using var factory = new PlatformTestFactory();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        // Omit X-Tenant-Id so middleware exemption is verified alongside PlatformOperatorOnly
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            ProjectSphereTestFactory.TestAuthHandler.SchemeName, "user-a");

        var payload = new
        {
            action = "Suspend",
            reason = "Unauthorized test transition"
        };

        var response = await client.PostAsJsonAsync(
            $"/api/v1/platform/tenants/{factory.TenantAId}/lifecycle",
            payload);

        Assert.NotEqual(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(factory.TenantDbFactory.RequestedTenantIds);
    }

    private sealed class PlatformTestFactory : IAsyncDisposable
    {
        private readonly ProjectSphereTestFactory _inner = new();
        private readonly WebApplicationFactory<Program> _factory;

        public PlatformTestFactory()
        {
            _factory = _inner.WithWebHostBuilder(builder =>
            {
                builder.ConfigureServices(services =>
                {
                    services.RemoveAll<IPlatformOperationsRepository>();
                    services.AddScoped<IPlatformOperationsRepository, StubPlatformOperationsRepository>();
                });
            });
        }

        public Guid TenantAId => _inner.TenantAId;
        public ProjectSphereTestFactory.RecordingTenantDbContextFactory TenantDbFactory => _inner.TenantDbFactory;

        public HttpClient CreateClient(WebApplicationFactoryClientOptions options) =>
            _factory.CreateClient(options);

        public async ValueTask DisposeAsync()
        {
            await _factory.DisposeAsync();
            await _inner.DisposeAsync();
        }
    }

    private sealed class StubPlatformOperationsRepository : IPlatformOperationsRepository
    {
        public Task<IReadOnlyList<TenantDiagnosticsResponse>> ListTenantsDiagnosticsAsync(
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<TenantDiagnosticsResponse>>([]);

        public Task<TenantDiagnosticsResponse?> GetTenantDiagnosticsAsync(
            Guid tenantId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<TenantDiagnosticsResponse?>(null);

        public Task<OperationsResult<TenantDiagnosticsResponse>> TransitionTenantLifecycleAsync(
            Guid tenantId,
            Guid actorUserId,
            TenantLifecycleRequest request,
            string correlationId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new OperationsResult<TenantDiagnosticsResponse>(
                false, 501, "NOT_IMPLEMENTED", "Not implemented in test stub.", null));

        public Task<OperationsResult<MigrationRunSummary>> RecordMigrationRunAsync(
            Guid tenantId,
            Guid actorUserId,
            string schemaVersion,
            string status,
            string summary,
            string correlationId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new OperationsResult<MigrationRunSummary>(
                false, 501, "NOT_IMPLEMENTED", "Not implemented in test stub.", null));
    }

   }
