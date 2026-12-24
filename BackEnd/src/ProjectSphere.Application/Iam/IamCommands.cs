using ProjectSphere.Application.Identity;
using ProjectSphere.Contracts.Iam;
using ProjectSphere.Contracts.Identity;

namespace ProjectSphere.Application.Iam;

public sealed class InviteMemberCommand(
    ICurrentIdentity currentIdentity,
    ICatalogIdentityQueries identityQueries,
    ITenantIamRepository repository)
{
    public async Task<IamResult<InvitationCreatedResponse>> ExecuteAsync(
        Guid tenantId,
        CreateInvitationRequest request,
        string correlationId,
        CancellationToken cancellationToken = default)
    {
        var actor = await ResolveActorAsync(cancellationToken);
        if (actor is null)
            return new(false, 401, "UNAUTHENTICATED", "Valid identity is required.", null);

        if (!await repository.IsActiveTenantAdminOrOwnerAsync(tenantId, actor.UserId, cancellationToken))
            return new(false, 403, "FORBIDDEN", "Only active TenantOwner or TenantAdmin can invite members.", null);

        return await repository.CreateInvitationAsync(tenantId, actor.UserId, request, correlationId, cancellationToken);
    }

    private Task<CurrentUserResponse?> ResolveActorAsync(CancellationToken ct) =>
        currentIdentity.IsAuthenticated &&
        !string.IsNullOrWhiteSpace(currentIdentity.Issuer) &&
        !string.IsNullOrWhiteSpace(currentIdentity.Subject)
            ? identityQueries.FindActiveUserByExternalIdentityAsync(currentIdentity.Issuer, currentIdentity.Subject, ct)
            : Task.FromResult<CurrentUserResponse?>(null);
}

public sealed class AcceptInvitationCommand(
    ICurrentIdentity currentIdentity,
    ICatalogIdentityQueries identityQueries,
    ITenantIamRepository repository)
{
    public async Task<IamResult<TenantMemberResponse>> ExecuteAsync(
        AcceptInvitationRequest request,
        string correlationId,
        CancellationToken cancellationToken = default)
    {
        if (!currentIdentity.IsAuthenticated ||
            string.IsNullOrWhiteSpace(currentIdentity.Issuer) ||
            string.IsNullOrWhiteSpace(currentIdentity.Subject))
            return new(false, 401, "UNAUTHENTICATED", "Valid identity is required.", null);

        var user = await identityQueries.FindActiveUserByExternalIdentityAsync(
            currentIdentity.Issuer, currentIdentity.Subject, cancellationToken);
        if (user is null)
            return new(false, 403, "USER_NOT_PROVISIONED", "No active global user found.", null);

        return await repository.AcceptInvitationAsync(
            user.UserId, user.PrimaryEmail, request.InvitationToken, correlationId, cancellationToken);
    }
}

public sealed class UpdateTenantMemberCommand(
    ICurrentIdentity currentIdentity,
    ICatalogIdentityQueries identityQueries,
    ITenantIamRepository repository)
{
    public async Task<IamResult<TenantMemberResponse>> ExecuteAsync(
        Guid tenantId,
        Guid targetUserId,
        UpdateMemberRequest request,
        string correlationId,
        CancellationToken cancellationToken = default)
    {
        if (!currentIdentity.IsAuthenticated ||
            string.IsNullOrWhiteSpace(currentIdentity.Issuer) ||
            string.IsNullOrWhiteSpace(currentIdentity.Subject))
            return new(false, 401, "UNAUTHENTICATED", "Valid identity is required.", null);

        var actor = await identityQueries.FindActiveUserByExternalIdentityAsync(
            currentIdentity.Issuer, currentIdentity.Subject, cancellationToken);
        if (actor is null)
            return new(false, 403, "USER_NOT_PROVISIONED", "No active global user found.", null);

        if (!await repository.IsActiveTenantAdminOrOwnerAsync(tenantId, actor.UserId, cancellationToken))
            return new(false, 403, "FORBIDDEN", "Only active TenantOwner or TenantAdmin can update members.", null);

        return await repository.UpdateMemberAsync(
            tenantId, actor.UserId, targetUserId, request, correlationId, cancellationToken);
    }
}
