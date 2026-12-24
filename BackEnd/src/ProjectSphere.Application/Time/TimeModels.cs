using ProjectSphere.Contracts.Time;

namespace ProjectSphere.Application.Time;

public sealed record TimeResult<T>(
    bool Success,
    int StatusCode,
    string? ErrorCode,
    string? ErrorMessage,
    T? Data);

public interface ITenantTimeRepository
{
    Task<TimeResult<TimesheetResponse>> LogTimeEntryAsync(
        Guid tenantId,
        Guid actorUserId,
        IReadOnlyList<string> roles,
        LogTimeEntryRequest request,
        string correlationId,
        CancellationToken cancellationToken = default);

    Task<TimeResult<TimesheetResponse>> SubmitTimesheetAsync(
        Guid tenantId,
        Guid timesheetId,
        Guid actorUserId,
        string correlationId,
        CancellationToken cancellationToken = default);

    Task<TimeResult<TimesheetResponse>> ReviewTimesheetAsync(
        Guid tenantId,
        Guid timesheetId,
        Guid reviewerUserId,
        IReadOnlyList<string> reviewerRoles,
        ReviewTimesheetRequest request,
        string correlationId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<TimesheetResponse>> ListMyTimesheetsAsync(
        Guid tenantId,
        Guid userId,
        CancellationToken cancellationToken = default);
}
