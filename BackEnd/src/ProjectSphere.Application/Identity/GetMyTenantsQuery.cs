using ProjectSphere.Contracts.Identity;

namespace ProjectSphere.Application.Identity;

public sealed class GetMyTenantsQuery(
    ICurrentIdentity currentIdentity,
    ICatalogIdentityQueries catalogQueries)
{
    public async Task<IReadOnlyList<TenantMembershipSummary>?> ExecuteAsync(
        CancellationToken cancellationToken = default)
    {
        if (!currentIdentity.IsAuthenticated ||
            string.IsNullOrWhiteSpace(currentIdentity.Issuer) ||
            string.IsNullOrWhiteSpace(currentIdentity.Subject))
        {
            return null;
        }

        var user = await catalogQueries.FindActiveUserByExternalIdentityAsync(
            currentIdentity.Issuer,
            currentIdentity.Subject,
            cancellationToken);

        if (user is null)
        {
            return null;
        }

        return await catalogQueries.GetActiveMembershipsAsync(user.UserId, cancellationToken);
    }
}
