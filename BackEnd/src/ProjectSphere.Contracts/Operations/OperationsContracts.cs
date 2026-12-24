namespace ProjectSphere.Contracts.Operations;

public sealed record TenantLifecycleRequest(
    string Action, // "Suspend" | "Reactivate"
    string Reason);

public sealed record MigrationRunSummary(
    Guid Id,
    string FromVersion,
    string ToVersion,
    string State,
    DateTime StartedAt,
    DateTime? FinishedAt);

public sealed record TenantDiagnosticsResponse(
    Guid TenantId,
    string Slug,
    string Name,
    string TenantStatus,
    string Region,
    string? DatabaseResourceId,
    string? ServerAlias,
    string? DatabaseName,
    string? MappingStatus,
    int MappingVersion,
    string? SchemaVersion,
    IReadOnlyList<MigrationRunSummary> RecentMigrations);
