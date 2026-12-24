namespace ProjectSphere.Domain.Tenant;

public enum ProjectStatus
{
    Planned = 0,
    Active = 1,
    OnHold = 2,
    Completed = 3,
    Archived = 4
}

public enum MilestoneStatus
{
    Pending = 0,
    InProgress = 1,
    Completed = 2,
    Missed = 3
}

public enum TimesheetStatus
{
    Draft = 0,
    Submitted = 1,
    Approved = 2,
    Rejected = 3
}

public enum ExpenseStatus
{
    Draft = 0,
    Submitted = 1,
    Approved = 2,
    Rejected = 3
}

public sealed class TenantSetting
{
    public Guid Id { get; set; }
    public string DisplayName { get; set; } = string.Empty;
    public string TimeZone { get; set; } = "UTC";
    public string Currency { get; set; } = "USD";
    public string WorkWeek { get; set; } = "Mon-Fri";
}

public sealed class Team
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public Guid? LeadExternalUserId { get; set; }
    public string Status { get; set; } = "Active";
    public ICollection<TeamMember> Members { get; set; } = [];
}

public sealed class TeamMember
{
    public Guid TeamId { get; set; }
    public Guid ExternalUserId { get; set; }
    public DateTime JoinedAt { get; set; }
    public Team? Team { get; set; }
}

public sealed class Project
{
    public Guid Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public Guid ManagerExternalUserId { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public ProjectStatus Status { get; set; }
    public int Priority { get; set; }
    public byte[] RowVersion { get; set; } = [];

    public ICollection<ProjectMember> Members { get; set; } = [];
    public ICollection<Milestone> Milestones { get; set; } = [];
    public ICollection<TaskItem> Tasks { get; set; } = [];
}

public sealed class ProjectMember
{
    public Guid ProjectId { get; set; }
    public Guid ExternalUserId { get; set; }
    public string LocalRole { get; set; } = "Member";
    public DateTime JoinedAt { get; set; }
    public Project? Project { get; set; }
}

public sealed class Milestone
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public string Name { get; set; } = string.Empty;
    public DateOnly DueDate { get; set; }
    public MilestoneStatus Status { get; set; }
    public DateTime? CompletedAt { get; set; }
    public Project? Project { get; set; }
}

public sealed class TaskStatusColumn
{
    public Guid Id { get; set; }
    public Guid? ProjectId { get; set; }
    public string Name { get; set; } = string.Empty;
    public int Ordering { get; set; }
    public bool IsDone { get; set; }
}

public sealed class TaskItem
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public Guid? ParentTaskId { get; set; }
    public Guid? MilestoneId { get; set; }
    public Guid StatusId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public Guid? AssigneeExternalUserId { get; set; }
    public int Priority { get; set; }
    public DateOnly? DueDate { get; set; }
    public decimal? EstimatedHours { get; set; }
    public byte[] RowVersion { get; set; } = [];

    public Project? Project { get; set; }
    public TaskStatusColumn? Status { get; set; }
}

public sealed class TaskDependency
{
    public Guid PredecessorId { get; set; }
    public Guid SuccessorId { get; set; }
    public string DependencyType { get; set; } = "FinishToStart";
}

public sealed class TaskComment
{
    public Guid Id { get; set; }
    public Guid TaskId { get; set; }
    public Guid AuthorExternalUserId { get; set; }
    public string Body { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public DateTime? DeletedAt { get; set; }
}

public sealed class Attachment
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public Guid? TaskId { get; set; }
    public string BlobKey { get; set; } = string.Empty;
    public string FileName { get; set; } = string.Empty;
    public string MimeType { get; set; } = string.Empty;
    public long Bytes { get; set; }
    public string ScanState { get; set; } = "Pending";
    public Guid UploadedBy { get; set; }
}

public sealed class CapacityPolicy
{
    public Guid Id { get; set; }
    public Guid ExternalUserId { get; set; }
    public decimal WeeklyHours { get; set; }
    public DateOnly ValidFrom { get; set; }
    public DateOnly? ValidTo { get; set; }
}

public sealed class ResourceAllocation
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public Guid ExternalUserId { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public int AllocationPercent { get; set; }
}

public sealed class Timesheet
{
    public Guid Id { get; set; }
    public Guid ExternalUserId { get; set; }
    public DateOnly WeekStart { get; set; }
    public TimesheetStatus Status { get; set; }
    public Guid? ReviewedBy { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public ICollection<TimeEntry> Entries { get; set; } = [];
}

public sealed class TimeEntry
{
    public Guid Id { get; set; }
    public Guid TimesheetId { get; set; }
    public Guid TaskId { get; set; }
    public DateOnly WorkDate { get; set; }
    public decimal Hours { get; set; }
    public string? Notes { get; set; }
    public Timesheet? Timesheet { get; set; }
}

public sealed class ProjectBudget
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public decimal ApprovedAmount { get; set; }
    public string Currency { get; set; } = "USD";
    public Guid ApprovedBy { get; set; }
    public DateTime ApprovedAt { get; set; }
}

public sealed class ExpenseCategory
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public bool Active { get; set; }
}

public sealed class Expense
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public Guid CategoryId { get; set; }
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "USD";
    public DateOnly ExpenseDate { get; set; }
    public Guid SubmittedBy { get; set; }
    public ExpenseStatus Status { get; set; }
}

public sealed class NotificationItem
{
    public Guid Id { get; set; }
    public Guid RecipientExternalUserId { get; set; }
    public string Type { get; set; } = string.Empty;
    public string ReferenceType { get; set; } = string.Empty;
    public Guid ReferenceId { get; set; }
    public DateTime? ReadAt { get; set; }
}

public sealed class ActivityEvent
{
    public Guid Id { get; set; }
    public Guid? ProjectId { get; set; }
    public string EntityType { get; set; } = string.Empty;
    public Guid EntityId { get; set; }
    public string Action { get; set; } = string.Empty;
    public Guid ActorExternalUserId { get; set; }
    public DateTime OccurredAt { get; set; }
}

public sealed class TenantAuditEvent
{
    public Guid Id { get; set; }
    public string EntityType { get; set; } = string.Empty;
    public string EntityId { get; set; } = string.Empty;
    public string? BeforeJson { get; set; }
    public string? AfterJson { get; set; }
    public Guid ActorId { get; set; }
    public string CorrelationId { get; set; } = string.Empty;
    public DateTime OccurredAt { get; set; }
}

public sealed class OutboxMessage
{
    public Guid Id { get; set; }
    public string EventType { get; set; } = string.Empty;
    public Guid EventId { get; set; }
    public string Payload { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public DateTime? ProcessedAt { get; set; }
    public int Attempts { get; set; }
}
