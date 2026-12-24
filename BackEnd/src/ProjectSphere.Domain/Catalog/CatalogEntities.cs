namespace ProjectSphere.Domain.Catalog;

public sealed class Tenant
{
    public Guid Id { get; set; }
    public string Slug { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public TenantStatus Status { get; set; }
    public Guid OwnerUserId { get; set; }
    public string Region { get; set; } = string.Empty;
    public Guid PlanId { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? ActivatedAt { get; set; }

    public Plan? Plan { get; set; }
    public TenantDatabaseMapping? DatabaseMapping { get; set; }
    public ICollection<ProvisioningOperation> ProvisioningOperations { get; set; } = [];
    public ICollection<TenantMembership> Memberships { get; set; } = [];
    public ICollection<TenantRoleGrant> RoleGrants { get; set; } = [];
    public ICollection<Invitation> Invitations { get; set; } = [];
    public ICollection<TenantSubscription> Subscriptions { get; set; } = [];
    public ICollection<BillingRecord> BillingRecords { get; set; } = [];
    public ICollection<MigrationRun> MigrationRuns { get; set; } = [];
}

public sealed class TenantDatabaseMapping
{
    public Guid TenantId { get; set; }
    public string DatabaseResourceId { get; set; } = string.Empty;
    public string ServerAlias { get; set; } = string.Empty;
    public string DatabaseName { get; set; } = string.Empty;
    public string Region { get; set; } = string.Empty;
    public string SchemaVersion { get; set; } = string.Empty;
    public int MappingVersion { get; set; }
    public DatabaseMappingStatus Status { get; set; }

    public Tenant? Tenant { get; set; }
}

public sealed class ProvisioningOperation
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public string IdempotencyKey { get; set; } = string.Empty;
    public ProvisioningStage Stage { get; set; }
    public ProvisioningState State { get; set; }
    public int AttemptCount { get; set; }
    public string? FailureCode { get; set; }
    public DateTime StartedAt { get; set; }
    public DateTime? FinishedAt { get; set; }

    public Tenant? Tenant { get; set; }
}

public sealed class User
{
    public Guid Id { get; set; }
    public string DisplayName { get; set; } = string.Empty;
    public string PrimaryEmail { get; set; } = string.Empty;
    public UserStatus Status { get; set; }
    public DateTime CreatedAt { get; set; }

    public ICollection<ExternalIdentity> ExternalIdentities { get; set; } = [];
    public ICollection<TenantMembership> Memberships { get; set; } = [];
    public ICollection<TenantRoleGrant> RoleGrants { get; set; } = [];
}

public sealed class ExternalIdentity
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string Issuer { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public string Provider { get; set; } = string.Empty;

    public User? User { get; set; }
}

public sealed class TenantMembership
{
    public Guid TenantId { get; set; }
    public Guid UserId { get; set; }
    public MembershipState State { get; set; }
    public DateTime JoinedAt { get; set; }
    public DateTime? RemovedAt { get; set; }

    public Tenant? Tenant { get; set; }
    public User? User { get; set; }
}

public sealed class TenantRoleGrant
{
    public Guid TenantId { get; set; }
    public Guid UserId { get; set; }
    public string RoleCode { get; set; } = string.Empty;
    public DateTime GrantedAt { get; set; }
    public Guid GrantedBy { get; set; }

    public Tenant? Tenant { get; set; }
    public User? User { get; set; }
}

public sealed class Invitation
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public string TargetEmail { get; set; } = string.Empty;
    public string TokenHash { get; set; } = string.Empty;
    public DateTime Expiry { get; set; }
    public InvitationStatus Status { get; set; }
    public Guid InvitedBy { get; set; }

    public Tenant? Tenant { get; set; }
}

public sealed class Plan
{
    public Guid Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public bool Active { get; set; }

    public ICollection<PlanEntitlement> Entitlements { get; set; } = [];
    public ICollection<Tenant> Tenants { get; set; } = [];
    public ICollection<TenantSubscription> Subscriptions { get; set; } = [];
}

public sealed class PlanEntitlement
{
    public Guid PlanId { get; set; }
    public string FeatureCode { get; set; } = string.Empty;
    public bool Enabled { get; set; }
    public int? LimitValue { get; set; }

    public Plan? Plan { get; set; }
}

public sealed class TenantSubscription
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid PlanId { get; set; }
    public SubscriptionState State { get; set; }
    public DateTime PeriodStart { get; set; }
    public DateTime PeriodEnd { get; set; }

    public Tenant? Tenant { get; set; }
    public Plan? Plan { get; set; }
    public ICollection<BillingRecord> BillingRecords { get; set; } = [];
}

public sealed class BillingRecord
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid SubscriptionId { get; set; }
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "USD";
    public BillingRecordStatus Status { get; set; }
    public string ExternalReference { get; set; } = string.Empty;

    public Tenant? Tenant { get; set; }
    public TenantSubscription? Subscription { get; set; }
}

public sealed class PlatformAuditEvent
{
    public Guid Id { get; set; }
    public Guid? TenantId { get; set; }
    public Guid? ActorUserId { get; set; }
    public string Action { get; set; } = string.Empty;
    public DateTime Timestamp { get; set; }
    public string CorrelationId { get; set; } = string.Empty;
}

public sealed class MigrationRun
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public string FromVersion { get; set; } = string.Empty;
    public string ToVersion { get; set; } = string.Empty;
    public MigrationRunState State { get; set; }
    public DateTime StartedAt { get; set; }
    public DateTime? FinishedAt { get; set; }

    public Tenant? Tenant { get; set; }
}
