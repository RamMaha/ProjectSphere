using ProjectSphere.Application.Tenancy;

namespace ProjectSphere.Infrastructure.Tenancy;

public sealed class RequestTenantContext : ITenantContext
{
    public bool IsResolved => Current is not null;
    public ResolvedTenantContext? Current { get; private set; }

    public void Set(ResolvedTenantContext context) => Current = context;
}
