using ProjectSphere.Application.Tenancy;
using ProjectSphere.Contracts.Time;

namespace ProjectSphere.Application.Time;

public sealed class LogTimeEntryCommand(
    ITenantContext tenantContext,
    ITenantTimeRepository repository)
{
    public async Task<TimeResult<TimesheetResponse>> ExecuteAsync(
        LogTimeEntryRequest request,
        string correlationId,
        CancellationToken cancellationToken = default)
    {
        if (!tenantContext.IsResolved || tenantContext.Current is null)
            return new(false, 403, "TENANT_CONTEXT_MISSING", "Tenant context was not resolved.", null);

        var ctx = tenantContext.Current;
        return await repository.LogTimeEntryAsync(
            ctx.TenantId, ctx.UserId, ctx.Roles, request, correlationId, cancellationToken);
    }
}

public sealed class SubmitTimesheetCommand(
    ITenantContext tenantContext,
    ITenantTimeRepository repository)
{
    public async Task<TimeResult<TimesheetResponse>> ExecuteAsync(
        Guid timesheetId,
        string correlationId,
        CancellationToken cancellationToken = default)
    {
        if (!tenantContext.IsResolved || tenantContext.Current is null)
            return new(false, 403, "TENANT_CONTEXT_MISSING", "Tenant context was not resolved.", null);

        var ctx = tenantContext.Current;
        return await repository.SubmitTimesheetAsync(
            ctx.TenantId, timesheetId, ctx.UserId, correlationId, cancellationToken);
    }
}

public sealed class ReviewTimesheetCommand(
    ITenantContext tenantContext,
    ITenantTimeRepository repository)
{
    public async Task<TimeResult<TimesheetResponse>> ExecuteAsync(
        Guid timesheetId,
        ReviewTimesheetRequest request,
        string correlationId,
        CancellationToken cancellationToken = default)
    {
        if (!tenantContext.IsResolved || tenantContext.Current is null)
            return new(false, 403, "TENANT_CONTEXT_MISSING", "Tenant context was not resolved.", null);

        var ctx = tenantContext.Current;
        return await repository.ReviewTimesheetAsync(
            ctx.TenantId, timesheetId, ctx.UserId, ctx.Roles, request, correlationId, cancellationToken);
    }
}
