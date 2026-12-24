namespace ProjectSphere.Contracts.Iam;

public sealed record CreateInvitationRequest(
    string Email,
    string RoleCode = "Member",
    int ExpiresInDays = 7);

public sealed record InvitationCreatedResponse(
    Guid InvitationId,
    Guid TenantId,
    string TargetEmail,
    string RoleCode,
    string Status,
    DateTime Expiry,
    string InvitationToken); // Returned once for dev/email dispatch; only hash is stored

public sealed record AcceptInvitationRequest(
    string InvitationToken);

public sealed record UpdateMemberRequest(
    string? MembershipState,
    IReadOnlyList<string>? Roles,
    bool TransferOwnershipToUser = false);

public sealed record TenantMemberResponse(
    Guid TenantId,
    Guid UserId,
    string DisplayName,
    string PrimaryEmail,
    string MembershipState,
    IReadOnlyList<string> Roles,
    DateTime JoinedAt,
    DateTime? RemovedAt);
