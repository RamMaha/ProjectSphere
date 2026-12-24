using ProjectSphere.Contracts.Identity;

namespace ProjectSphere.Application.Identity;

public interface ICurrentIdentity
{
    bool IsAuthenticated { get; }
    string? Issuer { get; }
    string? Subject { get; }
    string? Email { get; }
    string? DisplayName { get; }
}

public interface ICatalogIdentityQueries
{
    Task<CurrentUserResponse?> FindActiveUserByExternalIdentityAsync(
        string issuer,
        string subject,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<TenantMembershipSummary>> GetActiveMembershipsAsync(
        Guid userId,
        CancellationToken cancellationToken = default);
}
