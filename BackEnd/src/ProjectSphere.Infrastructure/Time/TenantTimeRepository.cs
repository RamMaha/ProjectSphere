using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ProjectSphere.Application.Time;
using ProjectSphere.Contracts.Time;
using ProjectSphere.Domain.Tenant;
using ProjectSphere.Infrastructure.Persistence.Tenant;

namespace ProjectSphere.Infrastructure.Time;

public sealed class TenantTimeRepository(ITenantDbContextFactory dbContextFactory)
    : ITenantTimeRepository
{
    public async Task<TimeResult<TimesheetResponse>> LogTimeEntryAsync(
        Guid tenantId,
        Guid actorUserId,
        IReadOnlyList<string> roles,
        LogTimeEntryRequest request,
        string correlationId,
        CancellationToken cancellationToken = default)
    {
        if (request.Hours <= 0 || request.Hours > 24)
            return Fail<TimesheetResponse>(400, "INVALID_HOURS", "Hours must be greater than 0 and at most 24.");

        await using var tenantDb = await dbContextFactory.CreateForTenantAsync(tenantId, cancellationToken);

        var task = await tenantDb.Tasks.AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == request.TaskId, cancellationToken);
        if (task is null)
            return Fail<TimesheetResponse>(404, "TASK_NOT_FOUND", "Task not found in this tenant.");

        var canAccessProject = IsPrivileged(roles) || await tenantDb.Projects.AsNoTracking()
            .AnyAsync(p => p.Id == task.ProjectId &&
                           (p.ManagerExternalUserId == actorUserId ||
                            p.Members.Any(m => m.ExternalUserId == actorUserId)), cancellationToken);

        if (!canAccessProject)
            return Fail<TimesheetResponse>(403, "FORBIDDEN", "Not a member of the task's project.");

        var weekStart = GetMonday(request.WorkDate);

        var timesheet = await tenantDb.Timesheets
            .Include(t => t.Entries)
            .FirstOrDefaultAsync(t => t.ExternalUserId == actorUserId && t.WeekStart == weekStart, cancellationToken);

        if (timesheet is not null && timesheet.Status == TimesheetStatus.Approved)
            return Fail<TimesheetResponse>(409, "TIMESHEET_LOCKED", "Approved timesheets are locked. Request a reopen first.");

        if (timesheet is null)
        {
            timesheet = new Timesheet
            {
                Id = Guid.NewGuid(),
                ExternalUserId = actorUserId,
                WeekStart = weekStart,
                Status = TimesheetStatus.Draft
            };
            tenantDb.Timesheets.Add(timesheet);
        }

        var entry = new TimeEntry
        {
            Id = Guid.NewGuid(),
            TimesheetId = timesheet.Id,
            TaskId = request.TaskId,
            WorkDate = request.WorkDate,
            Hours = decimal.Round(request.Hours, 2),
            Notes = request.Notes?.Trim()
        };

        timesheet.Entries.Add(entry);

        tenantDb.TenantAuditEvents.Add(new TenantAuditEvent
        {
            Id = Guid.NewGuid(),
            EntityType = "TimeEntry",
            EntityId = entry.Id.ToString(),
            AfterJson = JsonSerializer.Serialize(new { entry.TimesheetId, entry.TaskId, entry.WorkDate, entry.Hours }),
            ActorId = actorUserId,
            CorrelationId = correlationId,
            OccurredAt = DateTime.UtcNow
        });

        await tenantDb.SaveChangesAsync(cancellationToken);
        return new(true, 201, null, null, MapTimesheet(timesheet));
    }

    public async Task<TimeResult<TimesheetResponse>> SubmitTimesheetAsync(
        Guid tenantId,
        Guid timesheetId,
        Guid actorUserId,
        string correlationId,
        CancellationToken cancellationToken = default)
    {
        await using var tenantDb = await dbContextFactory.CreateForTenantAsync(tenantId, cancellationToken);

        var timesheet = await tenantDb.Timesheets
            .Include(t => t.Entries)
            .FirstOrDefaultAsync(t => t.Id == timesheetId, cancellationToken);

        if (timesheet is null)
            return Fail<TimesheetResponse>(404, "TIMESHEET_NOT_FOUND", "Timesheet not found.");

        if (timesheet.ExternalUserId != actorUserId)
            return Fail<TimesheetResponse>(403, "FORBIDDEN", "Only the timesheet owner can submit it.");

        if (timesheet.Status == TimesheetStatus.Approved)
            return Fail<TimesheetResponse>(409, "TIMESHEET_LOCKED", "Approved timesheets cannot be resubmitted.");

        if (timesheet.Entries.Count == 0)
            return Fail<TimesheetResponse>(400, "EMPTY_TIMESHEET", "Cannot submit a timesheet with no time entries.");

        var previous = timesheet.Status;
        timesheet.Status = TimesheetStatus.Submitted;

        tenantDb.TenantAuditEvents.Add(new TenantAuditEvent
        {
            Id = Guid.NewGuid(),
            EntityType = "Timesheet",
            EntityId = timesheet.Id.ToString(),
            BeforeJson = JsonSerializer.Serialize(new { Status = previous.ToString() }),
            AfterJson = JsonSerializer.Serialize(new { Status = timesheet.Status.ToString() }),
            ActorId = actorUserId,
            CorrelationId = correlationId,
            OccurredAt = DateTime.UtcNow
        });

        await tenantDb.SaveChangesAsync(cancellationToken);
        return new(true, 200, null, null, MapTimesheet(timesheet));
    }

    public async Task<TimeResult<TimesheetResponse>> ReviewTimesheetAsync(
        Guid tenantId,
        Guid timesheetId,
        Guid reviewerUserId,
        IReadOnlyList<string> reviewerRoles,
        ReviewTimesheetRequest request,
        string correlationId,
        CancellationToken cancellationToken = default)
    {
        if (!IsReviewer(reviewerRoles))
            return Fail<TimesheetResponse>(403, "FORBIDDEN", "Only managers, admins, or owners can review timesheets.");

        await using var tenantDb = await dbContextFactory.CreateForTenantAsync(tenantId, cancellationToken);

        var timesheet = await tenantDb.Timesheets
            .Include(t => t.Entries)
            .FirstOrDefaultAsync(t => t.Id == timesheetId, cancellationToken);

        if (timesheet is null)
            return Fail<TimesheetResponse>(404, "TIMESHEET_NOT_FOUND", "Timesheet not found.");

        var decision = (request.Decision ?? string.Empty).Trim();
        var previousStatus = timesheet.Status;

        switch (decision.ToLowerInvariant())
        {
            case "approve":
                if (timesheet.Status != TimesheetStatus.Submitted)
                    return Fail<TimesheetResponse>(409, "INVALID_TRANSITION", "Only submitted timesheets can be approved.");
                timesheet.Status = TimesheetStatus.Approved;
                timesheet.ReviewedBy = reviewerUserId;
                timesheet.ReviewedAt = DateTime.UtcNow;
                break;

            case "reject":
                if (timesheet.Status != TimesheetStatus.Submitted)
                    return Fail<TimesheetResponse>(409, "INVALID_TRANSITION", "Only submitted timesheets can be rejected.");
                timesheet.Status = TimesheetStatus.Rejected;
                timesheet.ReviewedBy = reviewerUserId;
                timesheet.ReviewedAt = DateTime.UtcNow;
                break;

            case "reopen":
                if (timesheet.Status != TimesheetStatus.Approved)
                    return Fail<TimesheetResponse>(409, "INVALID_TRANSITION", "Only approved timesheets can be reopened.");
                if (string.IsNullOrWhiteSpace(request.Reason))
                    return Fail<TimesheetResponse>(400, "REASON_REQUIRED", "A reason is required to reopen an approved timesheet.");
                timesheet.Status = TimesheetStatus.Draft;
                timesheet.ReviewedBy = reviewerUserId;
                timesheet.ReviewedAt = DateTime.UtcNow;
                break;

            default:
                return Fail<TimesheetResponse>(400, "INVALID_DECISION", "Decision must be Approve, Reject, or Reopen.");
        }

        tenantDb.TenantAuditEvents.Add(new TenantAuditEvent
        {
            Id = Guid.NewGuid(),
            EntityType = "Timesheet",
            EntityId = timesheet.Id.ToString(),
            BeforeJson = JsonSerializer.Serialize(new { Status = previousStatus.ToString() }),
            AfterJson = JsonSerializer.Serialize(new { Status = timesheet.Status.ToString(), request.Reason }),
            ActorId = reviewerUserId,
            CorrelationId = correlationId,
            OccurredAt = DateTime.UtcNow
        });

        await tenantDb.SaveChangesAsync(cancellationToken);
        return new(true, 200, null, null, MapTimesheet(timesheet));
    }

    public async Task<IReadOnlyList<TimesheetResponse>> ListMyTimesheetsAsync(
        Guid tenantId,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        await using var tenantDb = await dbContextFactory.CreateForTenantAsync(tenantId, cancellationToken);

        var items = await tenantDb.Timesheets
            .AsNoTracking()
            .Include(t => t.Entries)
            .Where(t => t.ExternalUserId == userId)
            .OrderByDescending(t => t.WeekStart)
            .ToListAsync(cancellationToken);

        return items.Select(MapTimesheet).ToList();
    }

    private static DateOnly GetMonday(DateOnly date)
    {
        var diff = ((int)date.DayOfWeek - (int)DayOfWeek.Monday + 7) % 7;
        return date.AddDays(-diff);
    }

    private static bool IsPrivileged(IReadOnlyList<string> roles) =>
        roles.Any(r => r.Equals("TenantOwner", StringComparison.OrdinalIgnoreCase) ||
                         r.Equals("TenantAdmin", StringComparison.OrdinalIgnoreCase));

    private static bool IsReviewer(IReadOnlyList<string> roles) =>
        IsPrivileged(roles) || roles.Any(r => r.Equals("ProjectManager", StringComparison.OrdinalIgnoreCase));

    private static TimesheetResponse MapTimesheet(Timesheet t) =>
        new(
            t.Id,
            t.ExternalUserId,
            t.WeekStart,
            t.Status.ToString(),
            t.ReviewedBy,
            t.ReviewedAt,
            t.Entries.Sum(e => e.Hours),
            t.Entries
                .OrderBy(e => e.WorkDate)
                .Select(e => new TimeEntryResponse(e.Id, e.TimesheetId, e.TaskId, e.WorkDate, e.Hours, e.Notes))
                .ToList());

    private static TimeResult<T> Fail<T>(int status, string code, string msg) =>
        new(false, status, code, msg, default);
}
