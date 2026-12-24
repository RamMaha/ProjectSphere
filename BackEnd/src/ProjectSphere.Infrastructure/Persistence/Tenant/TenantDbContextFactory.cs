using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using ProjectSphere.Domain.Catalog;
using ProjectSphere.Infrastructure.Persistence.Catalog;

namespace ProjectSphere.Infrastructure.Persistence.Tenant;

public interface ITenantDbContextFactory
{
    Task<TenantDbContext> CreateForTenantAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default);
}

public sealed class SqlTenantDbContextFactory(
    PlatformCatalogDbContext catalogDb,
    IConfiguration configuration) : ITenantDbContextFactory
{
    public async Task<TenantDbContext> CreateForTenantAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default)
    {
        var mapping = await catalogDb.TenantDatabaseMappings
            .AsNoTracking()
            .Join(
                catalogDb.Tenants.AsNoTracking(),
                m => m.TenantId,
                t => t.Id,
                (m, t) => new { Mapping = m, Tenant = t })
            .Where(x => x.Tenant.Id == tenantId
                        && x.Tenant.Status == TenantStatus.Active
                        && x.Mapping.Status == DatabaseMappingStatus.Ready)
            .Select(x => x.Mapping)
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new InvalidOperationException($"No active database mapping found for tenant '{tenantId}'.");

        var baseConnectionString = configuration.GetConnectionString("TenantSqlAdmin")
            ?? configuration.GetConnectionString("PlatformCatalog")
            ?? throw new InvalidOperationException("Missing SQL connection string for tenant database.");

        var builder = new SqlConnectionStringBuilder(baseConnectionString)
        {
            InitialCatalog = mapping.DatabaseName
        };

        var options = new DbContextOptionsBuilder<TenantDbContext>()
            .UseSqlServer(builder.ConnectionString)
            .Options;

        return new TenantDbContext(options);
    }
}
