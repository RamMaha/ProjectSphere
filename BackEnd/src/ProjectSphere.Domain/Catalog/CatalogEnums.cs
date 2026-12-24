namespace ProjectSphere.Domain.Catalog;

public enum TenantStatus
{
    PendingProvisioning = 0,
    Active = 1,
    Suspended = 2,
    Archived = 3,
    Offboarded = 4
}

public enum DatabaseMappingStatus
{
    Provisioning = 0,
    Ready = 1,
    Migrating = 2,
    Restoring = 3,
    Failed = 4,
    Retired = 5
}

public enum ProvisioningStage
{
    ReservedSlug = 0,
    AllocatedDatabase = 1,
    MigratedSchema = 2,
    SeededDefaults = 3,
    VerifiedHealth = 4,
    Activated = 5
}

public enum ProvisioningState
{
    Pending = 0,
    InProgress = 1,
    Succeeded = 2,
    Failed = 3,
    Compensating = 4
}

public enum UserStatus
{
    Active = 0,
    Disabled = 1
}

public enum MembershipState
{
    Invited = 0,
    Active = 1,
    Suspended = 2,
    Revoked = 3
}

public enum InvitationStatus
{
    Pending = 0,
    Accepted = 1,
    Expired = 2,
    Revoked = 3
}

public enum SubscriptionState
{
    Trial = 0,
    Active = 1,
    PastDue = 2,
    Suspended = 3,
    Cancelled = 4
}

public enum BillingRecordStatus
{
    SimulatedPending = 0,
    SimulatedPaid = 1,
    SimulatedFailed = 2,
    Refunded = 3
}

public enum MigrationRunState
{
    Pending = 0,
    Running = 1,
    Succeeded = 2,
    Failed = 3,
    RolledBack = 4
}
