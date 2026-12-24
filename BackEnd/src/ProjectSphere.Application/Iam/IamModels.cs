using ProjectSphere.Contracts.Iam;

namespace ProjectSphere.Application.Iam;

public sealed record IamResult<T>(
    bool Success,
    int StatusCode,
    string? ErrorCode,
    string? ErrorMessage,
    T? Data);

public interface ITenantIamRepository
{
    Task<bool> IsActiveTenantAdminOrOwnerAsync(
        Guid tenantId,
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<IamResult<InvitationCreatedResponse>> CreateInvitationAsync(
        Guid tenantId,
        Guid actorUserId,
        CreateInvitationRequest request,
        string correlationId,
        CancellationToken cancellationToken = default);

    Task<IamResult<TenantMemberResponse>> AcceptInvitationAsync(
        Guid userId,
        string userEmail,
        string rawToken,
        string correlationId,
        CancellationToken cancellationToken = default);

    Task<IamResult<TenantMemberResponse>> UpdateMemberAsync(
        Guid tenantId,
        Guid actorUserId,
        Guid targetUserId,
        UpdateMemberRequest request,
        string correlationId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<TenantMemberResponse>> ListMembersAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default);
}
