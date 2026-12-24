using System.Text.RegularExpressions;
using ProjectSphere.Application.Identity;
using ProjectSphere.Contracts.Tenancy;

namespace ProjectSphere.Application.Tenancy;

public sealed partial class RegisterTenantCommand(
    ICurrentIdentity currentIdentity,
    ICatalogIdentityQueries identityQueries,
    ITenantOnboardingRepository repository)
{
    [GeneratedRegex("^[a-z0-9](?:[a-z0-9-]{1,48}[a-z0-9])?$")]
    private static partial Regex SlugRegex();

    public async Task<CreateTenantResult> ExecuteAsync(
        CreateTenantRequest request,
        string? idempotencyKey,
        string correlationId,
        CancellationToken cancellationToken = default)
    {
        if (!currentIdentity.IsAuthenticated ||
            string.IsNullOrWhiteSpace(currentIdentity.Issuer) ||
            string.IsNullOrWhiteSpace(currentIdentity.Subject))
        {
            return Fail(401, "UNAUTHENTICATED", "Valid identity claims are required.");
        }

        if (string.IsNullOrWhiteSpace(idempotencyKey))
        {
            return Fail(400, "IDEMPOTENCY_KEY_REQUIRED", "The Idempotency-Key header is required.");
        }

        var normalizedKey = idempotencyKey.Trim();
        var user = await identityQueries.FindActiveUserByExternalIdentityAsync(
            currentIdentity.Issuer,
            currentIdentity.Subject,
            cancellationToken);

        if (user is null)
        {
            return Fail(403, "USER_NOT_PROVISIONED", "No active global user is linked to this identity.");
        }

        // AC-05: Replay check before slug uniqueness check
        var existing = await repository.FindOperationByIdempotencyKeyAsync(
            normalizedKey,
            user.UserId,
            cancellationToken);

        if (existing is not null)
        {
            return new CreateTenantResult(true, 200, null, null, existing, IsReplayed: true);
        }

        var normalizedSlug = (request.Slug ?? string.Empty).Trim().ToLowerInvariant();
        if (!SlugRegex().IsMatch(normalizedSlug))
        {
            return Fail(400, "INVALID_SLUG", "Slug must be 3-50 lowercase alphanumeric characters or hyphens.");
        }

        if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length < 2)
        {
            return Fail(400, "INVALID_NAME", "Tenant name must be at least 2 characters.");
        }

        if (await repository.SlugExistsAsync(normalizedSlug, cancellationToken))
        {
            return Fail(409, "SLUG_ALREADY_EXISTS", $"Tenant slug '{normalizedSlug}' is already taken.");
        }

        var planId = await repository.FindActivePlanIdByCodeAsync(
            (request.PlanCode ?? string.Empty).Trim(),
            cancellationToken);

        if (planId is null)
        {
            return Fail(400, "INVALID_PLAN", "Selected plan does not exist or is inactive.");
        }

        var created = await repository.CreatePendingTenantAsync(
            user.UserId,
            normalizedSlug,
            request.Name.Trim(),
            planId.Value,
            string.IsNullOrWhiteSpace(request.Region) ? "southindia" : request.Region.Trim(),
            normalizedKey,
            correlationId,
            cancellationToken);

        return new CreateTenantResult(true, 202, null, null, created);
    }

    private static CreateTenantResult Fail(int statusCode, string code, string message) =>
        new(false, statusCode, code, message, null);
}
