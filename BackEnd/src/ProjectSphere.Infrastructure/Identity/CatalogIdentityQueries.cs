using Microsoft.EntityFrameworkCore;
using ProjectSphere.Application.Identity;
using ProjectSphere.Contracts.Identity;
using ProjectSphere.Domain.Catalog;
using ProjectSphere.Infrastructure.Persistence.Catalog;

namespace ProjectSphere.Infrastructure.Identity;

public sealed class CatalogIdentityQueries(PlatformCatalogDbContext dbContext)
    : ICatalogIdentityQueries
{
    public async Task<CurrentUserResponse?> FindActiveUserByExternalIdentityAsync(
        string issuer,
        string subject,
        CancellationToken cancellationToken = default)
    {
        return await dbContext.ExternalIdentities
            .AsNoTracking()
            .Where(ext => ext.Issuer == issuer && ext.Subject == subject)
            .Join(
                dbContext.Users.AsNoTracking().Where(u => u.Status == UserStatus.Active),
                ext => ext.UserId,
                user => user.Id,
                (_, user) => new CurrentUserResponse(
                    user.Id,
                    user.DisplayName,
                    user.PrimaryEmail,
                    user.Status.ToString()))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<TenantMembershipSummary>> GetActiveMembershipsAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var rows = await (
            from membership in dbContext.TenantMemberships.AsNoTracking()
            join tenant in dbContext.Tenants.AsNoTracking() on membership.TenantId equals tenant.Id
            where membership.UserId == userId
                  && membership.State == MembershipState.Active
                  && tenant.Status == TenantStatus.Active
            select new
            {
                tenant.Id,
                tenant.Slug,
                tenant.Name,
                TenantStatus = tenant.Status.ToString(),
                tenant.Region,
                MembershipState = membership.State.ToString()
            }).ToListAsync(cancellationToken);

        var tenantIds = rows.Select(r => r.Id).Distinct().ToList();

        var rolesByTenant = await dbContext.TenantRoleGrants
            .AsNoTracking()
            .Where(g => g.UserId == userId && tenantIds.Contains(g.TenantId))
            .GroupBy(g => g.TenantId)
            .ToDictionaryAsync(
                g => g.Key,
                g => (IReadOnlyList<string>)g.Select(x => x.RoleCode).Distinct().OrderBy(x => x).ToList(),
                cancellationToken);

        return rows
            .OrderBy(r => r.Name)
            .Select(r => new TenantMembershipSummary(
                r.Id,
                r.Slug,
                r.Name,
                r.TenantStatus,
                r.Region,
                r.MembershipState,
                rolesByTenant.GetValueOrDefault(r.Id, [])))
            .ToList();
    }
}
