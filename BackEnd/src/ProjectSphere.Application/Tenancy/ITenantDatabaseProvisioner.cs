namespace ProjectSphere.Application.Tenancy;

public interface ITenantDatabaseProvisioner
{
    Task ProvisionAsync(
        Guid tenantId,
        Guid provisioningOperationId,
        string correlationId,
        CancellationToken cancellationToken = default);
}
