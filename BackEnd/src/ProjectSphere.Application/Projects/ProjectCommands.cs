using ProjectSphere.Application.Tenancy;
using ProjectSphere.Contracts.Projects;

namespace ProjectSphere.Application.Projects;

public sealed record ProjectOperationResult(
    bool Success,
    int StatusCode,
    string? ErrorCode,
    string? ErrorMessage,
    ProjectDetailResponse? Data);

public interface ITenantProjectCommands
{
    Task<ProjectOperationResult> CreateProjectAsync(
        Guid tenantId,
        Guid actorUserId,
        IReadOnlyList<string> roles,
        CreateProjectRequest request,
        string correlationId,
        CancellationToken cancellationToken = default);

    Task<ProjectOperationResult> UpdateProjectAsync(
        Guid tenantId,
        Guid projectId,
        Guid actorUserId,
        IReadOnlyList<string> roles,
        UpdateProjectRequest request,
        string correlationId,
        CancellationToken cancellationToken = default);
}

public sealed class CreateProjectCommand(
    ITenantContext tenantContext,
    ITenantProjectCommands commands)
{
    public async Task<ProjectOperationResult> ExecuteAsync(
        CreateProjectRequest request,
        string correlationId,
        CancellationToken cancellationToken = default)
    {
        if (!tenantContext.IsResolved || tenantContext.Current is null)
            return new(false, 403, "TENANT_CONTEXT_MISSING", "Tenant context was not resolved.", null);

        var ctx = tenantContext.Current;
        return await commands.CreateProjectAsync(
            ctx.TenantId, ctx.UserId, ctx.Roles, request, correlationId, cancellationToken);
    }
}

public sealed class UpdateProjectCommand(
    ITenantContext tenantContext,
    ITenantProjectCommands commands)
{
    public async Task<ProjectOperationResult> ExecuteAsync(
        Guid projectId,
        UpdateProjectRequest request,
        string correlationId,
        CancellationToken cancellationToken = default)
    {
        if (!tenantContext.IsResolved || tenantContext.Current is null)
            return new(false, 403, "TENANT_CONTEXT_MISSING", "Tenant context was not resolved.", null);

        var ctx = tenantContext.Current;
        return await commands.UpdateProjectAsync(
            ctx.TenantId, projectId, ctx.UserId, ctx.Roles, request, correlationId, cancellationToken);
    }
}
