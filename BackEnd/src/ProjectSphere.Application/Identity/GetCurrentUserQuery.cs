using ProjectSphere.Contracts.Identity;

namespace ProjectSphere.Application.Identity;

public sealed class GetCurrentUserQuery(
    ICurrentIdentity currentIdentity,
    ICatalogIdentityQueries catalogQueries)
{
    public async Task<CurrentUserResponse?> ExecuteAsync(CancellationToken cancellationToken = default)
    {
        if (!currentIdentity.IsAuthenticated ||
            string.IsNullOrWhiteSpace(currentIdentity.Issuer) ||
            string.IsNullOrWhiteSpace(currentIdentity.Subject))
        {
            return null;
        }

        return await catalogQueries.FindActiveUserByExternalIdentityAsync(
            currentIdentity.Issuer,
            currentIdentity.Subject,
            cancellationToken);
    }
}
