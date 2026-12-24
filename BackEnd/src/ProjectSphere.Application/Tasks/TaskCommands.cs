using ProjectSphere.Application.Tenancy;
using ProjectSphere.Contracts.Tasks;

namespace ProjectSphere.Application.Tasks;

public sealed class ListProjectTasksQuery(
    ITenantContext tenantContext,
    ITenantTaskRepository repository)
{
    public async Task<TaskResult<IReadOnlyList<TaskSummaryResponse>>> ExecuteAsync(
        Guid projectId,
        CancellationToken cancellationToken = default)
    {
        if (!tenantContext.IsResolved || tenantContext.Current is null)
            return new(false, 403, "TENANT_CONTEXT_MISSING", "Tenant context was not resolved.", null);

        var ctx = tenantContext.Current;
        var items = await repository.ListProjectTasksAsync(
            ctx.TenantId, projectId, ctx.UserId, ctx.Roles, cancellationToken);

        return new(true, 200, null, null, items);
    }
}

public sealed class CreateTaskCommand(
    ITenantContext tenantContext,
    ITenantTaskRepository repository)
{
    public async Task<TaskResult<TaskSummaryResponse>> ExecuteAsync(
        Guid projectId,
        CreateTaskRequest request,
        string correlationId,
        CancellationToken cancellationToken = default)
    {
        if (!tenantContext.IsResolved || tenantContext.Current is null)
            return new(false, 403, "TENANT_CONTEXT_MISSING", "Tenant context was not resolved.", null);

        var ctx = tenantContext.Current;
        return await repository.CreateTaskAsync(
            ctx.TenantId, projectId, ctx.UserId, ctx.Roles, request, correlationId, cancellationToken);
    }
}

public sealed class UpdateTaskCommand(
    ITenantContext tenantContext,
    ITenantTaskRepository repository)
{
    public async Task<TaskResult<TaskSummaryResponse>> ExecuteAsync(
        Guid taskId,
        UpdateTaskRequest request,
        string correlationId,
        CancellationToken cancellationToken = default)
    {
        if (!tenantContext.IsResolved || tenantContext.Current is null)
            return new(false, 403, "TENANT_CONTEXT_MISSING", "Tenant context was not resolved.", null);

        var ctx = tenantContext.Current;
        return await repository.UpdateTaskAsync(
            ctx.TenantId, taskId, ctx.UserId, ctx.Roles, request, correlationId, cancellationToken);
    }
}

public sealed class DeleteTaskCommand(
    ITenantContext tenantContext,
    ITenantTaskRepository repository)
{
    public async Task<TaskResult<bool>> ExecuteAsync(
        Guid taskId,
        string correlationId,
        CancellationToken cancellationToken = default)
    {
        if (!tenantContext.IsResolved || tenantContext.Current is null)
            return new(false, 403, "TENANT_CONTEXT_MISSING", "Tenant context was not resolved.", false);

        var ctx = tenantContext.Current;
        return await repository.DeleteTaskAsync(
            ctx.TenantId, taskId, ctx.UserId, ctx.Roles, correlationId, cancellationToken);
    }
}

public sealed class AddTaskDependencyCommand(
    ITenantContext tenantContext,
    ITenantTaskRepository repository)
{
    public async Task<TaskResult<TaskDependencyResponse>> ExecuteAsync(
        CreateTaskDependencyRequest request,
        string correlationId,
        CancellationToken cancellationToken = default)
    {
        if (!tenantContext.IsResolved || tenantContext.Current is null)
            return new(false, 403, "TENANT_CONTEXT_MISSING", "Tenant context was not resolved.", null);

        var ctx = tenantContext.Current;
        return await repository.AddDependencyAsync(
            ctx.TenantId, ctx.UserId, ctx.Roles, request, correlationId, cancellationToken);
    }
}
