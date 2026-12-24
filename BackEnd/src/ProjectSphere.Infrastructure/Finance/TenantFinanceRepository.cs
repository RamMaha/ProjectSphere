using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ProjectSphere.Application.Finance;
using ProjectSphere.Contracts.Finance;
using ProjectSphere.Domain.Tenant;
using ProjectSphere.Infrastructure.Persistence.Tenant;

namespace ProjectSphere.Infrastructure.Finance;

public sealed class TenantFinanceRepository(ITenantDbContextFactory dbContextFactory)
    : ITenantFinanceRepository
{
    public async Task<FinanceResult<ProjectBudgetResponse>> SetProjectBudgetAsync(
        Guid tenantId,
        Guid projectId,
        Guid actorUserId,
        IReadOnlyList<string> roles,
        SetProjectBudgetRequest request,
        string correlationId,
        CancellationToken cancellationToken = default)
    {
        if (!CanApproveFinance(roles))
            return Fail<ProjectBudgetResponse>(403, "FORBIDDEN", "Not authorised to approve project budgets.");

        if (request.ApprovedAmount <= 0)
            return Fail<ProjectBudgetResponse>(400, "INVALID_AMOUNT", "ApprovedAmount must be greater than zero.");

        var currency = NormalizeCurrency(request.Currency);
        if (currency is null)
            return Fail<ProjectBudgetResponse>(400, "INVALID_CURRENCY", "Currency must be a 3-letter ISO code.");

        await using var tenantDb = await dbContextFactory.CreateForTenantAsync(tenantId, cancellationToken);

        var projectExists = await tenantDb.Projects.AsNoTracking()
            .AnyAsync(p => p.Id == projectId, cancellationToken);
        if (!projectExists)
            return Fail<ProjectBudgetResponse>(404, "PROJECT_NOT_FOUND", "Project not found in this tenant.");

        var reportingCurrency = await GetReportingCurrencyAsync(tenantDb, cancellationToken);
        if (!string.Equals(currency, reportingCurrency, StringComparison.OrdinalIgnoreCase))
            return Fail<ProjectBudgetResponse>(409, "CURRENCY_MISMATCH", $"Budget currency '{currency}' must match tenant reporting currency '{reportingCurrency}'.");

        var now = DateTime.UtcNow;
        var budget = await tenantDb.ProjectBudgets
            .OrderByDescending(b => b.ApprovedAt)
            .FirstOrDefaultAsync(b => b.ProjectId == projectId, cancellationToken);

        if (budget is null)
        {
            budget = new ProjectBudget
            {
                Id = Guid.NewGuid(),
                ProjectId = projectId,
                ApprovedAmount = decimal.Round(request.ApprovedAmount, 4),
                Currency = currency,
                ApprovedBy = actorUserId,
                ApprovedAt = now
            };
            tenantDb.ProjectBudgets.Add(budget);
        }
        else
        {
            budget.ApprovedAmount = decimal.Round(request.ApprovedAmount, 4);
            budget.Currency = currency;
            budget.ApprovedBy = actorUserId;
            budget.ApprovedAt = now;
        }

        tenantDb.TenantAuditEvents.Add(new TenantAuditEvent
        {
            Id = Guid.NewGuid(),
            EntityType = "ProjectBudget",
            EntityId = budget.Id.ToString(),
            AfterJson = JsonSerializer.Serialize(new { budget.ProjectId, budget.ApprovedAmount, budget.Currency }),
            ActorId = actorUserId,
            CorrelationId = correlationId,
            OccurredAt = now
        });

        await tenantDb.SaveChangesAsync(cancellationToken);

        return new(true, 200, null, null, new ProjectBudgetResponse(
            budget.Id, budget.ProjectId, budget.ApprovedAmount, budget.Currency, budget.ApprovedBy, budget.ApprovedAt));
    }

    public async Task<FinanceResult<ExpenseResponse>> CreateExpenseAsync(
        Guid tenantId,
        Guid actorUserId,
        IReadOnlyList<string> roles,
        CreateExpenseRequest request,
        string correlationId,
        CancellationToken cancellationToken = default)
    {
        if (request.Amount <= 0)
            return Fail<ExpenseResponse>(400, "INVALID_AMOUNT", "Expense amount must be greater than zero.");

        var currency = NormalizeCurrency(request.Currency);
        if (currency is null)
            return Fail<ExpenseResponse>(400, "INVALID_CURRENCY", "Currency must be a 3-letter ISO code.");

        await using var tenantDb = await dbContextFactory.CreateForTenantAsync(tenantId, cancellationToken);

        var canAccessProject = IsPrivileged(roles) || await tenantDb.Projects.AsNoTracking()
            .AnyAsync(p => p.Id == request.ProjectId &&
                           (p.ManagerExternalUserId == actorUserId ||
                            p.Members.Any(m => m.ExternalUserId == actorUserId)), cancellationToken);
        if (!canAccessProject)
            return Fail<ExpenseResponse>(403, "FORBIDDEN", "Not authorised to submit expenses for this project.");

        var categoryActive = await tenantDb.ExpenseCategories.AsNoTracking()
            .AnyAsync(c => c.Id == request.CategoryId && c.Active, cancellationToken);
        if (!categoryActive)
            return Fail<ExpenseResponse>(400, "INVALID_CATEGORY", "Expense category does not exist or is inactive.");

        var reportingCurrency = await GetReportingCurrencyAsync(tenantDb, cancellationToken);
        if (!string.Equals(currency, reportingCurrency, StringComparison.OrdinalIgnoreCase))
            return Fail<ExpenseResponse>(409, "CURRENCY_MISMATCH", $"Expense currency '{currency}' must match tenant reporting currency '{reportingCurrency}'.");

        var budget = await tenantDb.ProjectBudgets.AsNoTracking()
            .OrderByDescending(b => b.ApprovedAt)
            .FirstOrDefaultAsync(b => b.ProjectId == request.ProjectId, cancellationToken);
        if (budget is not null && !string.Equals(budget.Currency, currency, StringComparison.OrdinalIgnoreCase))
            return Fail<ExpenseResponse>(409, "BUDGET_CURRENCY_MISMATCH", $"Expense currency '{currency}' does not match project budget currency '{budget.Currency}'.");

        var expense = new Expense
        {
            Id = Guid.NewGuid(),
            ProjectId = request.ProjectId,
            CategoryId = request.CategoryId,
            Amount = decimal.Round(request.Amount, 4),
            Currency = currency,
            ExpenseDate = request.ExpenseDate,
            SubmittedBy = actorUserId,
            Status = request.SubmitImmediately ? ExpenseStatus.Submitted : ExpenseStatus.Draft
        };

        tenantDb.Expenses.Add(expense);
        tenantDb.TenantAuditEvents.Add(new TenantAuditEvent
        {
            Id = Guid.NewGuid(),
            EntityType = "Expense",
            EntityId = expense.Id.ToString(),
            AfterJson = JsonSerializer.Serialize(new { expense.ProjectId, expense.Amount, expense.Currency, expense.Status }),
            ActorId = actorUserId,
            CorrelationId = correlationId,
            OccurredAt = DateTime.UtcNow
        });

        await tenantDb.SaveChangesAsync(cancellationToken);

        return new(true, 201, null, null, MapExpense(expense));
    }

    public async Task<FinanceResult<ExpenseResponse>> ReviewExpenseAsync(
        Guid tenantId,
        Guid expenseId,
        Guid reviewerUserId,
        IReadOnlyList<string> roles,
        ReviewExpenseRequest request,
        string correlationId,
        CancellationToken cancellationToken = default)
    {
        if (!CanApproveFinance(roles))
            return Fail<ExpenseResponse>(403, "FORBIDDEN", "Not authorised to approve or reject expenses.");

        await using var tenantDb = await dbContextFactory.CreateForTenantAsync(tenantId, cancellationToken);

        var expense = await tenantDb.Expenses.FirstOrDefaultAsync(e => e.Id == expenseId, cancellationToken);
        if (expense is null)
            return Fail<ExpenseResponse>(404, "EXPENSE_NOT_FOUND", "Expense not found.");

        if (expense.Status == ExpenseStatus.Approved)
            return Fail<ExpenseResponse>(409, "EXPENSE_LOCKED", "Approved expenses cannot be modified.");

        var previous = expense.Status;
        switch (request.Decision?.Trim().ToLowerInvariant())
        {
            case "approve":
                expense.Status = ExpenseStatus.Approved;
                break;
            case "reject":
                expense.Status = ExpenseStatus.Rejected;
                break;
            default:
                return Fail<ExpenseResponse>(400, "INVALID_DECISION", "Decision must be Approve or Reject.");
        }

        tenantDb.TenantAuditEvents.Add(new TenantAuditEvent
        {
            Id = Guid.NewGuid(),
            EntityType = "Expense",
            EntityId = expense.Id.ToString(),
            BeforeJson = JsonSerializer.Serialize(new { Status = previous.ToString() }),
            AfterJson = JsonSerializer.Serialize(new { Status = expense.Status.ToString(), request.Reason }),
            ActorId = reviewerUserId,
            CorrelationId = correlationId,
            OccurredAt = DateTime.UtcNow
        });

        await tenantDb.SaveChangesAsync(cancellationToken);
        return new(true, 200, null, null, MapExpense(expense));
    }

    public async Task<FinanceResult<BudgetReportResponse>> GetBudgetReportAsync(
        Guid tenantId,
        Guid actorUserId,
        IReadOnlyList<string> roles,
        Guid? projectId,
        CancellationToken cancellationToken = default)
    {
        await using var tenantDb = await dbContextFactory.CreateForTenantAsync(tenantId, cancellationToken);

        var reportingCurrency = await GetReportingCurrencyAsync(tenantDb, cancellationToken);

        var projectsQuery = tenantDb.Projects.AsNoTracking();
        if (projectId is not null)
            projectsQuery = projectsQuery.Where(p => p.Id == projectId.Value);

        if (!IsPrivileged(roles))
        {
            projectsQuery = projectsQuery.Where(p =>
                p.ManagerExternalUserId == actorUserId ||
                p.Members.Any(m => m.ExternalUserId == actorUserId));
        }

        var projects = await projectsQuery.OrderBy(p => p.Code).ToListAsync(cancellationToken);
        var projectIds = projects.Select(p => p.Id).ToList();

        var budgets = await tenantDb.ProjectBudgets.AsNoTracking()
            .Where(b => projectIds.Contains(b.ProjectId))
            .GroupBy(b => b.ProjectId)
            .Select(g => g.OrderByDescending(x => x.ApprovedAt).First())
            .ToDictionaryAsync(b => b.ProjectId, cancellationToken);

        var expenses = await tenantDb.Expenses.AsNoTracking()
            .Where(e => projectIds.Contains(e.ProjectId))
            .ToListAsync(cancellationToken);

        var rows = projects.Select(p =>
        {
            var budgetAmount = budgets.TryGetValue(p.Id, out var b) ? b.ApprovedAmount : 0m;
            var currency = budgets.TryGetValue(p.Id, out var b2) ? b2.Currency : reportingCurrency;

            var projectExpenses = expenses.Where(e => e.ProjectId == p.Id).ToList();
            var approvedSpend = projectExpenses
                .Where(e => e.Status == ExpenseStatus.Approved)
                .Sum(e => e.Amount);
            var pendingSpend = projectExpenses
                .Where(e => e.Status == ExpenseStatus.Submitted)
                .Sum(e => e.Amount);

            var variance = budgetAmount - approvedSpend;
            return new ProjectBudgetReportRow(
                p.Id,
                p.Code,
                p.Name,
                currency,
                budgetAmount,
                approvedSpend,
                pendingSpend,
                variance,
                variance < 0m);
        }).ToList();

        var totalBudget = rows.Sum(r => r.ApprovedBudget);
        var totalApproved = rows.Sum(r => r.ApprovedSpend);
        var totalPending = rows.Sum(r => r.PendingSpend);

        return new(true, 200, null, null, new BudgetReportResponse(
            reportingCurrency,
            totalBudget,
            totalApproved,
            totalPending,
            totalBudget - totalApproved,
            rows));
    }

    private static async Task<string> GetReportingCurrencyAsync(
        TenantDbContext tenantDb,
        CancellationToken cancellationToken)
    {
        var currency = await tenantDb.TenantSettings.AsNoTracking()
            .Select(s => s.Currency)
            .FirstOrDefaultAsync(cancellationToken);
        return string.IsNullOrWhiteSpace(currency) ? "USD" : currency.Trim().ToUpperInvariant();
    }

    private static string? NormalizeCurrency(string? currency)
    {
        if (string.IsNullOrWhiteSpace(currency)) return null;
        var trimmed = currency.Trim().ToUpperInvariant();
        return trimmed.Length == 3 && trimmed.All(char.IsLetter) ? trimmed : null;
    }

    private static bool IsPrivileged(IReadOnlyList<string> roles) =>
        roles.Any(r => r.Equals("TenantOwner", StringComparison.OrdinalIgnoreCase) ||
                         r.Equals("TenantAdmin", StringComparison.OrdinalIgnoreCase));

    private static bool CanApproveFinance(IReadOnlyList<string> roles) =>
        IsPrivileged(roles) || roles.Any(r => r.Equals("ProjectManager", StringComparison.OrdinalIgnoreCase));

    private static ExpenseResponse MapExpense(Expense e) =>
        new(e.Id, e.ProjectId, e.CategoryId, e.Amount, e.Currency, e.ExpenseDate, e.SubmittedBy, e.Status.ToString());

    private static FinanceResult<T> Fail<T>(int status, string code, string msg) =>
        new(false, status, code, msg, default);
}
