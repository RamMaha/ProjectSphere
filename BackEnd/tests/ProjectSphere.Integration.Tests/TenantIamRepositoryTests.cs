using Microsoft.EntityFrameworkCore;
using ProjectSphere.Contracts.Iam;
using ProjectSphere.Domain.Catalog;
using ProjectSphere.Infrastructure.Iam;
using ProjectSphere.Infrastructure.Persistence.Catalog;
using Xunit;

namespace ProjectSphere.Integration.Tests;

public sealed class TenantIamRepositoryTests
{
    private static PlatformCatalogDbContext CreateInMemoryCatalog()
    {
        var options = new DbContextOptionsBuilder<PlatformCatalogDbContext>()
            .UseInMemoryDatabase($"Catalog_{Guid.NewGuid():N}")
            .Options;
        return new PlatformCatalogDbContext(options);
    }

    [Fact]
    public async Task UpdateMemberAsync_BlocksRevokingLastActiveOwner()
    {
        await using var db = CreateInMemoryCatalog();
        var planId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var ownerId = Guid.NewGuid();

        db.Plans.Add(new Plan { Id = planId, Code = "starter", Name = "Starter", Active = true });
        db.Users.Add(new User { Id = ownerId, DisplayName = "Owner", PrimaryEmail = "owner@test.local", Status = UserStatus.Active, CreatedAt = DateTime.UtcNow });
        db.Tenants.Add(new Tenant { Id = tenantId, Slug = "acme", Name = "Acme", Status = TenantStatus.Active, OwnerUserId = ownerId, Region = "southindia", PlanId = planId, CreatedAt = DateTime.UtcNow });
        db.TenantMemberships.Add(new TenantMembership { TenantId = tenantId, UserId = ownerId, State = MembershipState.Active, JoinedAt = DateTime.UtcNow });
        db.TenantRoleGrants.Add(new TenantRoleGrant { TenantId = tenantId, UserId = ownerId, RoleCode = "TenantOwner", GrantedAt = DateTime.UtcNow, GrantedBy = ownerId });
        await db.SaveChangesAsync();

        var repo = new TenantIamRepository(db);

        var result = await repo.UpdateMemberAsync(
            tenantId,
            ownerId,
            ownerId,
            new UpdateMemberRequest(MembershipState: "Revoked", Roles: null),
            correlationId: "test-corr");

        Assert.False(result.Success);
        Assert.Equal(409, result.StatusCode);
        Assert.Equal("LAST_OWNER_PROTECTED", result.ErrorCode);
    }

    [Fact]
    public async Task AcceptInvitationAsync_DeniesTokenReplay()
    {
        await using var db = CreateInMemoryCatalog();
        var planId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var ownerId = Guid.NewGuid();
        var inviteeId = Guid.NewGuid();

        db.Plans.Add(new Plan { Id = planId, Code = "starter", Name = "Starter", Active = true });
        db.Users.AddRange(
            new User { Id = ownerId, DisplayName = "Owner", PrimaryEmail = "owner@test.local", Status = UserStatus.Active, CreatedAt = DateTime.UtcNow },
            new User { Id = inviteeId, DisplayName = "Invitee", PrimaryEmail = "dev@test.local", Status = UserStatus.Active, CreatedAt = DateTime.UtcNow });
        db.Tenants.Add(new Tenant { Id = tenantId, Slug = "acme", Name = "Acme", Status = TenantStatus.Active, OwnerUserId = ownerId, Region = "southindia", PlanId = planId, CreatedAt = DateTime.UtcNow });
        db.TenantMemberships.Add(new TenantMembership { TenantId = tenantId, UserId = ownerId, State = MembershipState.Active, JoinedAt = DateTime.UtcNow });
        db.TenantRoleGrants.Add(new TenantRoleGrant { TenantId = tenantId, UserId = ownerId, RoleCode = "TenantOwner", GrantedAt = DateTime.UtcNow, GrantedBy = ownerId });
        await db.SaveChangesAsync();

        var repo = new TenantIamRepository(db);
        var created = await repo.CreateInvitationAsync(
            tenantId, ownerId, new CreateInvitationRequest("dev@test.local", "Member", 7), "corr-inv");

        var firstAccept = await repo.AcceptInvitationAsync(
            inviteeId, "dev@test.local", created.Data!.InvitationToken, "corr-acc-1");
        var secondAccept = await repo.AcceptInvitationAsync(
            inviteeId, "dev@test.local", created.Data!.InvitationToken, "corr-acc-2");

        Assert.True(firstAccept.Success);
        Assert.False(secondAccept.Success);
        Assert.Equal(409, secondAccept.StatusCode);
        Assert.Equal("INVITATION_ALREADY_USED", secondAccept.ErrorCode);
    }
}
