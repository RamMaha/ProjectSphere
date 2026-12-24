using Microsoft.EntityFrameworkCore;
using ProjectSphere.Domain.Catalog;
using CatalogTenant = ProjectSphere.Domain.Catalog.Tenant;

namespace ProjectSphere.Infrastructure.Persistence.Catalog;

public sealed class PlatformCatalogDbContext(DbContextOptions<PlatformCatalogDbContext> options)
    : DbContext(options)
{
    public DbSet<CatalogTenant> Tenants => Set<CatalogTenant>();
    public DbSet<TenantDatabaseMapping> TenantDatabaseMappings => Set<TenantDatabaseMapping>();
    public DbSet<ProvisioningOperation> ProvisioningOperations => Set<ProvisioningOperation>();
    public DbSet<User> Users => Set<User>();
    public DbSet<ExternalIdentity> ExternalIdentities => Set<ExternalIdentity>();
    public DbSet<TenantMembership> TenantMemberships => Set<TenantMembership>();
    public DbSet<TenantRoleGrant> TenantRoleGrants => Set<TenantRoleGrant>();
    public DbSet<Invitation> Invitations => Set<Invitation>();
    public DbSet<Plan> Plans => Set<Plan>();
    public DbSet<PlanEntitlement> PlanEntitlements => Set<PlanEntitlement>();
    public DbSet<TenantSubscription> TenantSubscriptions => Set<TenantSubscription>();
    public DbSet<BillingRecord> BillingRecords => Set<BillingRecord>();
    public DbSet<PlatformAuditEvent> PlatformAuditEvents => Set<PlatformAuditEvent>();
    public DbSet<MigrationRun> MigrationRuns => Set<MigrationRun>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("catalog");

        modelBuilder.Entity<CatalogTenant>(e =>
        {
            e.ToTable("Tenants");
            e.HasKey(x => x.Id);
            e.Property(x => x.Slug).HasMaxLength(100).IsRequired();
            e.HasIndex(x => x.Slug).IsUnique();
            e.Property(x => x.Name).HasMaxLength(200).IsRequired();
            e.Property(x => x.Region).HasMaxLength(64).IsRequired();
            e.HasOne(x => x.Plan)
                .WithMany(p => p.Tenants)
                .HasForeignKey(x => x.PlanId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<TenantDatabaseMapping>(e =>
        {
            e.ToTable("TenantDatabaseMappings");
            e.HasKey(x => x.TenantId);
            e.Property(x => x.DatabaseResourceId).HasMaxLength(256).IsRequired();
            e.HasIndex(x => x.DatabaseResourceId).IsUnique();
            e.Property(x => x.ServerAlias).HasMaxLength(128).IsRequired();
            e.Property(x => x.DatabaseName).HasMaxLength(128).IsRequired();
            e.Property(x => x.Region).HasMaxLength(64).IsRequired();
            e.Property(x => x.SchemaVersion).HasMaxLength(64).IsRequired();
            e.HasOne(x => x.Tenant)
                .WithOne(t => t.DatabaseMapping)
                .HasForeignKey<TenantDatabaseMapping>(x => x.TenantId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ProvisioningOperation>(e =>
        {
            e.ToTable("ProvisioningOperations");
            e.HasKey(x => x.Id);
            e.Property(x => x.IdempotencyKey).HasMaxLength(128).IsRequired();
            e.HasIndex(x => x.IdempotencyKey).IsUnique();
            e.Property(x => x.FailureCode).HasMaxLength(128);
            e.HasOne(x => x.Tenant)
                .WithMany(t => t.ProvisioningOperations)
                .HasForeignKey(x => x.TenantId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<User>(e =>
        {
            e.ToTable("Users");
            e.HasKey(x => x.Id);
            e.Property(x => x.DisplayName).HasMaxLength(200).IsRequired();
            e.Property(x => x.PrimaryEmail).HasMaxLength(320).IsRequired();
            e.HasIndex(x => x.PrimaryEmail).IsUnique();
        });

        modelBuilder.Entity<ExternalIdentity>(e =>
        {
            e.ToTable("ExternalIdentities");
            e.HasKey(x => x.Id);
            e.Property(x => x.Issuer).HasMaxLength(256).IsRequired();
            e.Property(x => x.Subject).HasMaxLength(256).IsRequired();
            e.Property(x => x.Provider).HasMaxLength(64).IsRequired();
            e.HasIndex(x => new { x.Issuer, x.Subject }).IsUnique();
            e.HasOne(x => x.User)
                .WithMany(u => u.ExternalIdentities)
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<TenantMembership>(e =>
        {
            e.ToTable("TenantMemberships");
            e.HasKey(x => new { x.TenantId, x.UserId });
            e.HasOne(x => x.Tenant)
                .WithMany(t => t.Memberships)
                .HasForeignKey(x => x.TenantId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.User)
                .WithMany(u => u.Memberships)
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<TenantRoleGrant>(e =>
        {
            e.ToTable("TenantRoleGrants");
            e.HasKey(x => new { x.TenantId, x.UserId, x.RoleCode });
            e.Property(x => x.RoleCode).HasMaxLength(64).IsRequired();
            e.HasOne(x => x.Tenant)
                .WithMany(t => t.RoleGrants)
                .HasForeignKey(x => x.TenantId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.User)
                .WithMany(u => u.RoleGrants)
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Invitation>(e =>
        {
            e.ToTable("Invitations");
            e.HasKey(x => x.Id);
            e.Property(x => x.TargetEmail).HasMaxLength(320).IsRequired();
            e.Property(x => x.TokenHash).HasMaxLength(128).IsRequired();
            e.HasIndex(x => x.TokenHash).IsUnique();
            e.HasOne(x => x.Tenant)
                .WithMany(t => t.Invitations)
                .HasForeignKey(x => x.TenantId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Plan>(e =>
        {
            e.ToTable("Plans");
            e.HasKey(x => x.Id);
            e.Property(x => x.Code).HasMaxLength(64).IsRequired();
            e.HasIndex(x => x.Code).IsUnique();
            e.Property(x => x.Name).HasMaxLength(128).IsRequired();
        });

        modelBuilder.Entity<PlanEntitlement>(e =>
        {
            e.ToTable("PlanEntitlements");
            e.HasKey(x => new { x.PlanId, x.FeatureCode });
            e.Property(x => x.FeatureCode).HasMaxLength(128).IsRequired();
            e.HasOne(x => x.Plan)
                .WithMany(p => p.Entitlements)
                .HasForeignKey(x => x.PlanId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<TenantSubscription>(e =>
        {
            e.ToTable("TenantSubscriptions");
            e.HasKey(x => x.Id);
            e.HasOne(x => x.Tenant)
                .WithMany(t => t.Subscriptions)
                .HasForeignKey(x => x.TenantId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Plan)
                .WithMany(p => p.Subscriptions)
                .HasForeignKey(x => x.PlanId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<BillingRecord>(e =>
        {
            e.ToTable("BillingRecords");
            e.HasKey(x => x.Id);
            e.Property(x => x.Amount).HasColumnType("decimal(19,4)");
            e.Property(x => x.Currency).HasMaxLength(3).IsRequired();
            e.Property(x => x.ExternalReference).HasMaxLength(128).IsRequired();
            e.HasOne(x => x.Tenant)
                .WithMany(t => t.BillingRecords)
                .HasForeignKey(x => x.TenantId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Subscription)
                .WithMany(s => s.BillingRecords)
                .HasForeignKey(x => x.SubscriptionId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<PlatformAuditEvent>(e =>
        {
            e.ToTable("PlatformAuditEvents");
            e.HasKey(x => x.Id);
            e.Property(x => x.Action).HasMaxLength(128).IsRequired();
            e.Property(x => x.CorrelationId).HasMaxLength(128).IsRequired();
            e.HasIndex(x => new { x.TenantId, x.Timestamp });
        });

        modelBuilder.Entity<MigrationRun>(e =>
        {
            e.ToTable("MigrationRuns");
            e.HasKey(x => x.Id);
            e.Property(x => x.FromVersion).HasMaxLength(64).IsRequired();
            e.Property(x => x.ToVersion).HasMaxLength(64).IsRequired();
            e.HasOne(x => x.Tenant)
                .WithMany(t => t.MigrationRuns)
                .HasForeignKey(x => x.TenantId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}