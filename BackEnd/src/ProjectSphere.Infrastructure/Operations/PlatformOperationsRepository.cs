using Microsoft.EntityFrameworkCore;
using ProjectSphere.Application.Operations;
using ProjectSphere.Contracts.Operations;
using ProjectSphere.Domain.Catalog;
using ProjectSphere.Infrastructure.Persistence.Catalog;

namespace ProjectSphere.Infrastructure.Operations;

public sealed class PlatformOperationsRepository(PlatformCatalogDbContext db)
    : IPlatformOperationsRepository
{
    public async Task<IReadOnlyList<TenantDiagnosticsResponse>> ListTenantsDiagnosticsAsync(
        CancellationToken cancellationToken = default)
    {
        var tenants = await db.Tenants
            .AsNoTracking()
            .Include(t => t.DatabaseMapping)
            .Include(t => t.MigrationRuns.OrderByDescending(m => m.StartedAt).Take(5))
            .OrderBy(t => t.Slug)
            .ToListAsync(cancellationToken);

        return tenants.Select(MapDiagnostics).ToList();
    }

    public async Task<TenantDiagnosticsResponse?> GetTenantDiagnosticsAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default)
    {
        var tenant = await db.Tenants
            .AsNoTracking()
            .Include(t => t.DatabaseMapping)
            .Include(t => t.MigrationRuns.OrderByDescending(m => m.StartedAt).Take(10))
            .FirstOrDefaultAsync(t => t.Id == tenantId, cancellationToken);

        return tenant is null ? null : MapDiagnostics(tenant);
    }

    public async Task<OperationsResult<TenantDiagnosticsResponse>> TransitionTenantLifecycleAsync(
        Guid tenantId,
        Guid actorUserId,
        TenantLifecycleRequest request,
        string correlationId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length < 3)
            return Fail<TenantDiagnosticsResponse>(400, "REASON_REQUIRED", "A documented reason is required for lifecycle transitions.");

        var tenant = await db.Tenants
            .Include(t => t.DatabaseMapping)
            .Include(t => t.MigrationRuns.OrderByDescending(m => m.StartedAt).Take(10))
            .FirstOrDefaultAsync(t => t.Id == tenantId, cancellationToken);

        if (tenant is null)
            return Fail<TenantDiagnosticsResponse>(404, "TENANT_NOT_FOUND", "Tenant not found.");

        var action = (request.Action ?? string.Empty).Trim().ToLowerInvariant();
        var previousStatus = tenant.Status;

        switch (action)
        {
            case "suspend":
                if (tenant.Status == TenantStatus.Offboarded)
                    return Fail<TenantDiagnosticsResponse>(409, "INVALID_TRANSITION", "Offboarded tenants cannot be suspended.");
                tenant.Status = TenantStatus.Suspended;
                break;

            case "reactivate":
                if (tenant.Status != TenantStatus.Suspended)
                    return Fail<TenantDiagnosticsResponse>(409, "INVALID_TRANSITION", "Only suspended tenants can be reactivated.");
                if (tenant.DatabaseMapping is null || tenant.DatabaseMapping.Status != DatabaseMappingStatus.Ready)
                    return Fail<TenantDiagnosticsResponse>(409, "DATABASE_NOT_READY", "Tenant database mapping is not Ready.");
                tenant.Status = TenantStatus.Active;
                tenant.ActivatedAt ??= DateTime.UtcNow;
                break;

            default:
                return Fail<TenantDiagnosticsResponse>(400, "INVALID_ACTION", "Action must be Suspend or Reactivate.");
        }

        db.PlatformAuditEvents.Add(new PlatformAuditEvent
        {
            Id = Guid.NewGuid(),
            TenantId = tenant.Id,
            ActorUserId = actorUserId,
            Action = $"TENANT_{action.ToUpperInvariant()}:{previousStatus}->{tenant.Status}",
            Timestamp = DateTime.UtcNow,
            CorrelationId = correlationId
        });

        await db.SaveChangesAsync(cancellationToken);
        return new(true, 200, null, null, MapDiagnostics(tenant));
    }

    public async Task<OperationsResult<MigrationRunSummary>> RecordMigrationRunAsync(
        Guid tenantId,
        Guid actorUserId,
        string fromVersion,
        string toVersion,
        string state,
        string correlationId,
        CancellationToken cancellationToken = default)
    {
        if (!Enum.TryParse<MigrationRunState>(state, ignoreCase: true, out var parsedState))
            return Fail<MigrationRunSummary>(400, "INVALID_STATE", "Invalid migration run state.");

        var tenant = await db.Tenants
            .Include(t => t.DatabaseMapping)
            .FirstOrDefaultAsync(t => t.Id == tenantId, cancellationToken);

        if (tenant is null)
            return Fail<MigrationRunSummary>(404, "TENANT_NOT_FOUND", "Tenant not found.");

        var now = DateTime.UtcNow;
        var run = new MigrationRun
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            FromVersion = fromVersion,
            ToVersion = toVersion,
            State = parsedState,
            StartedAt = now,
            FinishedAt = parsedState is MigrationRunState.Succeeded or MigrationRunState.Failed or MigrationRunState.RolledBack
                ? now
                : null
        };

        if (parsedState == MigrationRunState.Succeeded && tenant.DatabaseMapping is not null)
        {
            tenant.DatabaseMapping.SchemaVersion = toVersion;
            tenant.DatabaseMapping.Status = DatabaseMappingStatus.Ready;
        }
        else if (parsedState == MigrationRunState.Failed && tenant.DatabaseMapping is not null)
        {
            tenant.DatabaseMapping.Status = DatabaseMappingStatus.Failed;
        }

        db.MigrationRuns.Add(run);
        db.PlatformAuditEvents.Add(new PlatformAuditEvent
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            ActorUserId = actorUserId,
            Action = $"MIGRATION_RUN_{parsedState.ToString().ToUpperInvariant()}:{fromVersion}->{toVersion}",
            Timestamp = now,
            CorrelationId = correlationId
        });

        await db.SaveChangesAsync(cancellationToken);

        return new(true, 201, null, null, new MigrationRunSummary(
            run.Id, run.FromVersion, run.ToVersion, run.State.ToString(), run.StartedAt, run.FinishedAt));
    }

    private static TenantDiagnosticsResponse MapDiagnostics(Tenant t) =>
        new(
            t.Id,
            t.Slug,
            t.Name,
            t.Status.ToString(),
            t.Region,
            t.DatabaseMapping?.DatabaseResourceId,
            t.DatabaseMapping?.ServerAlias,
            t.DatabaseMapping?.DatabaseName,
            t.DatabaseMapping?.Status.ToString(),
            t.DatabaseMapping?.MappingVersion ?? 0,
            t.DatabaseMapping?.SchemaVersion,
            t.MigrationRuns
                .OrderByDescending(m => m.StartedAt)
                .Select(m => new MigrationRunSummary(
                    m.Id, m.FromVersion, m.ToVersion, m.State.ToString(), m.StartedAt, m.FinishedAt))
                .ToList());

    private static OperationsResult<T> Fail<T>(int status, string code, string msg) =>
        new(false, status, code, msg, default);
}
