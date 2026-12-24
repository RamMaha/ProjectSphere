using ProjectSphere.Contracts.Tenancy;

namespace ProjectSphere.Application.Tenancy;

public sealed record CreateTenantResult(
    bool Success,
    int StatusCode,
    string? ErrorCode,
    string? ErrorMessage,
    TenantProvisioningResponse? Data,
    bool IsReplayed = false);

public interface ITenantOnboardingRepository
{
    Task<TenantProvisioningResponse?> FindOperationByIdempotencyKeyAsync(
        string idempotencyKey,
        Guid ownerUserId,
        CancellationToken cancellationToken = default);

    Task<bool> SlugExistsAsync(
        string normalizedSlug,
        CancellationToken cancellationToken = default);

    Task<Guid?> FindActivePlanIdByCodeAsync(
        string planCode,
        CancellationToken cancellationToken = default);

    Task<TenantProvisioningResponse> CreatePendingTenantAsync(
        Guid ownerUserId,
        string normalizedSlug,
        string name,
        Guid planId,
        string region,
        string idempotencyKey,
        string correlationId,
        CancellationToken cancellationToken = default);

    Task<TenantProvisioningResponse?> GetProvisioningStatusAsync(
        Guid tenantId,
        Guid requestingUserId,
        CancellationToken cancellationToken = default);
}
