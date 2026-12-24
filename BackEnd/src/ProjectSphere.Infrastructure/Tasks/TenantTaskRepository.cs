using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ProjectSphere.Application.Tasks;
using ProjectSphere.Contracts.Tasks;
using ProjectSphere.Domain.Catalog;
using ProjectSphere.Domain.Tenant;
using ProjectSphere.Infrastructure.Persistence.Catalog;
using ProjectSphere.Infrastructure.Persistence.Tenant;

namespace ProjectSphere.Infrastructure.Tasks;

public sealed class TenantTaskRepository(
    ITenantDbContextFactory dbContextFactory,
    PlatformCatalogDbContext catalogDb) : ITenantTaskRepository
{
    public async Task<IReadOnlyList<TaskSummaryResponse>> ListProjectTasksAsync(
        Guid tenantId,
        Guid projectId,
        Guid actorUserId,
        IReadOnlyList<string> roles,
        CancellationToken cancellationToken = default)
    {
        await using var tenantDb = await dbContextFactory.CreateForTenantAsync(tenantId, cancellationToken);

        if (!await CanAccessProjectAsync(tenantDb, projectId, actorUserId, roles, cancellationToken))
            return [];

        return await (
            from t in tenantDb.Tasks.AsNoTracking()
            join s in tenantDb.TaskStatuses.AsNoTracking() on t.StatusId equals s.Id
            where t.ProjectId == projectId
            orderby s.Ordering, t.Priority, t.Title
            select new TaskSummaryResponse(
                t.Id, t.ProjectId, t.ParentTaskId, t.MilestoneId, t.StatusId, s.Name,
                t.Title, t.AssigneeExternalUserId, t.Priority, t.DueDate, t.EstimatedHours,
                Convert.ToBase64String(t.RowVersion)))
            .ToListAsync(cancellationToken);
    }

    public async Task<TaskResult<TaskSummaryResponse>> CreateTaskAsync(
        Guid tenantId,
        Guid projectId,
        Guid actorUserId,
        IReadOnlyList<string> roles,
        CreateTaskRequest request,
        string correlationId,
        CancellationToken cancellationToken = default)
    {
        var title = (request.Title ?? string.Empty).Trim();
        if (title.Length < 2)
            return Fail<TaskSummaryResponse>(400, "INVALID_TITLE", "Task title must be at least 2 characters.");

        if (request.EstimatedHours is < 0)
            return Fail<TaskSummaryResponse>(400, "INVALID_HOURS", "EstimatedHours cannot be negative.");

        await using var tenantDb = await dbContextFactory.CreateForTenantAsync(tenantId, cancellationToken);

        var project = await tenantDb.Projects.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == projectId, cancellationToken);
        if (project is null)
            return Fail<TaskSummaryResponse>(404, "PROJECT_NOT_FOUND", "Project not found in this tenant.");

        if (project.Status == ProjectStatus.Archived)
            return Fail<TaskSummaryResponse>(409, "PROJECT_ARCHIVED", "Cannot create tasks in an archived project.");

        if (!await CanAccessProjectAsync(tenantDb, projectId, actorUserId, roles, cancellationToken))
            return Fail<TaskSummaryResponse>(403, "FORBIDDEN", "Not authorised to add tasks to this project.");

        var status = await tenantDb.TaskStatuses.AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == request.StatusId && (s.ProjectId == null || s.ProjectId == projectId), cancellationToken);
        if (status is null)
            return Fail<TaskSummaryResponse>(400, "INVALID_STATUS", "Task status does not belong to this project or tenant defaults.");

        if (request.ParentTaskId is not null)
        {
            var parentExists = await tenantDb.Tasks.AsNoTracking()
                .AnyAsync(t => t.Id == request.ParentTaskId && t.ProjectId == projectId, cancellationToken);
            if (!parentExists)
                return Fail<TaskSummaryResponse>(400, "INVALID_PARENT_TASK", "Parent task must exist in the same project.");
        }

        if (request.MilestoneId is not null)
        {
            var milestoneExists = await tenantDb.Milestones.AsNoTracking()
                .AnyAsync(m => m.Id == request.MilestoneId && m.ProjectId == projectId, cancellationToken);
            if (!milestoneExists)
                return Fail<TaskSummaryResponse>(400, "INVALID_MILESTONE", "Milestone must belong to the same project.");
        }

        // AC-08: Reject task assignment to inactive or cross-tenant users
        if (request.AssigneeExternalUserId is not null)
        {
            var isValidAssignee = await IsActiveTenantAndProjectMemberAsync(
                tenantDb, tenantId, projectId, request.AssigneeExternalUserId.Value, cancellationToken);
            if (!isValidAssignee)
                return Fail<TaskSummaryResponse>(400, "INVALID_ASSIGNEE", "Assignee must be an active member of this tenant and project.");
        }

        var now = DateTime.UtcNow;
        var task = new TaskItem
        {
            Id = Guid.NewGuid(),
            ProjectId = projectId,
            ParentTaskId = request.ParentTaskId,
            MilestoneId = request.MilestoneId,
            StatusId = request.StatusId,
            Title = title,
            Description = request.Description?.Trim(),
            AssigneeExternalUserId = request.AssigneeExternalUserId,
            Priority = request.Priority,
            DueDate = request.DueDate,
            EstimatedHours = request.EstimatedHours
        };

        tenantDb.Tasks.Add(task);
        tenantDb.ActivityEvents.Add(new ActivityEvent
        {
            Id = Guid.NewGuid(),
            ProjectId = projectId,
            EntityType = "Task",
            EntityId = task.Id,
            Action = "TASK_CREATED",
            ActorExternalUserId = actorUserId,
            OccurredAt = now
        });

        await tenantDb.SaveChangesAsync(cancellationToken);

        return new(true, 201, null, null, new TaskSummaryResponse(
            task.Id, task.ProjectId, task.ParentTaskId, task.MilestoneId, task.StatusId, status.Name,
            task.Title, task.AssigneeExternalUserId, task.Priority, task.DueDate, task.EstimatedHours,
            Convert.ToBase64String(task.RowVersion)));
    }

    public async Task<TaskResult<TaskSummaryResponse>> UpdateTaskAsync(
        Guid tenantId,
        Guid taskId,
        Guid actorUserId,
        IReadOnlyList<string> roles,
        UpdateTaskRequest request,
        string correlationId,
        CancellationToken cancellationToken = default)
    {
        var title = (request.Title ?? string.Empty).Trim();
        if (title.Length < 2)
            return Fail<TaskSummaryResponse>(400, "INVALID_TITLE", "Task title must be at least 2 characters.");

        byte[] originalRowVersion;
        try
        {
            originalRowVersion = Convert.FromBase64String(request.RowVersionBase64);
        }
        catch (FormatException)
        {
            return Fail<TaskSummaryResponse>(400, "INVALID_ROW_VERSION", "RowVersionBase64 must be valid base64.");
        }

        await using var tenantDb = await dbContextFactory.CreateForTenantAsync(tenantId, cancellationToken);

        var task = await tenantDb.Tasks.FirstOrDefaultAsync(t => t.Id == taskId, cancellationToken);
        if (task is null)
            return Fail<TaskSummaryResponse>(404, "TASK_NOT_FOUND", "Task not found in this tenant.");

        if (!await CanAccessProjectAsync(tenantDb, task.ProjectId, actorUserId, roles, cancellationToken))
            return Fail<TaskSummaryResponse>(403, "FORBIDDEN", "Not authorised to update tasks in this project.");

        var status = await tenantDb.TaskStatuses.AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == request.StatusId && (s.ProjectId == null || s.ProjectId == task.ProjectId), cancellationToken);
        if (status is null)
            return Fail<TaskSummaryResponse>(400, "INVALID_STATUS", "Invalid task status for this project.");

        if (request.AssigneeExternalUserId is not null)
        {
            var isValidAssignee = await IsActiveTenantAndProjectMemberAsync(
                tenantDb, tenantId, task.ProjectId, request.AssigneeExternalUserId.Value, cancellationToken);
            if (!isValidAssignee)
                return Fail<TaskSummaryResponse>(400, "INVALID_ASSIGNEE", "Assignee must be an active member of this tenant and project.");
        }

        var oldStatusId = task.StatusId;
        var beforeJson = JsonSerializer.Serialize(new { task.Title, task.StatusId, task.AssigneeExternalUserId, task.Priority });

        tenantDb.Entry(task).Property(t => t.RowVersion).OriginalValue = originalRowVersion;

        task.StatusId = request.StatusId;
        task.Title = title;
        task.Description = request.Description?.Trim();
        task.AssigneeExternalUserId = request.AssigneeExternalUserId;
        task.Priority = request.Priority;
        task.DueDate = request.DueDate;
        task.EstimatedHours = request.EstimatedHours;

        var now = DateTime.UtcNow;
        if (oldStatusId != request.StatusId)
        {
            tenantDb.ActivityEvents.Add(new ActivityEvent
            {
                Id = Guid.NewGuid(),
                ProjectId = task.ProjectId,
                EntityType = "Task",
                EntityId = task.Id,
                Action = $"KANBAN_MOVED:{oldStatusId}->{request.StatusId}",
                ActorExternalUserId = actorUserId,
                OccurredAt = now
            });
        }

        tenantDb.TenantAuditEvents.Add(new TenantAuditEvent
        {
            Id = Guid.NewGuid(),
            EntityType = "Task",
            EntityId = task.Id.ToString(),
            BeforeJson = beforeJson,
            AfterJson = JsonSerializer.Serialize(new { task.Title, task.StatusId, task.AssigneeExternalUserId, task.Priority }),
            ActorId = actorUserId,
            CorrelationId = correlationId,
            OccurredAt = now
        });

        try
        {
            await tenantDb.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Fail<TaskSummaryResponse>(409, "CONCURRENCY_CONFLICT", "Task was updated concurrently. Reload and retry.");
        }

        return new(true, 200, null, null, new TaskSummaryResponse(
            task.Id, task.ProjectId, task.ParentTaskId, task.MilestoneId, task.StatusId, status.Name,
            task.Title, task.AssigneeExternalUserId, task.Priority, task.DueDate, task.EstimatedHours,
            Convert.ToBase64String(task.RowVersion)));
    }

    public async Task<TaskResult<bool>> DeleteTaskAsync(
        Guid tenantId,
        Guid taskId,
        Guid actorUserId,
        IReadOnlyList<string> roles,
        string correlationId,
        CancellationToken cancellationToken = default)
    {
        await using var tenantDb = await dbContextFactory.CreateForTenantAsync(tenantId, cancellationToken);

        var task = await tenantDb.Tasks.FirstOrDefaultAsync(t => t.Id == taskId, cancellationToken);
        if (task is null)
            return new(false, 404, "TASK_NOT_FOUND", "Task not found.", false);

        if (!await CanAccessProjectAsync(tenantDb, task.ProjectId, actorUserId, roles, cancellationToken))
            return new(false, 403, "FORBIDDEN", "Not authorised to delete this task.", false);

        tenantDb.Tasks.Remove(task);
        tenantDb.TenantAuditEvents.Add(new TenantAuditEvent
        {
            Id = Guid.NewGuid(),
            EntityType = "Task",
            EntityId = task.Id.ToString(),
            BeforeJson = JsonSerializer.Serialize(new { task.Title, task.ProjectId }),
            ActorId = actorUserId,
            CorrelationId = correlationId,
            OccurredAt = DateTime.UtcNow
        });

        await tenantDb.SaveChangesAsync(cancellationToken);
        return new(true, 200, null, null, true);
    }

    public async Task<TaskResult<TaskDependencyResponse>> AddDependencyAsync(
        Guid tenantId,
        Guid actorUserId,
        IReadOnlyList<string> roles,
        CreateTaskDependencyRequest request,
        string correlationId,
        CancellationToken cancellationToken = default)
    {
        if (request.PredecessorId == request.SuccessorId)
            return Fail<TaskDependencyResponse>(400, "SELF_DEPENDENCY", "A task cannot depend on itself.");

        await using var tenantDb = await dbContextFactory.CreateForTenantAsync(tenantId, cancellationToken);

        var taskIds = await tenantDb.Tasks.AsNoTracking()
            .Where(t => t.Id == request.PredecessorId || t.Id == request.SuccessorId)
            .Select(t => new { t.Id, t.ProjectId })
            .ToListAsync(cancellationToken);

        if (taskIds.Count != 2)
            return Fail<TaskDependencyResponse>(404, "TASK_NOT_FOUND", "Both predecessor and successor tasks must exist.");

        if (taskIds[0].ProjectId != taskIds[1].ProjectId)
            return Fail<TaskDependencyResponse>(400, "CROSS_PROJECT_DEPENDENCY", "Dependencies must stay within the same project.");

        if (!await CanAccessProjectAsync(tenantDb, taskIds[0].ProjectId, actorUserId, roles, cancellationToken))
            return Fail<TaskDependencyResponse>(403, "FORBIDDEN", "Not authorised to link tasks in this project.");

        var exists = await tenantDb.TaskDependencies.AnyAsync(
            d => d.PredecessorId == request.PredecessorId && d.SuccessorId == request.SuccessorId,
            cancellationToken);
        if (exists)
            return Fail<TaskDependencyResponse>(409, "DUPLICATE_DEPENDENCY", "Dependency already exists.");

        // Cycle check: if SuccessorId can reach PredecessorId via existing edges, adding edge adds a cycle
        if (await CreatesCycleAsync(tenantDb, request.SuccessorId, request.PredecessorId, cancellationToken))
            return Fail<TaskDependencyResponse>(409, "CYCLIC_DEPENDENCY", "Adding this dependency would create a cycle.");

        var edge = new TaskDependency
        {
            PredecessorId = request.PredecessorId,
            SuccessorId = request.SuccessorId,
            DependencyType = string.IsNullOrWhiteSpace(request.DependencyType) ? "FinishToStart" : request.DependencyType.Trim()
        };

        tenantDb.TaskDependencies.Add(edge);
        tenantDb.TenantAuditEvents.Add(new TenantAuditEvent
        {
            Id = Guid.NewGuid(),
            EntityType = "TaskDependency",
            EntityId = $"{edge.PredecessorId}->{edge.SuccessorId}",
            AfterJson = JsonSerializer.Serialize(edge),
            ActorId = actorUserId,
            CorrelationId = correlationId,
            OccurredAt = DateTime.UtcNow
        });

        await tenantDb.SaveChangesAsync(cancellationToken);

        return new(true, 201, null, null, new TaskDependencyResponse(
            edge.PredecessorId, edge.SuccessorId, edge.DependencyType));
    }

    private static async Task<bool> CreatesCycleAsync(
        TenantDbContext tenantDb,
        Guid startId,
        Guid targetId,
        CancellationToken cancellationToken)
    {
        var edges = await tenantDb.TaskDependencies.AsNoTracking()
            .Select(d => new { d.PredecessorId, d.SuccessorId })
            .ToListAsync(cancellationToken);

        var adj = edges
            .GroupBy(e => e.PredecessorId)
            .ToDictionary(g => g.Key, g => g.Select(x => x.SuccessorId).ToList());

        var visited = new HashSet<Guid>();
        var stack = new Stack<Guid>();
        stack.Push(startId);

        while (stack.Count > 0)
        {
            var current = stack.Pop();
            if (current == targetId) return true;
            if (!visited.Add(current)) continue;

            if (adj.TryGetValue(current, out var neighbors))
            {
                foreach (var n in neighbors)
                    stack.Push(n);
            }
        }

        return false;
    }

    private static async Task<bool> CanAccessProjectAsync(
        TenantDbContext tenantDb,
        Guid projectId,
        Guid actorUserId,
        IReadOnlyList<string> roles,
        CancellationToken cancellationToken)
    {
        if (roles.Any(r => r.Equals("TenantOwner", StringComparison.OrdinalIgnoreCase) ||
                         r.Equals("TenantAdmin", StringComparison.OrdinalIgnoreCase)))
            return true;

        return await tenantDb.Projects.AsNoTracking()
            .AnyAsync(p => p.Id == projectId &&
                           (p.ManagerExternalUserId == actorUserId ||
                            p.Members.Any(m => m.ExternalUserId == actorUserId)), cancellationToken);
    }

    private async Task<bool> IsActiveTenantAndProjectMemberAsync(
        TenantDbContext tenantDb,
        Guid tenantId,
        Guid projectId,
        Guid candidateUserId,
        CancellationToken cancellationToken)
    {
        var activeInCatalog = await catalogDb.TenantMemberships.AsNoTracking()
            .AnyAsync(m => m.TenantId == tenantId && m.UserId == candidateUserId && m.State == MembershipState.Active, cancellationToken);
        if (!activeInCatalog) return false;

        return await tenantDb.ProjectMembers.AsNoTracking()
            .AnyAsync(pm => pm.ProjectId == projectId && pm.ExternalUserId == candidateUserId, cancellationToken);
    }

    private static TaskResult<T> Fail<T>(int status, string code, string msg) =>
        new(false, status, code, msg, default);
}
