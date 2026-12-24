namespace ProjectSphere.Contracts.Projects;

public sealed record ProjectSummaryResponse(
    Guid Id,
    string Code,
    string Name,
    string Status,
    int Priority,
    DateOnly StartDate,
    DateOnly EndDate);

public sealed record ProjectDetailResponse(
    Guid Id,
    string Code,
    string Name,
    string? Description,
    Guid ManagerExternalUserId,
    DateOnly StartDate,
    DateOnly EndDate,
    string Status,
    int Priority,
    string RowVersionBase64);

public sealed record CreateProjectRequest(
    string Code,
    string Name,
    string? Description,
    DateOnly StartDate,
    DateOnly EndDate,
    int Priority = 2);

public sealed record UpdateProjectRequest(
    string Name,
    string? Description,
    DateOnly StartDate,
    DateOnly EndDate,
    string Status,
    int Priority,
    string RowVersionBase64);
