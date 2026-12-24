namespace ProjectSphere.Application.Tenancy;

public sealed record ResolvedTenantContext(
    Guid TenantId,
    string Slug,
    string Name,
    string DatabaseName,
    string ServerAlias,
    string SchemaVersion,
    Guid UserId,
    IReadOnlyList<string> Roles);

public interface ITenantContext
{
    bool IsResolved { get; }
    ResolvedTenantContext? Current { get; }
    void Set(ResolvedTenantContext context);
}
