namespace ProjectSphere.Contracts.Identity;

public sealed record CurrentUserResponse(
    Guid UserId,
    string DisplayName,
    string PrimaryEmail,
    string Status);

public sealed record TenantMembershipSummary(
    Guid TenantId,
    string Slug,
    string Name,
    string TenantStatus,
    string Region,
    string MembershipState,
    IReadOnlyList<string> Roles);
