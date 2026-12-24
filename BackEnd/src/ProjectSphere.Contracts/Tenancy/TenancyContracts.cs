namespace ProjectSphere.Contracts.Tenancy;

public sealed record CreateTenantRequest(
    string Slug,
    string Name,
    string PlanCode,
    string Region = "southindia");

public sealed record TenantProvisioningResponse(
    Guid TenantId,
    string Slug,
    string Name,
    string TenantStatus,
    Guid ProvisioningOperationId,
    string Stage,
    string State,
    int AttemptCount,
    string? FailureCode,
    DateTime StartedAt,
    DateTime? FinishedAt);
