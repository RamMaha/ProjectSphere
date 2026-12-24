using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ProjectSphere.Application.Identity;
using ProjectSphere.Application.Tenancy;
using ProjectSphere.Domain.Catalog;
using ProjectSphere.Infrastructure.Persistence.Catalog;

namespace ProjectSphere.Api.Tenancy;


public sealed class TenantResolutionMiddleware(RequestDelegate next)
{
private static readonly string[] TenantScopedPrefixes =
[
    "/api/v1/projects",
    "/api/v1/tasks",
    "/api/v1/time-entries",
    "/api/v1/timesheets",
    "/api/v1/expenses",
    "/api/v1/reports"
];

    public const string HeaderName = "X-Tenant-Id";

    public async Task InvokeAsync(
        HttpContext context,
        ICurrentIdentity currentIdentity,
        ICatalogIdentityQueries identityQueries,
        PlatformCatalogDbContext catalogDb,
        ITenantContext tenantContext)
    {
        var path = context.Request.Path.Value ?? string.Empty;
        var requiresTenant = TenantScopedPrefixes.Any(p => path.StartsWith(p, StringComparison.OrdinalIgnoreCase));

        if (!requiresTenant)
        {
            await next(context);
            return;
        }

        if (!currentIdentity.IsAuthenticated ||
            string.IsNullOrWhiteSpace(currentIdentity.Issuer) ||
            string.IsNullOrWhiteSpace(currentIdentity.Subject))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }

        if (!context.Request.Headers.TryGetValue(HeaderName, out var rawTenantId) ||
            !Guid.TryParse(rawTenantId.FirstOrDefault(), out var tenantId))
        {
            await WriteProblemAsync(
                context,
                statusCode: StatusCodes.Status400BadRequest,
                title: "TENANT_CONTEXT_REQUIRED",
                detail: $"A valid {HeaderName} header is required.");
            return;
        }

        var user = await identityQueries.FindActiveUserByExternalIdentityAsync(
            currentIdentity.Issuer,
            currentIdentity.Subject,
            context.RequestAborted);

        if (user is null)
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        var resolved = await (
            from membership in catalogDb.TenantMemberships.AsNoTracking()
            join tenant in catalogDb.Tenants.AsNoTracking() on membership.TenantId equals tenant.Id
            join mapping in catalogDb.TenantDatabaseMappings.AsNoTracking() on tenant.Id equals mapping.TenantId
            where tenant.Id == tenantId
                  && membership.UserId == user.UserId
                  && membership.State == MembershipState.Active
                  && tenant.Status == TenantStatus.Active
                  && mapping.Status == DatabaseMappingStatus.Ready
            select new
            {
                tenant.Id,
                tenant.Slug,
                tenant.Name,
                mapping.DatabaseName,
                mapping.ServerAlias,
                mapping.SchemaVersion
            }).FirstOrDefaultAsync(context.RequestAborted);

        if (resolved is null)
        {
            catalogDb.PlatformAuditEvents.Add(new PlatformAuditEvent
            {
                Id = Guid.NewGuid(),
                TenantId = tenantId,
                ActorUserId = user.UserId,
                Action = "TENANT_CONTEXT_DENIED",
                Timestamp = DateTime.UtcNow,
                CorrelationId = context.TraceIdentifier
            });
            await catalogDb.SaveChangesAsync(context.RequestAborted);

            await WriteProblemAsync(
                context,
                statusCode: StatusCodes.Status403Forbidden,
                title: "TENANT_ACCESS_DENIED",
                detail: "Tenant does not exist, is not active, or membership is invalid.");
            return;
        }

        var roles = await catalogDb.TenantRoleGrants
            .AsNoTracking()
            .Where(r => r.TenantId == tenantId && r.UserId == user.UserId)
            .Select(r => r.RoleCode)
            .Distinct()
            .ToListAsync(context.RequestAborted);

        tenantContext.Set(new ResolvedTenantContext(
            resolved.Id,
            resolved.Slug,
            resolved.Name,
            resolved.DatabaseName,
            resolved.ServerAlias,
            resolved.SchemaVersion,
            user.UserId,
            roles));

        await next(context);
    }

    private static async Task WriteProblemAsync(
        HttpContext context,
        int statusCode,
        string title,
        string detail)
    {
        context.Response.Clear();
        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "application/problem+json";

        var problem = new ProblemDetails
        {
            Status = statusCode,
            Title = title,
            Detail = detail,
            Instance = context.Request.Path
        };

        var payload = JsonSerializer.SerializeToUtf8Bytes(problem);
        await context.Response.Body.WriteAsync(payload, context.RequestAborted);
    }
}
