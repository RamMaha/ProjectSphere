using Moq;
using ProjectSphere.Application.Identity;
using ProjectSphere.Application.Tenancy;
using ProjectSphere.Contracts.Identity;
using ProjectSphere.Contracts.Tenancy;
using Xunit;

namespace ProjectSphere.Application.Tests;

public sealed class RegisterTenantCommandTests
{
    private readonly Mock<ICurrentIdentity> _identity = new();
    private readonly Mock<ICatalogIdentityQueries> _identityQueries = new();
    private readonly Mock<ITenantOnboardingRepository> _repo = new();

    private void SetupAuthenticatedUser(Guid userId)
    {
        _identity.SetupGet(x => x.IsAuthenticated).Returns(true);
        _identity.SetupGet(x => x.Issuer).Returns("https://local.dev.projectsphere");
        _identity.SetupGet(x => x.Subject).Returns("user-1");

        _identityQueries
            .Setup(x => x.FindActiveUserByExternalIdentityAsync(
                "https://local.dev.projectsphere", "user-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CurrentUserResponse(userId, "Test Owner", "owner@acme.test", "Active"));
    }

    [Fact]
    public async Task ExecuteAsync_RejectsMissingIdempotencyKey()
    {
        var cmd = new RegisterTenantCommand(_identity.Object, _identityQueries.Object, _repo.Object);
        SetupAuthenticatedUser(Guid.NewGuid());

        var result = await cmd.ExecuteAsync(
            new CreateTenantRequest("acme-labs", "Acme Labs", "starter"),
            idempotencyKey: null,
            correlationId: "corr-1");

        Assert.False(result.Success);
        Assert.Equal(400, result.StatusCode);
        Assert.Equal("IDEMPOTENCY_KEY_REQUIRED", result.ErrorCode);
    }

    [Fact]
    public async Task ExecuteAsync_ReplaysExistingOperation_WhenIdempotencyKeyMatches()
    {
        var userId = Guid.NewGuid();
        var existing = new TenantProvisioningResponse(
            Guid.NewGuid(), "acme-labs", "Acme Labs", "PendingProvisioning",
            Guid.NewGuid(), "ReservedSlug", "Pending", 0, null, DateTime.UtcNow, null);

        SetupAuthenticatedUser(userId);
        _repo.Setup(r => r.FindOperationByIdempotencyKeyAsync("idem-001", userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existing);

        var cmd = new RegisterTenantCommand(_identity.Object, _identityQueries.Object, _repo.Object);

        var result = await cmd.ExecuteAsync(
            new CreateTenantRequest("acme-labs", "Acme Labs", "starter"),
            idempotencyKey: "idem-001",
            correlationId: "corr-2");

        Assert.True(result.Success);
        Assert.True(result.IsReplayed);
        Assert.Equal(200, result.StatusCode);
        Assert.Equal(existing.TenantId, result.Data!.TenantId);
        _repo.Verify(r => r.CreatePendingTenantAsync(
            It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<Guid>(),
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task ExecuteAsync_RejectsInvalidSlugFormat()
    {
        SetupAuthenticatedUser(Guid.NewGuid());
        var cmd = new RegisterTenantCommand(_identity.Object, _identityQueries.Object, _repo.Object);

        var result = await cmd.ExecuteAsync(
            new CreateTenantRequest("ABC pvt ltd", "ABC Pvt Ltd", "starter"),
            idempotencyKey: "idem-002",
            correlationId: "corr-3");

        Assert.False(result.Success);
        Assert.Equal(400, result.StatusCode);
        Assert.Equal("INVALID_SLUG", result.ErrorCode);
    }
}
