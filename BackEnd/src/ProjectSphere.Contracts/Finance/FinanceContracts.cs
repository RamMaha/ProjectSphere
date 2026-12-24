namespace ProjectSphere.Contracts.Finance;

public sealed record SetProjectBudgetRequest(
    decimal ApprovedAmount,
    string Currency);

public sealed record ProjectBudgetResponse(
    Guid Id,
    Guid ProjectId,
    decimal ApprovedAmount,
    string Currency,
    Guid ApprovedBy,
    DateTime ApprovedAt);

public sealed record CreateExpenseRequest(
    Guid ProjectId,
    Guid CategoryId,
    decimal Amount,
    string Currency,
    DateOnly ExpenseDate,
    bool SubmitImmediately = true);

public sealed record ExpenseResponse(
    Guid Id,
    Guid ProjectId,
    Guid CategoryId,
    decimal Amount,
    string Currency,
    DateOnly ExpenseDate,
    Guid SubmittedBy,
    string Status);

public sealed record ReviewExpenseRequest(
    string Decision, // "Approve" | "Reject"
    string? Reason);

public sealed record ProjectBudgetReportRow(
    Guid ProjectId,
    string ProjectCode,
    string ProjectName,
    string Currency,
    decimal ApprovedBudget,
    decimal ApprovedSpend,
    decimal PendingSpend,
    decimal Variance,
    bool IsOverBudget);

public sealed record BudgetReportResponse(
    string ReportingCurrency,
    decimal TotalApprovedBudget,
    decimal TotalApprovedSpend,
    decimal TotalPendingSpend,
    decimal TotalVariance,
    IReadOnlyList<ProjectBudgetReportRow> Projects);
