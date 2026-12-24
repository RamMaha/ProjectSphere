using ProjectSphere.Contracts.Finance;

namespace ProjectSphere.Application.Finance;

public sealed record FinanceResult<T>(
    bool Success,
    int StatusCode,
    string? ErrorCode,
    string? ErrorMessage,
    T? Data);

public interface ITenantFinanceRepository
{
    Task<FinanceResult<ProjectBudgetResponse>> SetProjectBudgetAsync(
        Guid tenantId,
        Guid projectId,
        Guid actorUserId,
        IReadOnlyList<string> roles,
        SetProjectBudgetRequest request,
        string correlationId,
        CancellationToken cancellationToken = default);

    Task<FinanceResult<ExpenseResponse>> CreateExpenseAsync(
        Guid tenantId,
        Guid actorUserId,
        IReadOnlyList<string> roles,
        CreateExpenseRequest request,
        string correlationId,
        CancellationToken cancellationToken = default);

    Task<FinanceResult<ExpenseResponse>> ReviewExpenseAsync(
        Guid tenantId,
        Guid expenseId,
        Guid reviewerUserId,
        IReadOnlyList<string> roles,
        ReviewExpenseRequest request,
        string correlationId,
        CancellationToken cancellationToken = default);

    Task<FinanceResult<BudgetReportResponse>> GetBudgetReportAsync(
        Guid tenantId,
        Guid actorUserId,
        IReadOnlyList<string> roles,
        Guid? projectId,
        CancellationToken cancellationToken = default);
}
