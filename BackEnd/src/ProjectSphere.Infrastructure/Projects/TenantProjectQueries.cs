using Microsoft.EntityFrameworkCore;
using ProjectSphere.Application.Projects;
using ProjectSphere.Contracts.Projects;
using ProjectSphere.Infrastructure.Persistence.Tenant;

namespace ProjectSphere.Infrastructure.Projects;

public sealed class TenantProjectQueries(ITenantDbContextFactory dbContextFactory)
    : ITenantProjectQueries
{
    public async Task<IReadOnlyList<ProjectSummaryResponse>> GetProjectsAsync(
        Guid tenantId,
        Guid userId,
        IReadOnlyList<string> roles,
        CancellationToken cancellationToken = default)
    {
        await using var tenantDb = await dbContextFactory.CreateForTenantAsync(
            tenantId,
            cancellationToken);

        var isTenantAdminOrOwner = roles.Any(r =>
            r.Equals("TenantOwner", StringComparison.OrdinalIgnoreCase) ||
            r.Equals("TenantAdmin", StringComparison.OrdinalIgnoreCase));

        var query = tenantDb.Projects.AsNoTracking();

        if (!isTenantAdminOrOwner)
        {
            query = query.Where(p =>
                p.ManagerExternalUserId == userId ||
                p.Members.Any(m => m.ExternalUserId == userId));
        }

        return await query
            .OrderBy(p => p.Code)
            .Select(p => new ProjectSummaryResponse(
                p.Id,
                p.Code,
                p.Name,
                p.Status.ToString(),
                p.Priority,
                p.StartDate,
                p.EndDate))
            .ToListAsync(cancellationToken);
    }
}