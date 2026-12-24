namespace ProjectSphere.Contracts.Tasks;

public sealed record TaskSummaryResponse(
    Guid Id,
    Guid ProjectId,
    Guid? ParentTaskId,
    Guid? MilestoneId,
    Guid StatusId,
    string StatusName,
    string Title,
    Guid? AssigneeExternalUserId,
    int Priority,
    DateOnly? DueDate,
    decimal? EstimatedHours,
    string RowVersionBase64);

public sealed record CreateTaskRequest(
    Guid? ParentTaskId,
    Guid? MilestoneId,
    Guid StatusId,
    string Title,
    string? Description,
    Guid? AssigneeExternalUserId,
    int Priority = 2,
    DateOnly? DueDate = null,
    decimal? EstimatedHours = null);

public sealed record UpdateTaskRequest(
    Guid StatusId,
    string Title,
    string? Description,
    Guid? AssigneeExternalUserId,
    int Priority,
    DateOnly? DueDate,
    decimal? EstimatedHours,
    string RowVersionBase64);

public sealed record CreateTaskDependencyRequest(
    Guid PredecessorId,
    Guid SuccessorId,
    string DependencyType = "FinishToStart");

public sealed record TaskDependencyResponse(
    Guid PredecessorId,
    Guid SuccessorId,
    string DependencyType);
