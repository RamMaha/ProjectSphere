namespace ProjectSphere.Contracts.Time;

public sealed record LogTimeEntryRequest(
    Guid TaskId,
    DateOnly WorkDate,
    decimal Hours,
    string? Notes);

public sealed record TimeEntryResponse(
    Guid Id,
    Guid TimesheetId,
    Guid TaskId,
    DateOnly WorkDate,
    decimal Hours,
    string? Notes);

public sealed record TimesheetResponse(
    Guid Id,
    Guid ExternalUserId,
    DateOnly WeekStart,
    string Status,
    Guid? ReviewedBy,
    DateTime? ReviewedAt,
    decimal TotalHours,
    IReadOnlyList<TimeEntryResponse> Entries);

public sealed record ReviewTimesheetRequest(
    string Decision, // "Approve" | "Reject" | "Reopen"
    string? Reason);
