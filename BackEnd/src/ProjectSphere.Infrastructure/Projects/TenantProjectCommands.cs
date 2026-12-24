using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ProjectSphere.Application.Projects;
using ProjectSphere.Contracts.Projects;
using ProjectSphere.Domain.Tenant;
using ProjectSphere.Infrastructure.Persistence.Tenant;

namespace ProjectSphere.Infrastructure.Projects;

public sealed class TenantProjectCommands(ITenantDbContextFactory dbContextFactory)
    : ITenantProjectCommands
{
    public async Task<ProjectOperationResult> CreateProjectAsync(
        Guid tenantId,
        Guid actorUserId,
        IReadOnlyList<string> roles,
        CreateProjectRequest request,
        string correlationId,
        CancellationToken cancellationToken = default)
    {
        if (!CanManageProjects(roles))
            return Fail(403, "FORBIDDEN", "Insufficient role to create projects.");

        var code = (request.Code ?? string.Empty).Trim().ToUpperInvariant();
        var name = (request.Name ?? string.Empty).Trim();

        if (code.Length < 2 || code.Length > 32)
            return Fail(400, "INVALID_CODE", "Project code must be 2 to 32 characters.");

        if (name.Length < 2)
            return Fail(400, "INVALID_NAME", "Project name must be at least 2 characters.");

        if (request.EndDate < request.StartDate)
            return Fail(400, "INVALID_DATES", "EndDate must be on or after StartDate.");

        await using var tenantDb = await dbContextFactory.CreateForTenantAsync(tenantId, cancellationToken);

        var codeExists = await tenantDb.Projects.AnyAsync(p => p.Code == code, cancellationToken);
        if (codeExists)
            return Fail(409, "DUPLICATE_PROJECT_CODE", $"Project code '{code}' already exists in this tenant.");

        var project = new Project
        {
            Id = Guid.NewGuid(),
            Code = code,
            Name = name,
            Description = request.Description?.Trim(),
            ManagerExternalUserId = actorUserId,
            StartDate = request.StartDate,
            EndDate = request.EndDate,
            Status = ProjectStatus.Planned,
            Priority = request.Priority
        };

        tenantDb.Projects.Add(project);
        tenantDb.ProjectMembers.Add(new ProjectMember
        {
            ProjectId = project.Id,
            ExternalUserId = actorUserId,
            LocalRole = "ProjectManager",
            JoinedAt = DateTime.UtcNow
        });

        tenantDb.TenantAuditEvents.Add(new TenantAuditEvent
        {
            Id = Guid.NewGuid(),
            EntityType = "Project",
            EntityId = project.Id.ToString(),
            AfterJson = JsonSerializer.Serialize(new { project.Code, project.Name, project.Status }),
            ActorId = actorUserId,
            CorrelationId = correlationId,
            OccurredAt = DateTime.UtcNow
        });

        await tenantDb.SaveChangesAsync(cancellationToken);

        return new(true, 201, null, null, MapDetail(project));
    }

    public async Task<ProjectOperationResult> UpdateProjectAsync(
        Guid tenantId,
        Guid projectId,
        Guid actorUserId,
        IReadOnlyList<string> roles,
        UpdateProjectRequest request,
        string correlationId,
        CancellationToken cancellationToken = default)
    {
        if (request.EndDate < request.StartDate)
            return Fail(400, "INVALID_DATES", "EndDate must be on or after StartDate.");

        if (!Enum.TryParse<ProjectStatus>(request.Status, ignoreCase: true, out var nextStatus))
            return Fail(400, "INVALID_STATUS", "Unknown project status.");

        byte[] originalRowVersion;
        try
        {
            originalRowVersion = Convert.FromBase64String(request.RowVersionBase64);
        }
        catch (FormatException)
        {
            return Fail(400, "INVALID_ROW_VERSION", "RowVersionBase64 must be a valid base64 token.");
        }

        await using var tenantDb = await dbContextFactory.CreateForTenantAsync(tenantId, cancellationToken);

        var project = await tenantDb.Projects
            .Include(p => p.Members)
            .FirstOrDefaultAsync(p => p.Id == projectId, cancellationToken);

        if (project is null)
            return Fail(404, "PROJECT_NOT_FOUND", "Project not found in this tenant.");

        var isAuthorized = CanManageProjects(roles) ||
                           project.ManagerExternalUserId == actorUserId ||
                           project.Members.Any(m => m.ExternalUserId == actorUserId && m.LocalRole == "ProjectManager");

        if (!isAuthorized)
            return Fail(403, "FORBIDDEN", "Not authorised to update this project.");

        var beforeSnapshot = JsonSerializer.Serialize(new
        {
            project.Name,
            project.Description,
            project.StartDate,
            project.EndDate,
            project.Status,
            project.Priority
        });

        // Bind caller's rowversion as the EF Core concurrency original value
        tenantDb.Entry(project).Property(p => p.RowVersion).OriginalValue = originalRowVersion;

        project.Name = request.Name.Trim();
        project.Description = request.Description?.Trim();
        project.StartDate = request.StartDate;
        project.EndDate = request.EndDate;
        project.Status = nextStatus;
        project.Priority = request.Priority;

        tenantDb.TenantAuditEvents.Add(new TenantAuditEvent
        {
            Id = Guid.NewGuid(),
            EntityType = "Project",
            EntityId = project.Id.ToString(),
            BeforeJson = beforeSnapshot,
            AfterJson = JsonSerializer.Serialize(new
            {
                project.Name,
                project.Description,
                project.StartDate,
                project.EndDate,
                project.Status,
                project.Priority
            }),
            ActorId = actorUserId,
            CorrelationId = correlationId,
            OccurredAt = DateTime.UtcNow
        });

        try
        {
            await tenantDb.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // AC-11: Stale rowversion returns 409 Conflict instead of silent overwrite
            return Fail(409, "CONCURRENCY_CONFLICT", "Project was modified by another request. Reload and retry.");
        }

        return new(true, 200, null, null, MapDetail(project));
    }

    private static bool CanManageProjects(IReadOnlyList<string> roles) =>
        roles.Any(r =>
            r.Equals("TenantOwner", StringComparison.OrdinalIgnoreCase) ||
            r.Equals("TenantAdmin", StringComparison.OrdinalIgnoreCase) ||
            r.Equals("ProjectManager", StringComparison.OrdinalIgnoreCase));

    private static ProjectDetailResponse MapDetail(Project p) =>
        new(
            p.Id,
            p.Code,
            p.Name,
            p.Description,
            p.ManagerExternalUserId,
            p.StartDate,
            p.EndDate,
            p.Status.ToString(),
            p.Priority,
            Convert.ToBase64String(p.RowVersion));

    private static ProjectOperationResult Fail(int code, string errorCode, string message) =>
        new(false, code, errorCode, message, null);
}
