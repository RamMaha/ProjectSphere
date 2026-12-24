using ProjectSphere.Contracts.Operations;

namespace ProjectSphere.Application.Operations;

public sealed record OperationsResult<T>(
    bool Success,
    int StatusCode,
    string? ErrorCode,
    string? ErrorMessage,
    T? Data);

public interface IPlatformOperationsRepository
{
    Task<IReadOnlyList<TenantDiagnosticsResponse>> ListTenantsDiagnosticsAsync(
        CancellationToken cancellationToken = default);

    Task<TenantDiagnosticsResponse?> GetTenantDiagnosticsAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default);

    Task<OperationsResult<TenantDiagnosticsResponse>> TransitionTenantLifecycleAsync(
        Guid tenantId,
        Guid actorUserId,
        TenantLifecycleRequest request,
        string correlationId,
        CancellationToken cancellationToken = default);

    Task<OperationsResult<MigrationRunSummary>> RecordMigrationRunAsync(
        Guid tenantId,
        Guid actorUserId,
        string fromVersion,
        string toVersion,
        string state,
        string correlationId,
        CancellationToken cancellationToken = default);
}
