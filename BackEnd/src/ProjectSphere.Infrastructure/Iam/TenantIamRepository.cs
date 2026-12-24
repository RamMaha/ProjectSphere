using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using ProjectSphere.Application.Iam;
using ProjectSphere.Contracts.Iam;
using ProjectSphere.Domain.Catalog;
using ProjectSphere.Infrastructure.Persistence.Catalog;

namespace ProjectSphere.Infrastructure.Iam;

public sealed class TenantIamRepository(PlatformCatalogDbContext db) : ITenantIamRepository
{
    private static readonly HashSet<string> AllowedRoles =
    [
        "TenantOwner",
        "TenantAdmin",
        "ProjectManager",
        "TeamLead",
        "Member",
        "Viewer"
    ];

    public async Task<bool> IsActiveTenantAdminOrOwnerAsync(
        Guid tenantId,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var activeMembership = await db.TenantMemberships.AsNoTracking()
            .AnyAsync(m => m.TenantId == tenantId && m.UserId == userId && m.State == MembershipState.Active, cancellationToken);

        if (!activeMembership)
            return false;

        return await db.TenantRoleGrants.AsNoTracking()
            .AnyAsync(g => g.TenantId == tenantId
                           && g.UserId == userId
                           && (g.RoleCode == "TenantOwner" || g.RoleCode == "TenantAdmin"), cancellationToken);
    }

    public async Task<IamResult<InvitationCreatedResponse>> CreateInvitationAsync(
        Guid tenantId,
        Guid actorUserId,
        CreateInvitationRequest request,
        string correlationId,
        CancellationToken cancellationToken = default)
    {
        var email = (request.Email ?? string.Empty).Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(email) || !email.Contains('@'))
            return Fail<InvitationCreatedResponse>(400, "INVALID_EMAIL", "A valid email is required.");

        var roleCode = string.IsNullOrWhiteSpace(request.RoleCode) ? "Member" : request.RoleCode.Trim();
        if (!AllowedRoles.Contains(roleCode))
            return Fail<InvitationCreatedResponse>(400, "INVALID_ROLE", $"Role '{roleCode}' is not valid.");

        var tenant = await db.Tenants.FirstOrDefaultAsync(t => t.Id == tenantId && t.Status == TenantStatus.Active, cancellationToken);
        if (tenant is null)
            return Fail<InvitationCreatedResponse>(404, "TENANT_NOT_FOUND", "Active tenant not found.");

        var rawToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .Replace('+', '-').Replace('/', '_').TrimEnd('=');
        var tokenHash = ComputeSha256(rawToken);
        var expiry = DateTime.UtcNow.AddDays(Math.Clamp(request.ExpiresInDays, 1, 30));

        var invitation = new Invitation
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            TargetEmail = email,
            TokenHash = tokenHash,
            Expiry = expiry,
            Status = InvitationStatus.Pending,
            InvitedBy = actorUserId
        };

        // Store the intended role in an audit event so acceptance can grant it cleanly
        db.Invitations.Add(invitation);
        db.PlatformAuditEvents.Add(new PlatformAuditEvent
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            ActorUserId = actorUserId,
            Action = $"INVITATION_CREATED:{roleCode}:{email}",
            Timestamp = DateTime.UtcNow,
            CorrelationId = correlationId
        });

        await db.SaveChangesAsync(cancellationToken);

        return new(true, 201, null, null, new InvitationCreatedResponse(
            invitation.Id, tenantId, email, roleCode, invitation.Status.ToString(), expiry, rawToken));
    }

    public async Task<IamResult<TenantMemberResponse>> AcceptInvitationAsync(
        Guid userId,
        string userEmail,
        string rawToken,
        string correlationId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(rawToken))
            return Fail<TenantMemberResponse>(400, "INVALID_TOKEN", "Invitation token is required.");

        var tokenHash = ComputeSha256(rawToken.Trim());
        var invitation = await db.Invitations
            .Include(i => i.Tenant)
            .FirstOrDefaultAsync(i => i.TokenHash == tokenHash, cancellationToken);

        if (invitation is null)
            return Fail<TenantMemberResponse>(404, "INVITATION_NOT_FOUND", "Invitation not found.");

        if (invitation.Status != InvitationStatus.Pending)
            return Fail<TenantMemberResponse>(409, "INVITATION_ALREADY_USED", "Invitation is no longer pending.");

        if (invitation.Expiry <= DateTime.UtcNow)
        {
            invitation.Status = InvitationStatus.Expired;
            await db.SaveChangesAsync(cancellationToken);
            return Fail<TenantMemberResponse>(410, "INVITATION_EXPIRED", "Invitation has expired.");
        }

        if (!string.Equals(invitation.TargetEmail, userEmail.Trim(), StringComparison.OrdinalIgnoreCase))
            return Fail<TenantMemberResponse>(403, "EMAIL_MISMATCH", "Invitation email does not match authenticated user.");

        invitation.Status = InvitationStatus.Accepted;

        var membership = await db.TenantMemberships
            .FirstOrDefaultAsync(m => m.TenantId == invitation.TenantId && m.UserId == userId, cancellationToken);

        if (membership is null)
        {
            membership = new TenantMembership
            {
                TenantId = invitation.TenantId,
                UserId = userId,
                State = MembershipState.Active,
                JoinedAt = DateTime.UtcNow
            };
            db.TenantMemberships.Add(membership);
        }
        else
        {
            membership.State = MembershipState.Active;
            membership.RemovedAt = null;
        }

        var roleExists = await db.TenantRoleGrants.AnyAsync(
            g => g.TenantId == invitation.TenantId && g.UserId == userId && g.RoleCode == "Member",
            cancellationToken);

        if (!roleExists)
        {
            db.TenantRoleGrants.Add(new TenantRoleGrant
            {
                TenantId = invitation.TenantId,
                UserId = userId,
                RoleCode = "Member",
                GrantedAt = DateTime.UtcNow,
                GrantedBy = invitation.InvitedBy
            });
        }

        db.PlatformAuditEvents.Add(new PlatformAuditEvent
        {
            Id = Guid.NewGuid(),
            TenantId = invitation.TenantId,
            ActorUserId = userId,
            Action = "INVITATION_ACCEPTED",
            Timestamp = DateTime.UtcNow,
            CorrelationId = correlationId
        });

        await db.SaveChangesAsync(cancellationToken);

        var user = await db.Users.AsNoTracking().FirstAsync(u => u.Id == userId, cancellationToken);
        var roles = await db.TenantRoleGrants.AsNoTracking()
            .Where(g => g.TenantId == invitation.TenantId && g.UserId == userId)
            .Select(g => g.RoleCode).Distinct().OrderBy(r => r).ToListAsync(cancellationToken);

        return new(true, 200, null, null, new TenantMemberResponse(
            invitation.TenantId, user.Id, user.DisplayName, user.PrimaryEmail,
            membership.State.ToString(), roles, membership.JoinedAt, membership.RemovedAt));
    }

    public async Task<IamResult<TenantMemberResponse>> UpdateMemberAsync(
        Guid tenantId,
        Guid actorUserId,
        Guid targetUserId,
        UpdateMemberRequest request,
        string correlationId,
        CancellationToken cancellationToken = default)
    {
        var membership = await db.TenantMemberships
            .FirstOrDefaultAsync(m => m.TenantId == tenantId && m.UserId == targetUserId, cancellationToken);

        if (membership is null)
            return Fail<TenantMemberResponse>(404, "MEMBER_NOT_FOUND", "Membership not found.");

        MembershipState? nextState = null;
        if (!string.IsNullOrWhiteSpace(request.MembershipState))
        {
            if (!Enum.TryParse<MembershipState>(request.MembershipState, ignoreCase: true, out var parsed))
                return Fail<TenantMemberResponse>(400, "INVALID_STATE", "Invalid membership state.");
            nextState = parsed;
        }

        var existingGrants = await db.TenantRoleGrants
            .Where(g => g.TenantId == tenantId && g.UserId == targetUserId)
            .ToListAsync(cancellationToken);

        var currentlyOwner = existingGrants.Any(g => g.RoleCode == "TenantOwner") && membership.State == MembershipState.Active;
        var willRevokeOrLeave = nextState is MembershipState.Revoked or MembershipState.Suspended;

        IReadOnlyList<string>? normalizedRoles = null;
        if (request.Roles is not null)
        {
            var invalid = request.Roles.Where(r => !AllowedRoles.Contains(r)).ToList();
            if (invalid.Count > 0)
                return Fail<TenantMemberResponse>(400, "INVALID_ROLE", $"Invalid roles: {string.Join(", ", invalid)}");
            normalizedRoles = request.Roles.Distinct().ToList();
        }

        var willLoseOwnerRole = currentlyOwner &&
                                (willRevokeOrLeave ||
                                 (normalizedRoles is not null && !normalizedRoles.Contains("TenantOwner")));

        // FR-IAM-004: Prevent last active TenantOwner removal/demotion
        if (willLoseOwnerRole)
        {
            var otherActiveOwners = await (
                from g in db.TenantRoleGrants.AsNoTracking()
                join m in db.TenantMemberships.AsNoTracking()
                    on new { g.TenantId, g.UserId } equals new { m.TenantId, m.UserId }
                where g.TenantId == tenantId
                      && g.RoleCode == "TenantOwner"
                      && g.UserId != targetUserId
                      && m.State == MembershipState.Active
                select g.UserId).Distinct().CountAsync(cancellationToken);

            if (otherActiveOwners == 0)
                return Fail<TenantMemberResponse>(409, "LAST_OWNER_PROTECTED", "Transfer ownership before removing or demoting the last active TenantOwner.");
        }

        if (nextState is not null)
        {
            membership.State = nextState.Value;
            membership.RemovedAt = nextState is MembershipState.Revoked or MembershipState.Suspended
                ? DateTime.UtcNow
                : null;
        }

        if (normalizedRoles is not null)
        {
            db.TenantRoleGrants.RemoveRange(existingGrants);
            foreach (var role in normalizedRoles)
            {
                db.TenantRoleGrants.Add(new TenantRoleGrant
                {
                    TenantId = tenantId,
                    UserId = targetUserId,
                    RoleCode = role,
                    GrantedAt = DateTime.UtcNow,
                    GrantedBy = actorUserId
                });
            }
        }

        if (request.TransferOwnershipToUser && membership.State == MembershipState.Active)
        {
            var tenant = await db.Tenants.FirstOrDefaultAsync(t => t.Id == tenantId, cancellationToken);
            if (tenant is not null)
            {
                tenant.OwnerUserId = targetUserId;
                var hasOwnerGrant = await db.TenantRoleGrants.AnyAsync(
                    g => g.TenantId == tenantId && g.UserId == targetUserId && g.RoleCode == "TenantOwner",
                    cancellationToken);
                if (!hasOwnerGrant)
                {
                    db.TenantRoleGrants.Add(new TenantRoleGrant
                    {
                        TenantId = tenantId,
                        UserId = targetUserId,
                        RoleCode = "TenantOwner",
                        GrantedAt = DateTime.UtcNow,
                        GrantedBy = actorUserId
                    });
                }
            }
        }

        db.PlatformAuditEvents.Add(new PlatformAuditEvent
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            ActorUserId = actorUserId,
            Action = request.TransferOwnershipToUser ? "OWNERSHIP_TRANSFERRED" : "MEMBER_UPDATED",
            Timestamp = DateTime.UtcNow,
            CorrelationId = correlationId
        });

        await db.SaveChangesAsync(cancellationToken);

        var user = await db.Users.AsNoTracking().FirstAsync(u => u.Id == targetUserId, cancellationToken);
        var finalRoles = await db.TenantRoleGrants.AsNoTracking()
            .Where(g => g.TenantId == tenantId && g.UserId == targetUserId)
            .Select(g => g.RoleCode).Distinct().OrderBy(r => r).ToListAsync(cancellationToken);

        return new(true, 200, null, null, new TenantMemberResponse(
            tenantId, user.Id, user.DisplayName, user.PrimaryEmail,
            membership.State.ToString(), finalRoles, membership.JoinedAt, membership.RemovedAt));
    }

    public async Task<IReadOnlyList<TenantMemberResponse>> ListMembersAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default)
    {
        var members = await (
            from m in db.TenantMemberships.AsNoTracking()
            join u in db.Users.AsNoTracking() on m.UserId equals u.Id
            where m.TenantId == tenantId
            select new { m, u }).ToListAsync(cancellationToken);

        var grants = await db.TenantRoleGrants.AsNoTracking()
            .Where(g => g.TenantId == tenantId)
            .ToListAsync(cancellationToken);

        var grantsByUser = grants.GroupBy(g => g.UserId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<string>)g.Select(x => x.RoleCode).Distinct().OrderBy(x => x).ToList());

        return members
            .OrderBy(x => x.u.DisplayName)
            .Select(x => new TenantMemberResponse(
                tenantId, x.u.Id, x.u.DisplayName, x.u.PrimaryEmail,
                x.m.State.ToString(), grantsByUser.GetValueOrDefault(x.u.Id, []),
                x.m.JoinedAt, x.m.RemovedAt))
            .ToList();
    }

    private static string ComputeSha256(string input)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(bytes);
    }

    private static IamResult<T> Fail<T>(int status, string code, string msg) =>
        new(false, status, code, msg, default);
}
