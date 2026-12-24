using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ProjectSphere.Application.Projects;
using ProjectSphere.Contracts.Projects;
using ProjectSphere.Domain.Catalog;
using ProjectSphere.Infrastructure.Persistence.Catalog;
using ProjectSphere.Infrastructure.Persistence.Tenant;
using Xunit;

namespace ProjectSphere.Integration.Tests;

public sealed class TenantIsolationApiTests
{
    private const string TestIssuer = "https://tests.projectsphere.local";

    [Fact]
    public async Task GetProjects_WithoutJwt_Returns401Unauthorized()
    {
        await using var factory = new ProjectSphereTestFactory();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("X-Tenant-Id", factory.TenantAId.ToString());

        var response = await client.GetAsync("/api/v1/projects");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task GetProjects_MissingTenantHeader_Returns400BadRequest()
    {
        await using var factory = new ProjectSphereTestFactory();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("TestBearer", "user-a");

        var response = await client.GetAsync("/api/v1/projects");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task AC01_AC02_SpoofingOtherTenantHeader_Returns403AndLogsAuditEvent()
    {
        await using var factory = new ProjectSphereTestFactory();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("TestBearer", "user-a");
        client.DefaultRequestHeaders.Add("X-Tenant-Id", factory.TenantBId.ToString());

        var response = await client.GetAsync("/api/v1/projects");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.DoesNotContain(factory.TenantDbFactory.RequestedTenantIds, id => id == factory.TenantBId);

        using var scope = factory.Services.CreateScope();
        var catalogDb = scope.ServiceProvider.GetRequiredService<PlatformCatalogDbContext>();
        var deniedAudit = await catalogDb.PlatformAuditEvents
            .AnyAsync(e => e.TenantId == factory.TenantBId && e.Action == "TENANT_CONTEXT_DENIED");
        Assert.True(deniedAudit);
    }

    [Fact]
    public async Task AC03_SwitchingActiveTenantHeader_UsesMappedContextWithoutLeakage()
    {
        await using var factory = new ProjectSphereTestFactory();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("TestBearer", "user-ab");

        client.DefaultRequestHeaders.Remove("X-Tenant-Id");
        client.DefaultRequestHeaders.Add("X-Tenant-Id", factory.TenantAId.ToString());
        var resA = await client.GetAsync("/api/v1/projects");

        client.DefaultRequestHeaders.Remove("X-Tenant-Id");
        client.DefaultRequestHeaders.Add("X-Tenant-Id", factory.TenantBId.ToString());
        var resB = await client.GetAsync("/api/v1/projects");

        Assert.Equal(HttpStatusCode.OK, resA.StatusCode);
        Assert.Equal(HttpStatusCode.OK, resB.StatusCode);
        Assert.Equal([factory.TenantAId, factory.TenantBId], factory.TenantDbFactory.RequestedTenantIds);
    }

    [Fact]
    public async Task AC07_RevokedMembershipMidSession_DeniesSubsequentRequest()
    {
        await using var factory = new ProjectSphereTestFactory();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("TestBearer", "user-ab");
        client.DefaultRequestHeaders.Add("X-Tenant-Id", factory.TenantBId.ToString());

        var beforeRevoke = await client.GetAsync("/api/v1/projects");
        Assert.Equal(HttpStatusCode.OK, beforeRevoke.StatusCode);

        factory.SetMembershipState(factory.TenantBId, factory.UserABId, MembershipState.Revoked);

        var afterRevoke = await client.GetAsync("/api/v1/projects");
        Assert.Equal(HttpStatusCode.Forbidden, afterRevoke.StatusCode);
    }

    [Fact]
    public async Task AC11_StaleRowVersionPatch_Returns409Conflict()
    {
        await using var factory = new ProjectSphereTestFactory();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("TestBearer", "user-a");
        client.DefaultRequestHeaders.Add("X-Tenant-Id", factory.TenantAId.ToString());

        var projectId = factory.SeededProjectId;
        var initialRowVersion = factory.SeededProjectRowVersionBase64;

        var firstPayload = new
        {
            name = "Updated Name v1",
            description = "First edit",
            startDate = "2026-01-10",
            endDate = "2026-06-30",
            status = "Active",
            priority = 1,
            rowVersionBase64 = initialRowVersion
        };

        var firstResponse = await client.PatchAsJsonAsync($"/api/v1/projects/{projectId}", firstPayload);
        Assert.Equal(HttpStatusCode.OK, firstResponse.StatusCode);

        var secondPayload = new
        {
            name = "Conflicting Name v2",
            description = "Stale edit",
            startDate = "2026-01-10",
            endDate = "2026-06-30",
            status = "Active",
            priority = 2,
            rowVersionBase64 = initialRowVersion
        };

        var conflictResponse = await client.PatchAsJsonAsync($"/api/v1/projects/{projectId}", secondPayload);
        Assert.Equal(HttpStatusCode.Conflict, conflictResponse.StatusCode);

        var problemJson = await conflictResponse.Content.ReadAsStringAsync();
        Assert.Contains("CONCURRENCY_CONFLICT", problemJson, StringComparison.OrdinalIgnoreCase);
    }
    private sealed class RecordingTenantDbContextFactory : ITenantDbContextFactory
    {
        public List<Guid> RequestedTenantIds { get; } = [];

        public Task<TenantDbContext> CreateForTenantAsync(Guid tenantId, CancellationToken cancellationToken = default)
        {
            RequestedTenantIds.Add(tenantId);
            var options = new DbContextOptionsBuilder<TenantDbContext>()
                .UseInMemoryDatabase($"Tenant_{tenantId:N}")
                .Options;
            return Task.FromResult(new TenantDbContext(options));
        }
    }

    private sealed class StubTenantProjectQueries(RecordingTenantDbContextFactory dbContextFactory)
        : ITenantProjectQueries
    {
        public async Task<IReadOnlyList<ProjectSummaryResponse>> GetProjectsAsync(
            Guid tenantId,
            Guid userId,
            IReadOnlyList<string> roles,
            CancellationToken cancellationToken = default)
        {
            await using var _ = await dbContextFactory.CreateForTenantAsync(tenantId, cancellationToken);
            return [];
        }
    }

    private sealed class InMemoryTenantProjectCommands : ITenantProjectCommands
    {
        private readonly Dictionary<Guid, (ProjectDetailResponse Project, int Version)> _projects;

        public InMemoryTenantProjectCommands(Guid projectId, Guid managerId, string initialRowVersionBase64)
        {
            _projects = new Dictionary<Guid, (ProjectDetailResponse, int)>
            {
                [projectId] = (
                    new ProjectDetailResponse(
                        projectId,
                        "PRJ-01",
                        "Initial Project",
                        null,
                        managerId,
                        new DateOnly(2026, 1, 10),
                        new DateOnly(2026, 6, 30),
                        "Planned",
                        2,
                        initialRowVersionBase64),
                    1)
            };
        }

        public Task<ProjectOperationResult> CreateProjectAsync(
            Guid tenantId,
            Guid actorUserId,
            IReadOnlyList<string> roles,
            CreateProjectRequest request,
            string correlationId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new ProjectOperationResult(false, 501, "NOT_IMPLEMENTED", null, null));

        public Task<ProjectOperationResult> UpdateProjectAsync(
            Guid tenantId,
            Guid projectId,
            Guid actorUserId,
            IReadOnlyList<string> roles,
            UpdateProjectRequest request,
            string correlationId,
            CancellationToken cancellationToken = default)
        {
            if (!_projects.TryGetValue(projectId, out var current))
                return Task.FromResult(new ProjectOperationResult(false, 404, "PROJECT_NOT_FOUND", "Not found.", null));

            if (!string.Equals(current.Project.RowVersionBase64, request.RowVersionBase64, StringComparison.Ordinal))
            {
                return Task.FromResult(new ProjectOperationResult(
                    false, 409, "CONCURRENCY_CONFLICT", "Stale row version.", null));
            }

            var nextVersion = current.Version + 1;
            var nextRowVersion = Convert.ToBase64String(BitConverter.GetBytes((long)nextVersion));
            var updated = current.Project with
            {
                Name = request.Name,
                Description = request.Description,
                StartDate = request.StartDate,
                EndDate = request.EndDate,
                Status = request.Status,
                Priority = request.Priority,
                RowVersionBase64 = nextRowVersion
            };

            _projects[projectId] = (updated, nextVersion);
            return Task.FromResult(new ProjectOperationResult(true, 200, null, null, updated));
        }
    }

    private sealed class TestAuthHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        public const string SchemeName = "TestBearer";

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Request.Headers.TryGetValue("Authorization", out var headerValues))
                return Task.FromResult(AuthenticateResult.NoResult());

            var header = headerValues.FirstOrDefault() ?? string.Empty;
            if (!header.StartsWith($"{SchemeName} ", StringComparison.OrdinalIgnoreCase))
                return Task.FromResult(AuthenticateResult.NoResult());

            var subject = header[($"{SchemeName} ".Length)..].Trim();
            if (string.IsNullOrWhiteSpace(subject))
                return Task.FromResult(AuthenticateResult.Fail("Missing subject"));

            var claims = new[]
            {
                new Claim("iss", TestIssuer),
                new Claim("sub", subject),
                new Claim(ClaimTypes.NameIdentifier, subject),
                new Claim("name", subject)
            };

            var identity = new ClaimsIdentity(claims, SchemeName);
            var principal = new ClaimsPrincipal(identity);
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, SchemeName)));
        }
    }
}
