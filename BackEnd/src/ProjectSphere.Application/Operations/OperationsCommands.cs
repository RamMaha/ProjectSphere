using ProjectSphere.Contracts.Operations;

namespace ProjectSphere.Application.Operations;

public sealed class TransitionTenantLifecycleCommand(
    IPlatformOperationsRepository repository)
{
    public Task<OperationsResult<TenantDiagnosticsResponse>> ExecuteAsync(
        Guid tenantId,
        Guid actorUserId,
        TenantLifecycleRequest request,
        string correlationId,
        CancellationToken cancellationToken = default) =>
        repository.TransitionTenantLifecycleAsync(
            tenantId, actorUserId, request, correlationId, cancellationToken);
}

public sealed class GetTenantDiagnosticsQuery(
    IPlatformOperationsRepository repository)
{
    public Task<TenantDiagnosticsResponse?> ExecuteAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default) =>
        repository.GetTenantDiagnosticsAsync(tenantId, cancellationToken);
}
