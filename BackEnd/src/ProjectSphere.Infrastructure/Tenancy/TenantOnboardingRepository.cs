using Microsoft.EntityFrameworkCore;
using ProjectSphere.Application.Tenancy;
using ProjectSphere.Contracts.Tenancy;
using ProjectSphere.Domain.Catalog;
using ProjectSphere.Infrastructure.Persistence.Catalog;

namespace ProjectSphere.Infrastructure.Tenancy;

public sealed class TenantOnboardingRepository(PlatformCatalogDbContext dbContext)
    : ITenantOnboardingRepository
{
    public async Task<TenantProvisioningResponse?> FindOperationByIdempotencyKeyAsync(
        string idempotencyKey,
        Guid ownerUserId,
        CancellationToken cancellationToken = default)
    {
        return await dbContext.ProvisioningOperations
            .AsNoTracking()
            .Where(op => op.IdempotencyKey == idempotencyKey)
            .Join(
                dbContext.Tenants.AsNoTracking().Where(t => t.OwnerUserId == ownerUserId),
                op => op.TenantId,
                t => t.Id,
                (op, t) => new TenantProvisioningResponse(
                    t.Id,
                    t.Slug,
                    t.Name,
                    t.Status.ToString(),
                    op.Id,
                    op.Stage.ToString(),
                    op.State.ToString(),
                    op.AttemptCount,
                    op.FailureCode,
                    op.StartedAt,
                    op.FinishedAt))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public Task<bool> SlugExistsAsync(
        string normalizedSlug,
        CancellationToken cancellationToken = default) =>
        dbContext.Tenants.AsNoTracking().AnyAsync(t => t.Slug == normalizedSlug, cancellationToken);

    public Task<Guid?> FindActivePlanIdByCodeAsync(
        string planCode,
        CancellationToken cancellationToken = default) =>
        dbContext.Plans
            .AsNoTracking()
            .Where(p => p.Code == planCode && p.Active)
            .Select(p => (Guid?)p.Id)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<TenantProvisioningResponse> CreatePendingTenantAsync(
        Guid ownerUserId,
        string normalizedSlug,
        string name,
        Guid planId,
        string region,
        string idempotencyKey,
        string correlationId,
        CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        var tenantId = Guid.NewGuid();
        var operationId = Guid.NewGuid();

        var tenant = new Tenant
        {
            Id = tenantId,
            Slug = normalizedSlug,
            Name = name,
            Status = TenantStatus.PendingProvisioning,
            OwnerUserId = ownerUserId,
            Region = region,
            PlanId = planId,
            CreatedAt = now
        };

        var operation = new ProvisioningOperation
        {
            Id = operationId,
            TenantId = tenantId,
            IdempotencyKey = idempotencyKey,
            Stage = ProvisioningStage.ReservedSlug,
            State = ProvisioningState.Pending,
            AttemptCount = 0,
            StartedAt = now
        };

        var audit = new PlatformAuditEvent
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            ActorUserId = ownerUserId,
            Action = "TENANT_PROVISIONING_REQUESTED",
            Timestamp = now,
            CorrelationId = correlationId
        };

        dbContext.Tenants.Add(tenant);
        dbContext.ProvisioningOperations.Add(operation);
        dbContext.PlatformAuditEvents.Add(audit);

        await dbContext.SaveChangesAsync(cancellationToken);

        return new TenantProvisioningResponse(
            tenant.Id,
            tenant.Slug,
            tenant.Name,
            tenant.Status.ToString(),
            operation.Id,
            operation.Stage.ToString(),
            operation.State.ToString(),
            operation.AttemptCount,
            operation.FailureCode,
            operation.StartedAt,
            operation.FinishedAt);
    }

    public async Task<TenantProvisioningResponse?> GetProvisioningStatusAsync(
        Guid tenantId,
        Guid requestingUserId,
        CancellationToken cancellationToken = default)
    {
        return await dbContext.Tenants
            .AsNoTracking()
            .Where(t => t.Id == tenantId && t.OwnerUserId == requestingUserId)
            .SelectMany(
                t => t.ProvisioningOperations
                    .OrderByDescending(op => op.StartedAt)
                    .Take(1),
                (t, op) => new TenantProvisioningResponse(
                    t.Id,
                    t.Slug,
                    t.Name,
                    t.Status.ToString(),
                    op.Id,
                    op.Stage.ToString(),
                    op.State.ToString(),
                    op.AttemptCount,
                    op.FailureCode,
                    op.StartedAt,
                    op.FinishedAt))
            .FirstOrDefaultAsync(cancellationToken);
    }
}
