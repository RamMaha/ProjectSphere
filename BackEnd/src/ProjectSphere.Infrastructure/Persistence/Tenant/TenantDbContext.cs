using Microsoft.EntityFrameworkCore;
using ProjectSphere.Domain.Tenant;

namespace ProjectSphere.Infrastructure.Persistence.Tenant;

public sealed class TenantDbContext(DbContextOptions<TenantDbContext> options)
    : DbContext(options)
{
    public DbSet<TenantSetting> TenantSettings => Set<TenantSetting>();
    public DbSet<Team> Teams => Set<Team>();
    public DbSet<TeamMember> TeamMembers => Set<TeamMember>();
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<ProjectMember> ProjectMembers => Set<ProjectMember>();
    public DbSet<Milestone> Milestones => Set<Milestone>();
    public DbSet<TaskStatusColumn> TaskStatuses => Set<TaskStatusColumn>();
    public DbSet<TaskItem> Tasks => Set<TaskItem>();
    public DbSet<TaskDependency> TaskDependencies => Set<TaskDependency>();
    public DbSet<TaskComment> TaskComments => Set<TaskComment>();
    public DbSet<Attachment> Attachments => Set<Attachment>();
    public DbSet<CapacityPolicy> CapacityPolicies => Set<CapacityPolicy>();
    public DbSet<ResourceAllocation> ResourceAllocations => Set<ResourceAllocation>();
    public DbSet<Timesheet> Timesheets => Set<Timesheet>();
    public DbSet<TimeEntry> TimeEntries => Set<TimeEntry>();
    public DbSet<ProjectBudget> ProjectBudgets => Set<ProjectBudget>();
    public DbSet<ExpenseCategory> ExpenseCategories => Set<ExpenseCategory>();
    public DbSet<Expense> Expenses => Set<Expense>();
    public DbSet<NotificationItem> Notifications => Set<NotificationItem>();
    public DbSet<ActivityEvent> ActivityEvents => Set<ActivityEvent>();
    public DbSet<TenantAuditEvent> TenantAuditEvents => Set<TenantAuditEvent>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("tenant");

        modelBuilder.Entity<TenantSetting>(e =>
        {
            e.ToTable("TenantSettings");
            e.HasKey(x => x.Id);
            e.Property(x => x.DisplayName).HasMaxLength(200).IsRequired();
            e.Property(x => x.TimeZone).HasMaxLength(64).IsRequired();
            e.Property(x => x.Currency).HasMaxLength(3).IsRequired();
            e.Property(x => x.WorkWeek).HasMaxLength(32).IsRequired();
        });

        modelBuilder.Entity<Team>(e =>
        {
            e.ToTable("Teams");
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(150).IsRequired();
            e.HasIndex(x => x.Name).IsUnique();
            e.Property(x => x.Status).HasMaxLength(32).IsRequired();
        });

        modelBuilder.Entity<TeamMember>(e =>
        {
            e.ToTable("TeamMembers");
            e.HasKey(x => new { x.TeamId, x.ExternalUserId });
            e.HasOne(x => x.Team)
                .WithMany(t => t.Members)
                .HasForeignKey(x => x.TeamId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Project>(e =>
        {
            e.ToTable("Projects");
            e.HasKey(x => x.Id);
            e.Property(x => x.Code).HasMaxLength(32).IsRequired();
            e.HasIndex(x => x.Code).IsUnique();
            e.Property(x => x.Name).HasMaxLength(200).IsRequired();
            e.Property(x => x.RowVersion).IsRowVersion();
        });

        modelBuilder.Entity<ProjectMember>(e =>
        {
            e.ToTable("ProjectMembers");
            e.HasKey(x => new { x.ProjectId, x.ExternalUserId });
            e.Property(x => x.LocalRole).HasMaxLength(64).IsRequired();
            e.HasOne(x => x.Project)
                .WithMany(p => p.Members)
                .HasForeignKey(x => x.ProjectId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Milestone>(e =>
        {
            e.ToTable("Milestones");
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(200).IsRequired();
            e.HasOne(x => x.Project)
                .WithMany(p => p.Milestones)
                .HasForeignKey(x => x.ProjectId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<TaskStatusColumn>(e =>
        {
            e.ToTable("TaskStatuses");
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(100).IsRequired();
        });

        modelBuilder.Entity<TaskItem>(e =>
        {
            e.ToTable("Tasks");
            e.HasKey(x => x.Id);
            e.Property(x => x.Title).HasMaxLength(300).IsRequired();
            e.Property(x => x.EstimatedHours).HasColumnType("decimal(9,2)");
            e.Property(x => x.RowVersion).IsRowVersion();
            e.HasIndex(x => new { x.ProjectId, x.StatusId });
            e.HasIndex(x => new { x.AssigneeExternalUserId, x.DueDate });
            e.HasOne(x => x.Project)
                .WithMany(p => p.Tasks)
                .HasForeignKey(x => x.ProjectId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Status)
                .WithMany()
                .HasForeignKey(x => x.StatusId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<TaskDependency>(e =>
        {
            e.ToTable("TaskDependencies");
            e.HasKey(x => new { x.PredecessorId, x.SuccessorId });
            e.Property(x => x.DependencyType).HasMaxLength(32).IsRequired();
        });

        modelBuilder.Entity<TaskComment>(e =>
        {
            e.ToTable("TaskComments");
            e.HasKey(x => x.Id);
            e.Property(x => x.Body).IsRequired();
        });

        modelBuilder.Entity<Attachment>(e =>
        {
            e.ToTable("Attachments");
            e.HasKey(x => x.Id);
            e.Property(x => x.BlobKey).HasMaxLength(512).IsRequired();
            e.HasIndex(x => x.BlobKey).IsUnique();
            e.Property(x => x.FileName).HasMaxLength(260).IsRequired();
            e.Property(x => x.MimeType).HasMaxLength(128).IsRequired();
            e.Property(x => x.ScanState).HasMaxLength(32).IsRequired();
        });

        modelBuilder.Entity<CapacityPolicy>(e =>
        {
            e.ToTable("CapacityPolicies");
            e.HasKey(x => x.Id);
            e.Property(x => x.WeeklyHours).HasColumnType("decimal(9,2)");
        });

        modelBuilder.Entity<ResourceAllocation>(e =>
        {
            e.ToTable("ResourceAllocations");
            e.HasKey(x => x.Id);
        });

        modelBuilder.Entity<Timesheet>(e =>
        {
            e.ToTable("Timesheets");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.ExternalUserId, x.WeekStart }).IsUnique();
        });

        modelBuilder.Entity<TimeEntry>(e =>
        {
            e.ToTable("TimeEntries");
            e.HasKey(x => x.Id);
            e.Property(x => x.Hours).HasColumnType("decimal(9,2)");
            e.HasIndex(x => new { x.TaskId, x.WorkDate });
            e.HasOne(x => x.Timesheet)
                .WithMany(t => t.Entries)
                .HasForeignKey(x => x.TimesheetId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ProjectBudget>(e =>
        {
            e.ToTable("ProjectBudgets");
            e.HasKey(x => x.Id);
            e.Property(x => x.ApprovedAmount).HasColumnType("decimal(19,4)");
            e.Property(x => x.Currency).HasMaxLength(3).IsRequired();
        });

        modelBuilder.Entity<ExpenseCategory>(e =>
        {
            e.ToTable("ExpenseCategories");
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(128).IsRequired();
            e.HasIndex(x => x.Name).IsUnique();
        });

        modelBuilder.Entity<Expense>(e =>
        {
            e.ToTable("Expenses");
            e.HasKey(x => x.Id);
            e.Property(x => x.Amount).HasColumnType("decimal(19,4)");
            e.Property(x => x.Currency).HasMaxLength(3).IsRequired();
            e.HasIndex(x => new { x.ProjectId, x.ExpenseDate });
        });

        modelBuilder.Entity<NotificationItem>(e =>
        {
            e.ToTable("Notifications");
            e.HasKey(x => x.Id);
            e.Property(x => x.Type).HasMaxLength(128).IsRequired();
            e.Property(x => x.ReferenceType).HasMaxLength(64).IsRequired();
        });

        modelBuilder.Entity<ActivityEvent>(e =>
        {
            e.ToTable("ActivityEvents");
            e.HasKey(x => x.Id);
            e.Property(x => x.EntityType).HasMaxLength(64).IsRequired();
            e.Property(x => x.Action).HasMaxLength(128).IsRequired();
        });

        modelBuilder.Entity<TenantAuditEvent>(e =>
        {
            e.ToTable("TenantAuditEvents");
            e.HasKey(x => x.Id);
            e.Property(x => x.EntityType).HasMaxLength(64).IsRequired();
            e.Property(x => x.EntityId).HasMaxLength(128).IsRequired();
            e.Property(x => x.CorrelationId).HasMaxLength(128).IsRequired();
        });

        modelBuilder.Entity<OutboxMessage>(e =>
        {
            e.ToTable("OutboxMessages");
            e.HasKey(x => x.Id);
            e.Property(x => x.EventType).HasMaxLength(128).IsRequired();
            e.HasIndex(x => x.EventId).IsUnique();
            e.Property(x => x.Payload).IsRequired();
        });
    }
}
