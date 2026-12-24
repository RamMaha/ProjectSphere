using ProjectSphere.Application.Tenancy;
using ProjectSphere.Contracts.Finance;

namespace ProjectSphere.Application.Finance;

public sealed class SetProjectBudgetCommand(
    ITenantContext tenantContext,
    ITenantFinanceRepository repository)
{
    public async Task<FinanceResult<ProjectBudgetResponse>> ExecuteAsync(
        Guid projectId,
        SetProjectBudgetRequest request,
        string correlationId,
        CancellationToken cancellationToken = default)
    {
        if (!tenantContext.IsResolved || tenantContext.Current is null)
            return new(false, 403, "TENANT_CONTEXT_MISSING", "Tenant context was not resolved.", null);

        var ctx = tenantContext.Current;
        return await repository.SetProjectBudgetAsync(
            ctx.TenantId, projectId, ctx.UserId, ctx.Roles, request, correlationId, cancellationToken);
    }
}

public sealed class CreateExpenseCommand(
    ITenantContext tenantContext,
    ITenantFinanceRepository repository)
{
    public async Task<FinanceResult<ExpenseResponse>> ExecuteAsync(
        CreateExpenseRequest request,
        string correlationId,
        CancellationToken cancellationToken = default)
    {
        if (!tenantContext.IsResolved || tenantContext.Current is null)
            return new(false, 403, "TENANT_CONTEXT_MISSING", "Tenant context was not resolved.", null);

        var ctx = tenantContext.Current;
        return await repository.CreateExpenseAsync(
            ctx.TenantId, ctx.UserId, ctx.Roles, request, correlationId, cancellationToken);
    }
}

public sealed class ReviewExpenseCommand(
    ITenantContext tenantContext,
    ITenantFinanceRepository repository)
{
    public async Task<FinanceResult<ExpenseResponse>> ExecuteAsync(
        Guid expenseId,
        ReviewExpenseRequest request,
        string correlationId,
        CancellationToken cancellationToken = default)
    {
        if (!tenantContext.IsResolved || tenantContext.Current is null)
            return new(false, 403, "TENANT_CONTEXT_MISSING", "Tenant context was not resolved.", null);

        var ctx = tenantContext.Current;
        return await repository.ReviewExpenseAsync(
            ctx.TenantId, expenseId, ctx.UserId, ctx.Roles, request, correlationId, cancellationToken);
    }
}

public sealed class GetBudgetReportQuery(
    ITenantContext tenantContext,
    ITenantFinanceRepository repository)
{
    public async Task<FinanceResult<BudgetReportResponse>> ExecuteAsync(
        Guid? projectId,
        CancellationToken cancellationToken = default)
    {
        if (!tenantContext.IsResolved || tenantContext.Current is null)
            return new(false, 403, "TENANT_CONTEXT_MISSING", "Tenant context was not resolved.", null);

        var ctx = tenantContext.Current;
        return await repository.GetBudgetReportAsync(
            ctx.TenantId, ctx.UserId, ctx.Roles, projectId, cancellationToken);
    }
}
