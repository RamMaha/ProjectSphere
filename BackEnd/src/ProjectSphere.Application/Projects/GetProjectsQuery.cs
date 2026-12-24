using ProjectSphere.Application.Tenancy;
using ProjectSphere.Contracts.Projects;

namespace ProjectSphere.Application.Projects;

public interface ITenantProjectQueries
{
    Task<IReadOnlyList<ProjectSummaryResponse>> GetProjectsAsync(
        Guid tenantId,
        Guid userId,
        IReadOnlyList<string> roles,
        CancellationToken cancellationToken = default);
}

public sealed class GetProjectsQuery(
    ITenantContext tenantContext,
    ITenantProjectQueries projectQueries)
{
    public async Task<IReadOnlyList<ProjectSummaryResponse>?> ExecuteAsync(
        CancellationToken cancellationToken = default)
    {
        if (!tenantContext.IsResolved || tenantContext.Current is null)
        {
            return null;
        }

        var current = tenantContext.Current;
        return await projectQueries.GetProjectsAsync(
            current.TenantId,
            current.UserId,
            current.Roles,
            cancellationToken);
    }
}