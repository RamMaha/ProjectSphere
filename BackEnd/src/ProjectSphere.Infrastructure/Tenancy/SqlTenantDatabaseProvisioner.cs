using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using ProjectSphere.Application.Tenancy;
using ProjectSphere.Domain.Catalog;
using ProjectSphere.Domain.Tenant;
using ProjectSphere.Infrastructure.Persistence.Catalog;
using ProjectSphere.Infrastructure.Persistence.Tenant;

namespace ProjectSphere.Infrastructure.Tenancy;

public sealed class SqlTenantDatabaseProvisioner(
    PlatformCatalogDbContext catalogDb,
    IConfiguration configuration) : ITenantDatabaseProvisioner
{
    public async Task ProvisionAsync(
        Guid tenantId,
        Guid provisioningOperationId,
        string correlationId,
        CancellationToken cancellationToken = default)
    {
        var tenant = await catalogDb.Tenants
            .Include(t => t.DatabaseMapping)
            .FirstOrDefaultAsync(t => t.Id == tenantId, cancellationToken)
            ?? throw new InvalidOperationException($"Tenant '{tenantId}' not found.");

        var operation = await catalogDb.ProvisioningOperations
            .FirstOrDefaultAsync(op => op.Id == provisioningOperationId, cancellationToken)
            ?? throw new InvalidOperationException($"Provisioning operation '{provisioningOperationId}' not found.");

        var adminConnectionString = configuration.GetConnectionString("TenantSqlAdmin")
            ?? throw new InvalidOperationException("Missing ConnectionStrings:TenantSqlAdmin.");

        operation.State = ProvisioningState.InProgress;
        operation.AttemptCount += 1;
        operation.FailureCode = null;
        await catalogDb.SaveChangesAsync(cancellationToken);

        var opaqueId = tenant.Id.ToString("N");
        var dbName = tenant.DatabaseMapping?.DatabaseName ?? $"Tenant_{opaqueId}";
        var serverAlias = tenant.DatabaseMapping?.ServerAlias ?? "primary-sql";

        try
        {
            // Stage 1: Create dedicated database if not already present
            await EnsureDatabaseExistsAsync(adminConnectionString, dbName, cancellationToken);
            operation.Stage = ProvisioningStage.AllocatedDatabase;

            var mapping = tenant.DatabaseMapping ?? new TenantDatabaseMapping
            {
                TenantId = tenant.Id,
                DatabaseResourceId = $"sql://{serverAlias}/{dbName}",
                ServerAlias = serverAlias,
                DatabaseName = dbName,
                Region = tenant.Region,
                SchemaVersion = "pending",
                MappingVersion = 1,
                Status = DatabaseMappingStatus.Provisioning
            };

            if (tenant.DatabaseMapping is null)
            {
                catalogDb.TenantDatabaseMappings.Add(mapping);
            }
            else
            {
                mapping.Status = DatabaseMappingStatus.Migrating;
            }

            await catalogDb.SaveChangesAsync(cancellationToken);

            // Stage 2: Apply versioned EF Core tenant migrations
            var tenantConnectionString = BuildDatabaseConnectionString(adminConnectionString, dbName);
            var tenantOptions = new DbContextOptionsBuilder<TenantDbContext>()
                .UseSqlServer(tenantConnectionString)
                .Options;

            await using var tenantDb = new TenantDbContext(tenantOptions);
            await tenantDb.Database.MigrateAsync(cancellationToken);

            var appliedMigrations = (await tenantDb.Database.GetAppliedMigrationsAsync(cancellationToken)).ToList();
            var latestMigration = appliedMigrations.LastOrDefault() ?? "v0";
            mapping.SchemaVersion = latestMigration;
            operation.Stage = ProvisioningStage.MigratedSchema;
            await catalogDb.SaveChangesAsync(cancellationToken);

            // Stage 3: Seed default tenant settings, Kanban columns, and expense categories
            await SeedTenantDefaultsAsync(tenantDb, tenant.Name, cancellationToken);
            operation.Stage = ProvisioningStage.SeededDefaults;
            await catalogDb.SaveChangesAsync(cancellationToken);

            // Stage 4: Verify health & essential read/write
            var canConnect = await tenantDb.Database.CanConnectAsync(cancellationToken);
            var settingsCount = await tenantDb.TenantSettings.CountAsync(cancellationToken);
            if (!canConnect || settingsCount == 0)
            {
                throw new InvalidOperationException("Tenant database health check failed.");
            }

            operation.Stage = ProvisioningStage.VerifiedHealth;
            mapping.Status = DatabaseMappingStatus.Ready;

            // Stage 5: Ensure owner active membership & role grant, then activate tenant
            var membership = await catalogDb.TenantMemberships
                .FirstOrDefaultAsync(m => m.TenantId == tenant.Id && m.UserId == tenant.OwnerUserId, cancellationToken);

            if (membership is null)
            {
                catalogDb.TenantMemberships.Add(new TenantMembership
                {
                    TenantId = tenant.Id,
                    UserId = tenant.OwnerUserId,
                    State = MembershipState.Active,
                    JoinedAt = DateTime.UtcNow
                });
            }
            else
            {
                membership.State = MembershipState.Active;
                membership.RemovedAt = null;
            }

            var hasOwnerRole = await catalogDb.TenantRoleGrants.AnyAsync(
                r => r.TenantId == tenant.Id && r.UserId == tenant.OwnerUserId && r.RoleCode == "TenantOwner",
                cancellationToken);

            if (!hasOwnerRole)
            {
                catalogDb.TenantRoleGrants.Add(new TenantRoleGrant
                {
                    TenantId = tenant.Id,
                    UserId = tenant.OwnerUserId,
                    RoleCode = "TenantOwner",
                    GrantedAt = DateTime.UtcNow,
                    GrantedBy = tenant.OwnerUserId
                });
            }

            tenant.Status = TenantStatus.Active;
            tenant.ActivatedAt ??= DateTime.UtcNow;

            operation.Stage = ProvisioningStage.Activated;
            operation.State = ProvisioningState.Succeeded;
            operation.FinishedAt = DateTime.UtcNow;

            catalogDb.PlatformAuditEvents.Add(new PlatformAuditEvent
            {
                Id = Guid.NewGuid(),
                TenantId = tenant.Id,
                ActorUserId = tenant.OwnerUserId,
                Action = "TENANT_PROVISIONED_AND_ACTIVATED",
                Timestamp = DateTime.UtcNow,
                CorrelationId = correlationId
            });

            await catalogDb.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            operation.State = ProvisioningState.Failed;
            operation.FailureCode = ex.GetType().Name;
            operation.FinishedAt = DateTime.UtcNow;

            if (tenant.DatabaseMapping is not null)
            {
                tenant.DatabaseMapping.Status = DatabaseMappingStatus.Failed;
            }

            // FR-TEN-003 / AC-04: Never leave tenant Active on partial failure
            if (tenant.Status == TenantStatus.PendingProvisioning)
            {
                tenant.Status = TenantStatus.PendingProvisioning;
            }

            catalogDb.PlatformAuditEvents.Add(new PlatformAuditEvent
            {
                Id = Guid.NewGuid(),
                TenantId = tenant.Id,
                ActorUserId = tenant.OwnerUserId,
                Action = "TENANT_PROVISIONING_FAILED",
                Timestamp = DateTime.UtcNow,
                CorrelationId = correlationId
            });

            await catalogDb.SaveChangesAsync(cancellationToken);
            throw;
        }
    }

    private static async Task EnsureDatabaseExistsAsync(
        string adminConnectionString,
        string databaseName,
        CancellationToken cancellationToken)
    {
        var masterConnectionString = BuildDatabaseConnectionString(adminConnectionString, "master");
        await using var conn = new SqlConnection(masterConnectionString);
        await conn.OpenAsync(cancellationToken);

        var safeDbName = databaseName.Replace("]", "]]");
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = $"""
            IF DB_ID(@dbName) IS NULL
            BEGIN
                EXEC('CREATE DATABASE [{safeDbName}]');
            END
            """;
        cmd.Parameters.Add(new SqlParameter("@dbName", databaseName));
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    private static string BuildDatabaseConnectionString(string baseConnectionString, string databaseName)
    {
        var builder = new SqlConnectionStringBuilder(baseConnectionString)
        {
            InitialCatalog = databaseName
        };
        return builder.ConnectionString;
    }

    private static async Task SeedTenantDefaultsAsync(
        TenantDbContext tenantDb,
        string tenantName,
        CancellationToken cancellationToken)
    {
        if (!await tenantDb.TenantSettings.AnyAsync(cancellationToken))
        {
            tenantDb.TenantSettings.Add(new TenantSetting
            {
                Id = Guid.NewGuid(),
                DisplayName = tenantName,
                TimeZone = "UTC",
                Currency = "USD",
                WorkWeek = "Mon-Fri"
            });
        }

        if (!await tenantDb.TaskStatuses.AnyAsync(cancellationToken))
        {
            tenantDb.TaskStatuses.AddRange(
                new TaskStatusColumn { Id = Guid.NewGuid(), Name = "Backlog", Ordering = 1, IsDone = false },
                new TaskStatusColumn { Id = Guid.NewGuid(), Name = "In Progress", Ordering = 2, IsDone = false },
                new TaskStatusColumn { Id = Guid.NewGuid(), Name = "Review", Ordering = 3, IsDone = false },
                new TaskStatusColumn { Id = Guid.NewGuid(), Name = "Done", Ordering = 4, IsDone = true });
        }

        if (!await tenantDb.ExpenseCategories.AnyAsync(cancellationToken))
        {
            tenantDb.ExpenseCategories.AddRange(
                new ExpenseCategory { Id = Guid.NewGuid(), Name = "Software & Licenses", Active = true },
                new ExpenseCategory { Id = Guid.NewGuid(), Name = "Travel & Lodging", Active = true },
                new ExpenseCategory { Id = Guid.NewGuid(), Name = "Equipment", Active = true });
        }

        await tenantDb.SaveChangesAsync(cancellationToken);
    }
}
