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
using ProjectSphere.Application.Tenancy;
using ProjectSphere.Contracts.Projects;
using ProjectSphere.Domain.Catalog;
using ProjectSphere.Domain.Tenant;
using ProjectSphere.Infrastructure.Persistence.Catalog;
using ProjectSphere.Infrastructure.Persistence.Tenant;

namespace ProjectSphere.Integration.Tests;

internal sealed class ProjectSphereTestFactory : WebApplicationFactory<Program>
{
    internal const string TestIssuer = "https://tests.projectsphere.local";

    private readonly string _catalogDbName = $"CatalogTest_{Guid.NewGuid():N}";
    private readonly HashSet<Guid> _seededTenants = [];
    private readonly object _seedLock = new();

    public Guid PlanId { get; } = Guid.NewGuid();
    public Guid UserAId { get; } = Guid.NewGuid();
    public Guid UserABId { get; } = Guid.NewGuid();
    public Guid TenantAId { get; } = Guid.NewGuid();
    public Guid TenantBId { get; } = Guid.NewGuid();
    public Guid SeededProjectId { get; } = Guid.NewGuid();
    public Guid SeededTaskId { get; } = Guid.NewGuid();
    public Guid SeededTaskStatusId { get; } = Guid.NewGuid();
    public Guid SeededExpenseCategoryId { get; } = Guid.NewGuid();
    public string SeededProjectRowVersionBase64 { get; } = Convert.ToBase64String(BitConverter.GetBytes(1L));
    public RecordingTenantDbContextFactory TenantDbFactory { get; } = new();

    internal void SetMembershipState(Guid tenantId, Guid userId, MembershipState state)
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PlatformCatalogDbContext>();

        var membership = db.TenantMemberships
            .Single(m => m.TenantId == tenantId && m.UserId == userId);

        membership.State = state;
        membership.RemovedAt = state is MembershipState.Revoked or MembershipState.Suspended
            ? DateTime.UtcNow
            : null;

        db.SaveChanges();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<PlatformCatalogDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<PlatformCatalogDbContext>>();
            services.RemoveAll<PlatformCatalogDbContext>();
            services.AddDbContext<PlatformCatalogDbContext>(o => o.UseInMemoryDatabase(_catalogDbName));

            services.RemoveAll<DbContextOptions<TenantDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<TenantDbContext>>();
            services.RemoveAll<TenantDbContext>();
            services.AddDbContext<TenantDbContext>(o => o.UseInMemoryDatabase($"TenantTemplate_{_catalogDbName}"));

            services.RemoveAll<ITenantDbContextFactory>();
            services.AddSingleton<ITenantDbContextFactory>(TenantDbFactory);

            services.RemoveAll<ITenantProjectQueries>();
            services.AddScoped<ITenantProjectQueries>(_ => new StubTenantProjectQueries(TenantDbFactory));

            var projectCommands = new InMemoryTenantProjectCommands(
                SeededProjectId, UserAId, SeededProjectRowVersionBase64);
            services.RemoveAll<ITenantProjectCommands>();
            services.AddSingleton<ITenantProjectCommands>(projectCommands);

            services.RemoveAll<ITenantDatabaseProvisioner>();
            services.AddSingleton<ITenantDatabaseProvisioner, FakeTenantDatabaseProvisioner>();


            services.AddAuthentication(options =>
                {
                    options.DefaultAuthenticateScheme = TestAuthHandler.SchemeName;
                    options.DefaultChallengeScheme = TestAuthHandler.SchemeName;
                })
                .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(
                    TestAuthHandler.SchemeName, _ => { });
        });
    }

    protected override IHost CreateHost(IHostBuilder builder)
    {
        var host = base.CreateHost(builder);
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PlatformCatalogDbContext>();
        SeedCatalog(db);
        SeedTenantData(TenantAId, recordRequest: false);
        return host;
    }

    internal void SeedTenantData(Guid tenantId, bool recordRequest = true)
    {
        lock (_seedLock)
        {
            if (!_seededTenants.Add(tenantId))
                return;

            using var db = TenantDbFactory.CreateInternal(tenantId, recordRequest);
            db.Database.EnsureCreated();

            if (!db.TaskStatuses.Any(s => s.Id == SeededTaskStatusId))
            {
                db.TaskStatuses.Add(new TaskStatusColumn
                {
                    Id = SeededTaskStatusId,
                    Name = "Todo"
                });
            }

            if (!db.ExpenseCategories.Any(c => c.Id == SeededExpenseCategoryId))
            {
                db.ExpenseCategories.Add(new ExpenseCategory
                {
                    Id = SeededExpenseCategoryId,
                    Name = "General",
                    Active = true
                });
            }

            if (!db.Projects.Any(p => p.Id == SeededProjectId))
            {
                db.Projects.Add(new Project
                {
                    Id = SeededProjectId,
                    Code = "PRJ-01",
                    Name = "Initial Project",
                    ManagerExternalUserId = UserAId,
                    StartDate = new DateOnly(2026, 1, 10),
                    EndDate = new DateOnly(2026, 6, 30),
                    Priority = 2,
                    RowVersion = BitConverter.GetBytes(1L)
                });
            }

            if (!db.Tasks.Any(t => t.Id == SeededTaskId))
            {
                db.Tasks.Add(new TaskItem
                {
                    Id = SeededTaskId,
                    ProjectId = SeededProjectId,
                    StatusId = SeededTaskStatusId,
                    Title = "Seeded Task",
                    Description = "Seeded task for timesheet integration tests",
                    AssigneeExternalUserId = UserAId,
                    Priority = 1,
                    EstimatedHours = 8m,
                    RowVersion = BitConverter.GetBytes(1L)
                });
            }

            if (db.ChangeTracker.HasChanges())
                db.SaveChanges();
        }
    }

    private void SeedCatalog(PlatformCatalogDbContext db)
    {
        var now = DateTime.UtcNow;

        db.Plans.Add(new Plan { Id = PlanId, Code = "starter", Name = "Starter", Active = true });

        db.Users.AddRange(
            new User { Id = UserAId, DisplayName = "User A", PrimaryEmail = "a@test.local", Status = UserStatus.Active, CreatedAt = now },
            new User { Id = UserABId, DisplayName = "User AB", PrimaryEmail = "ab@test.local", Status = UserStatus.Active, CreatedAt = now });

        db.ExternalIdentities.AddRange(
            new ExternalIdentity { Id = Guid.NewGuid(), UserId = UserAId, Issuer = TestIssuer, Subject = "user-a", Provider = "test" },
            new ExternalIdentity { Id = Guid.NewGuid(), UserId = UserABId, Issuer = TestIssuer, Subject = "user-ab", Provider = "test" });

        db.Tenants.AddRange(
            new Tenant { Id = TenantAId, Slug = "tenant-a", Name = "Tenant A", Status = TenantStatus.Active, OwnerUserId = UserAId, Region = "me-central1", PlanId = PlanId, CreatedAt = now, ActivatedAt = now },
            new Tenant { Id = TenantBId, Slug = "tenant-b", Name = "Tenant B", Status = TenantStatus.Active, OwnerUserId = UserABId, Region = "me-central1", PlanId = PlanId, CreatedAt = now, ActivatedAt = now });

        db.TenantDatabaseMappings.AddRange(
            new TenantDatabaseMapping { TenantId = TenantAId, DatabaseResourceId = "sql://p/Tenant_A", ServerAlias = "p", DatabaseName = "Tenant_A", Region = "me-central1", SchemaVersion = "v1", MappingVersion = 1, Status = DatabaseMappingStatus.Ready },
            new TenantDatabaseMapping { TenantId = TenantBId, DatabaseResourceId = "sql://p/Tenant_B", ServerAlias = "p", DatabaseName = "Tenant_B", Region = "me-central1", SchemaVersion = "v1", MappingVersion = 1, Status = DatabaseMappingStatus.Ready });

        db.TenantMemberships.AddRange(
            new TenantMembership { TenantId = TenantAId, UserId = UserAId, State = MembershipState.Active, JoinedAt = now },
            new TenantMembership { TenantId = TenantAId, UserId = UserABId, State = MembershipState.Active, JoinedAt = now },
            new TenantMembership { TenantId = TenantBId, UserId = UserABId, State = MembershipState.Active, JoinedAt = now });

        db.TenantRoleGrants.AddRange(
            new TenantRoleGrant { TenantId = TenantAId, UserId = UserAId, RoleCode = "TenantOwner", GrantedAt = now, GrantedBy = UserAId },
            new TenantRoleGrant { TenantId = TenantAId, UserId = UserABId, RoleCode = "Member", GrantedAt = now, GrantedBy = UserAId },
            new TenantRoleGrant { TenantId = TenantBId, UserId = UserABId, RoleCode = "TenantOwner", GrantedAt = now, GrantedBy = UserABId });

        db.SaveChanges();
    }

    internal sealed class RecordingTenantDbContextFactory : ITenantDbContextFactory
    {
        public List<Guid> RequestedTenantIds { get; } = [];

        public Task<TenantDbContext> CreateForTenantAsync(Guid tenantId, CancellationToken cancellationToken = default) =>
            Task.FromResult(CreateInternal(tenantId, recordRequest: true));

        internal TenantDbContext CreateInternal(Guid tenantId, bool recordRequest)
        {
            if (recordRequest)
                RequestedTenantIds.Add(tenantId);

            var options = new DbContextOptionsBuilder<TenantDbContext>()
                .UseInMemoryDatabase($"Tenant_{tenantId:N}")
                .Options;
            return new TenantDbContext(options);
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

    internal sealed class TestAuthHandler(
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

            var rawSubject = header[($"{SchemeName} ".Length)..].Trim();
            if (string.IsNullOrWhiteSpace(rawSubject))
                return Task.FromResult(AuthenticateResult.Fail("Missing subject"));

            var parts = rawSubject.Split('|', 2, StringSplitOptions.TrimEntries);
            var subject = parts[0];
            var hasPlatformOperatorRole = parts.Length == 2 &&
                string.Equals(parts[1], "PlatformOperator", StringComparison.OrdinalIgnoreCase);

            var claims = new List<Claim>
            {
                new("iss", TestIssuer),
                new("sub", subject),
                new(ClaimTypes.NameIdentifier, subject),
                new("name", subject)
            };

            if (hasPlatformOperatorRole)
            {
                claims.Add(new Claim("platform_role", "PlatformOperator"));
                claims.Add(new Claim("role", "PlatformOperator"));
            }

            var identity = new ClaimsIdentity(claims, SchemeName);
            var principal = new ClaimsPrincipal(identity);
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, SchemeName)));
        }
    }

    private sealed class FakeTenantDatabaseProvisioner : ITenantDatabaseProvisioner
    {
        public Task ProvisionAsync(
            Guid tenantId,
            Guid provisioningOperationId,
            string correlationId,
            CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }
}
