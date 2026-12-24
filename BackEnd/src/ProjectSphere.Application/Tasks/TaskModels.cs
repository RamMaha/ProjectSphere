using ProjectSphere.Contracts.Tasks;

namespace ProjectSphere.Application.Tasks;

public sealed record TaskResult<T>(
    bool Success,
    int StatusCode,
    string? ErrorCode,
    string? ErrorMessage,
    T? Data);

public interface ITenantTaskRepository
{
    Task<IReadOnlyList<TaskSummaryResponse>> ListProjectTasksAsync(
        Guid tenantId,
        Guid projectId,
        Guid actorUserId,
        IReadOnlyList<string> roles,
        CancellationToken cancellationToken = default);

    Task<TaskResult<TaskSummaryResponse>> CreateTaskAsync(
        Guid tenantId,
        Guid projectId,
        Guid actorUserId,
        IReadOnlyList<string> roles,
        CreateTaskRequest request,
        string correlationId,
        CancellationToken cancellationToken = default);

    Task<TaskResult<TaskSummaryResponse>> UpdateTaskAsync(
        Guid tenantId,
        Guid taskId,
        Guid actorUserId,
        IReadOnlyList<string> roles,
        UpdateTaskRequest request,
        string correlationId,
        CancellationToken cancellationToken = default);

    Task<TaskResult<bool>> DeleteTaskAsync(
        Guid tenantId,
        Guid taskId,
        Guid actorUserId,
        IReadOnlyList<string> roles,
        string correlationId,
        CancellationToken cancellationToken = default);

    Task<TaskResult<TaskDependencyResponse>> AddDependencyAsync(
        Guid tenantId,
        Guid actorUserId,
        IReadOnlyList<string> roles,
        CreateTaskDependencyRequest request,
        string correlationId,
        CancellationToken cancellationToken = default);
}
