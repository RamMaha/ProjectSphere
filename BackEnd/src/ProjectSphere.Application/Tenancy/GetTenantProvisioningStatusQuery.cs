using ProjectSphere.Application.Identity;
using ProjectSphere.Contracts.Tenancy;

namespace ProjectSphere.Application.Tenancy;

public sealed class GetTenantProvisioningStatusQuery(
    ICurrentIdentity currentIdentity,
    ICatalogIdentityQueries identityQueries,
    ITenantOnboardingRepository repository)
{
    public async Task<TenantProvisioningResponse?> ExecuteAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default)
    {
        if (!currentIdentity.IsAuthenticated ||
            string.IsNullOrWhiteSpace(currentIdentity.Issuer) ||
            string.IsNullOrWhiteSpace(currentIdentity.Subject))
        {
            return null;
        }

        var user = await identityQueries.FindActiveUserByExternalIdentityAsync(
            currentIdentity.Issuer,
            currentIdentity.Subject,
            cancellationToken);

        if (user is null)
        {
            return null;
        }

        return await repository.GetProvisioningStatusAsync(tenantId, user.UserId, cancellationToken);
    }
}
