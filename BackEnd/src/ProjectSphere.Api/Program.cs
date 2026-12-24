using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using ProjectSphere.Api.Identity;
using ProjectSphere.Api.Tenancy;
using ProjectSphere.Application.Finance;
using ProjectSphere.Application.Iam;
using ProjectSphere.Application.Identity;
using ProjectSphere.Application.Operations;
using ProjectSphere.Application.Projects;
using ProjectSphere.Application.Tasks;
using ProjectSphere.Application.Tenancy;
using ProjectSphere.Application.Time;
using ProjectSphere.Contracts.Finance;
using ProjectSphere.Contracts.Iam;
using ProjectSphere.Contracts.Identity;
using ProjectSphere.Contracts.Operations;
using ProjectSphere.Contracts.Projects;
using ProjectSphere.Contracts.Tasks;
using ProjectSphere.Contracts.Tenancy;
using ProjectSphere.Contracts.Time;
using ProjectSphere.Infrastructure.Finance;
using ProjectSphere.Infrastructure.Iam;
using ProjectSphere.Infrastructure.Identity;
using ProjectSphere.Infrastructure.Operations;
using ProjectSphere.Infrastructure.Persistence.Catalog;
using ProjectSphere.Infrastructure.Persistence.Tenant;
using ProjectSphere.Infrastructure.Projects;
using ProjectSphere.Infrastructure.Tasks;
using ProjectSphere.Infrastructure.Tenancy;
using ProjectSphere.Infrastructure.Time;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo { Title = "ProjectSphere.Api", Version = "v1" });
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Paste a dev JWT from POST /dev/token"
    });
    options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
    {
        [new OpenApiSecuritySchemeReference("Bearer", document)] = []
    });
});
builder.Services.AddHealthChecks();
builder.Services.AddHttpContextAccessor();

// Tenancy & module services
builder.Services.AddScoped<ITenantOnboardingRepository, TenantOnboardingRepository>();
builder.Services.AddScoped<RegisterTenantCommand>();
builder.Services.AddScoped<GetTenantProvisioningStatusQuery>();
builder.Services.AddScoped<ITenantDatabaseProvisioner, SqlTenantDatabaseProvisioner>();
builder.Services.AddScoped<ITenantProjectCommands, TenantProjectCommands>();
builder.Services.AddScoped<CreateProjectCommand>();
builder.Services.AddScoped<UpdateProjectCommand>();
builder.Services.AddScoped<ITenantIamRepository, TenantIamRepository>();
builder.Services.AddScoped<InviteMemberCommand>();
builder.Services.AddScoped<AcceptInvitationCommand>();
builder.Services.AddScoped<UpdateTenantMemberCommand>();
builder.Services.AddScoped<ITenantTaskRepository, TenantTaskRepository>();
builder.Services.AddScoped<ListProjectTasksQuery>();
builder.Services.AddScoped<CreateTaskCommand>();
builder.Services.AddScoped<UpdateTaskCommand>();
builder.Services.AddScoped<DeleteTaskCommand>();
builder.Services.AddScoped<AddTaskDependencyCommand>();
builder.Services.AddScoped<ITenantTimeRepository, TenantTimeRepository>();
builder.Services.AddScoped<LogTimeEntryCommand>();
builder.Services.AddScoped<SubmitTimesheetCommand>();
builder.Services.AddScoped<ReviewTimesheetCommand>();
builder.Services.AddScoped<ITenantFinanceRepository, TenantFinanceRepository>();
builder.Services.AddScoped<SetProjectBudgetCommand>();
builder.Services.AddScoped<CreateExpenseCommand>();
builder.Services.AddScoped<ReviewExpenseCommand>();
builder.Services.AddScoped<GetBudgetReportQuery>();
builder.Services.AddScoped<IPlatformOperationsRepository, PlatformOperationsRepository>();
builder.Services.AddScoped<TransitionTenantLifecycleCommand>();
builder.Services.AddScoped<GetTenantDiagnosticsQuery>();

// Platform catalog DbContext
var catalogConnectionString = builder.Configuration.GetConnectionString("PlatformCatalog")
    ?? throw new InvalidOperationException("Missing ConnectionStrings:PlatformCatalog.");

builder.Services.AddDbContext<PlatformCatalogDbContext>(options =>
    options.UseSqlServer(catalogConnectionString));

var tenantTemplateConnectionString = builder.Configuration.GetConnectionString("TenantTemplate")
    ?? catalogConnectionString;

builder.Services.AddDbContext<TenantDbContext>(options =>
    options.UseSqlServer(tenantTemplateConnectionString));

// JWT Bearer authentication
var jwtSection = builder.Configuration.GetSection("Authentication:JwtBearer");
var authority = jwtSection["Authority"];
var audience = jwtSection["Audience"];
var requireHttpsMetadata = jwtSection.GetValue("RequireHttpsMetadata", true);

var devAuthEnabled = builder.Environment.IsDevelopment() &&
                     builder.Configuration.GetValue<bool>("DevAuth:Enabled");
var devSigningKey = builder.Configuration["DevAuth:SigningKey"];
var devIssuer = builder.Configuration["DevAuth:Issuer"] ?? authority;
var devAudience = builder.Configuration["DevAuth:Audience"] ?? audience;

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.Authority = devAuthEnabled ? null : authority;
        options.Audience = devAuthEnabled ? null : audience;
        options.RequireHttpsMetadata = devAuthEnabled ? false : requireHttpsMetadata;
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = devAuthEnabled
                ? !string.IsNullOrWhiteSpace(devIssuer)
                : !string.IsNullOrWhiteSpace(authority),
            ValidIssuer = devAuthEnabled ? devIssuer : authority,
            ValidateAudience = devAuthEnabled
                ? !string.IsNullOrWhiteSpace(devAudience)
                : !string.IsNullOrWhiteSpace(audience),
            ValidAudience = devAuthEnabled ? devAudience : audience,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = devAuthEnabled || !string.IsNullOrWhiteSpace(authority),
            IssuerSigningKey = devAuthEnabled && !string.IsNullOrWhiteSpace(devSigningKey)
                ? new SymmetricSecurityKey(Encoding.UTF8.GetBytes(devSigningKey))
                : null,
            NameClaimType = "name",
            RoleClaimType = "role"
        };
    });

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("PlatformOperatorOnly", policy =>
        policy.RequireAssertion(ctx =>
            ctx.User.HasClaim("platform_role", "PlatformOperator") ||
            ctx.User.Claims.Any(c => c.Type == "role" && c.Value == "PlatformOperator")));
});

// Identity & project services
builder.Services.AddScoped<ICurrentIdentity, HttpContextCurrentIdentity>();
builder.Services.AddScoped<ICatalogIdentityQueries, CatalogIdentityQueries>();
builder.Services.AddScoped<GetCurrentUserQuery>();
builder.Services.AddScoped<GetMyTenantsQuery>();
builder.Services.AddScoped<ITenantContext, RequestTenantContext>();
builder.Services.AddScoped<ITenantDbContextFactory, SqlTenantDbContextFactory>();
builder.Services.AddScoped<ITenantProjectQueries, TenantProjectQueries>();
builder.Services.AddScoped<GetProjectsQuery>();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();

    if (devAuthEnabled)
    {
        app.MapPost("/dev/token", (DevTokenRequest req, IConfiguration cfg) =>
        {
            var signingKey = cfg["DevAuth:SigningKey"]
                ?? throw new InvalidOperationException("Missing DevAuth:SigningKey.");
            var issuer = cfg["DevAuth:Issuer"] ?? "https://local.dev.projectsphere";
            var tokenAudience = cfg["DevAuth:Audience"];

            var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey));
            var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

            var claims = new List<Claim>
            {
                new("iss", issuer),
                new("sub", req.Subject),
                new("email", req.Email),
                new("name", req.Name)
            };

            var token = new JwtSecurityToken(
                issuer: issuer,
                audience: tokenAudience,
                claims: claims,
                expires: DateTime.UtcNow.AddHours(8),
                signingCredentials: creds);

            return WriteJsonBytes(new { accessToken = new JwtSecurityTokenHandler().WriteToken(token) });
        })
        .WithTags("Dev Auth");
    }
}

app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<TenantResolutionMiddleware>();

app.MapHealthChecks("/health")
    .WithTags("Health");

var apiV1 = app.MapGroup("/api/v1")
    .RequireAuthorization();

MapIdentityEndpoints(apiV1);
MapProjectEndpoints(apiV1);
MapTaskEndpoints(apiV1);
MapTimeEndpoints(apiV1);
MapTenantAndIamEndpoints(apiV1);
MapPlatformEndpoints(apiV1);
MapFinanceEndpoints(apiV1);

app.Run();

static IResult WriteJsonBytes<T>(T value, int statusCode = StatusCodes.Status200OK, string contentType = "application/json")
{
    var payload = JsonSerializer.SerializeToUtf8Bytes(value);
    return new RawBytesResult(payload, statusCode, contentType);
}

static IResult WriteCreatedJsonBytes<T>(T value, HttpContext httpContext, string location)
{
    httpContext.Response.Headers.Location = location;
    return WriteJsonBytes(value, statusCode: StatusCodes.Status201Created);
}

static IResult WriteAcceptedJsonBytes<T>(T value, HttpContext httpContext, string location)
{
    httpContext.Response.Headers.Location = location;
    return WriteJsonBytes(value, statusCode: StatusCodes.Status202Accepted);
}

static IResult WriteProblemBytes(string? title, string? detail, int statusCode, string traceId) =>
    WriteJsonBytes(
        new
        {
            type = $"https://httpstatuses.com/{statusCode}",
            title,
            status = statusCode,
            detail,
            traceId
        },
        statusCode: statusCode,
        contentType: "application/problem+json");

static void MapIdentityEndpoints(RouteGroupBuilder apiV1)
{
    var identity = apiV1.MapGroup(string.Empty)
        .WithTags("Identity");

    identity.MapGet("/me", async (
        GetCurrentUserQuery query,
        CancellationToken cancellationToken) =>
    {
        var user = await query.ExecuteAsync(cancellationToken);
        return user is null ? Results.NotFound() : WriteJsonBytes(user);
    });

    identity.MapGet("/my-tenants", async (
        GetMyTenantsQuery query,
        CancellationToken cancellationToken) =>
    {
        var tenants = await query.ExecuteAsync(cancellationToken);
        return tenants is null ? Results.NotFound() : WriteJsonBytes(tenants);
    });
}

static void MapProjectEndpoints(RouteGroupBuilder apiV1)
{
    var projects = apiV1.MapGroup("/projects")
        .WithTags("Projects");

    projects.MapPost("", async (
        CreateProjectRequest request,
        HttpContext httpContext,
        CreateProjectCommand command,
        CancellationToken cancellationToken) =>
    {
        var result = await command.ExecuteAsync(request, httpContext.TraceIdentifier, cancellationToken);
        if (!result.Success)
            return WriteProblemBytes(result.ErrorCode, result.ErrorMessage, result.StatusCode, httpContext.TraceIdentifier);

        return WriteCreatedJsonBytes(result.Data, httpContext, $"/api/v1/projects/{result.Data!.Id}");
    });

    projects.MapPatch("/{id:guid}", async (
        Guid id,
        UpdateProjectRequest request,
        HttpContext httpContext,
        UpdateProjectCommand command,
        CancellationToken cancellationToken) =>
    {
        var result = await command.ExecuteAsync(id, request, httpContext.TraceIdentifier, cancellationToken);
        return result.Success
            ? WriteJsonBytes(result.Data, statusCode: StatusCodes.Status200OK)
            : WriteProblemBytes(result.ErrorCode, result.ErrorMessage, result.StatusCode, httpContext.TraceIdentifier);
    });

    projects.MapGet("", async (
        GetProjectsQuery query,
        CancellationToken cancellationToken) =>
    {
        var rows = await query.ExecuteAsync(cancellationToken);
        return rows is null
            ? Results.Forbid()
            : WriteJsonBytes(rows, statusCode: StatusCodes.Status200OK);
    });
}

static void MapTaskEndpoints(RouteGroupBuilder apiV1)
{
    var tasks = apiV1.MapGroup(string.Empty)
        .WithTags("Tasks");

    tasks.MapGet("/projects/{projectId:guid}/tasks", async (
        Guid projectId,
        ListProjectTasksQuery query,
        CancellationToken cancellationToken) =>
    {
        var res = await query.ExecuteAsync(projectId, cancellationToken);
        return res.Success
            ? WriteJsonBytes(res.Data)
            : WriteProblemBytes(res.ErrorCode, res.ErrorMessage, res.StatusCode, string.Empty);
    });

    tasks.MapPost("/projects/{projectId:guid}/tasks", async (
        Guid projectId,
        CreateTaskRequest request,
        HttpContext httpContext,
        CreateTaskCommand command,
        CancellationToken cancellationToken) =>
    {
        var res = await command.ExecuteAsync(projectId, request, httpContext.TraceIdentifier, cancellationToken);
        return res.Success
            ? WriteCreatedJsonBytes(res.Data, httpContext, $"/api/v1/tasks/{res.Data!.Id}")
            : WriteProblemBytes(res.ErrorCode, res.ErrorMessage, res.StatusCode, httpContext.TraceIdentifier);
    });

    tasks.MapPatch("/tasks/{id:guid}", async (
        Guid id,
        UpdateTaskRequest request,
        HttpContext httpContext,
        UpdateTaskCommand command,
        CancellationToken cancellationToken) =>
    {
        var res = await command.ExecuteAsync(id, request, httpContext.TraceIdentifier, cancellationToken);
        return res.Success
            ? WriteJsonBytes(res.Data)
            : WriteProblemBytes(res.ErrorCode, res.ErrorMessage, res.StatusCode, httpContext.TraceIdentifier);
    });

    tasks.MapDelete("/tasks/{id:guid}", async (
        Guid id,
        HttpContext httpContext,
        DeleteTaskCommand command,
        CancellationToken cancellationToken) =>
    {
        var res = await command.ExecuteAsync(id, httpContext.TraceIdentifier, cancellationToken);
        return res.Success
            ? WriteJsonBytes(new { deleted = true })
            : WriteProblemBytes(res.ErrorCode, res.ErrorMessage, res.StatusCode, httpContext.TraceIdentifier);
    });

    tasks.MapPost("/tasks/dependencies", async (
        CreateTaskDependencyRequest request,
        HttpContext httpContext,
        AddTaskDependencyCommand command,
        CancellationToken cancellationToken) =>
    {
        var res = await command.ExecuteAsync(request, httpContext.TraceIdentifier, cancellationToken);
        return res.Success
            ? WriteCreatedJsonBytes(res.Data, httpContext, $"/api/v1/tasks/{res.Data!.SuccessorId}")
            : WriteProblemBytes(res.ErrorCode, res.ErrorMessage, res.StatusCode, httpContext.TraceIdentifier);
    });
}

static void MapTimeEndpoints(RouteGroupBuilder apiV1)
{
    var time = apiV1.MapGroup(string.Empty)
        .WithTags("Time");

    time.MapPost("/time-entries", async (
        LogTimeEntryRequest request,
        HttpContext httpContext,
        LogTimeEntryCommand command,
        CancellationToken cancellationToken) =>
    {
        var res = await command.ExecuteAsync(request, httpContext.TraceIdentifier, cancellationToken);
        return res.Success
            ? WriteCreatedJsonBytes(res.Data, httpContext, $"/api/v1/timesheets/{res.Data!.Id}")
            : WriteProblemBytes(res.ErrorCode, res.ErrorMessage, res.StatusCode, httpContext.TraceIdentifier);
    });

    time.MapGet("/timesheets", async (
        ITenantContext tenantContext,
        ITenantTimeRepository repo,
        CancellationToken cancellationToken) =>
    {
        if (!tenantContext.IsResolved || tenantContext.Current is null) return Results.Forbid();
        var rows = await repo.ListMyTimesheetsAsync(tenantContext.Current.TenantId, tenantContext.Current.UserId, cancellationToken);
        return WriteJsonBytes(rows);
    });

    time.MapPost("/timesheets/{id:guid}/submit", async (
        Guid id,
        HttpContext httpContext,
        SubmitTimesheetCommand command,
        CancellationToken cancellationToken) =>
    {
        var res = await command.ExecuteAsync(id, httpContext.TraceIdentifier, cancellationToken);
        return res.Success
            ? WriteJsonBytes(res.Data)
            : WriteProblemBytes(res.ErrorCode, res.ErrorMessage, res.StatusCode, httpContext.TraceIdentifier);
    });

    time.MapPost("/timesheets/{id:guid}/review", async (
        Guid id,
        ReviewTimesheetRequest request,
        HttpContext httpContext,
        ReviewTimesheetCommand command,
        CancellationToken cancellationToken) =>
    {
        var res = await command.ExecuteAsync(id, request, httpContext.TraceIdentifier, cancellationToken);
        return res.Success
            ? WriteJsonBytes(res.Data)
            : WriteProblemBytes(res.ErrorCode, res.ErrorMessage, res.StatusCode, httpContext.TraceIdentifier);
    });
}

static void MapTenantAndIamEndpoints(RouteGroupBuilder apiV1)
{
    apiV1.MapPost("/invitations/accept", async (
        AcceptInvitationRequest request,
        HttpContext httpContext,
        AcceptInvitationCommand command,
        CancellationToken cancellationToken) =>
    {
        var res = await command.ExecuteAsync(request, httpContext.TraceIdentifier, cancellationToken);
        return res.Success
            ? WriteJsonBytes(res.Data)
            : WriteProblemBytes(res.ErrorCode, res.ErrorMessage, res.StatusCode, httpContext.TraceIdentifier);
    })
    .WithTags("IAM");

    var tenantsGroup = apiV1.MapGroup("/tenants")
        .WithTags("Tenants");

    tenantsGroup.MapPost("", async (
        CreateTenantRequest request,
        HttpRequest httpRequest,
        RegisterTenantCommand command,
        CancellationToken cancellationToken) =>
    {
        var idempotencyKey = httpRequest.Headers["Idempotency-Key"].FirstOrDefault();
        var correlationId = httpRequest.HttpContext.TraceIdentifier;

        var result = await command.ExecuteAsync(request, idempotencyKey, correlationId, cancellationToken);

        if (!result.Success)
        {
            return WriteProblemBytes(result.ErrorCode, result.ErrorMessage, result.StatusCode, correlationId);
        }

        return result.IsReplayed
            ? WriteJsonBytes(result.Data)
            : WriteAcceptedJsonBytes(result.Data, httpRequest.HttpContext, $"/api/v1/tenants/{result.Data!.TenantId}/status");
    });

    tenantsGroup.MapGet("/{id:guid}/status", async (
        Guid id,
        GetTenantProvisioningStatusQuery query,
        CancellationToken cancellationToken) =>
    {
        var status = await query.ExecuteAsync(id, cancellationToken);
        return status is null ? Results.NotFound() : WriteJsonBytes(status);
    });

    tenantsGroup.MapPost("/{id:guid}/provision", async (
        Guid id,
        HttpContext httpContext,
        PlatformCatalogDbContext catalogDb,
        ICurrentIdentity currentIdentity,
        ICatalogIdentityQueries identityQueries,
        ITenantDatabaseProvisioner provisioner,
        CancellationToken cancellationToken) =>
    {
        if (string.IsNullOrWhiteSpace(currentIdentity.Issuer) || string.IsNullOrWhiteSpace(currentIdentity.Subject))
            return Results.Unauthorized();

        var user = await identityQueries.FindActiveUserByExternalIdentityAsync(
            currentIdentity.Issuer, currentIdentity.Subject, cancellationToken);
        if (user is null)
            return Results.Forbid();

        var tenant = await catalogDb.Tenants
            .Include(t => t.ProvisioningOperations)
            .FirstOrDefaultAsync(t => t.Id == id && t.OwnerUserId == user.UserId, cancellationToken);
        if (tenant is null)
            return Results.NotFound();

        var latestOp = tenant.ProvisioningOperations.OrderByDescending(o => o.StartedAt).FirstOrDefault();
        if (latestOp is null)
            return Results.NotFound();

        await provisioner.ProvisionAsync(tenant.Id, latestOp.Id, httpContext.TraceIdentifier, cancellationToken);
        httpContext.Response.Headers.Location = $"/api/v1/tenants/{tenant.Id}/status";
        return new RawBytesResult([], StatusCodes.Status202Accepted, "application/json");
    });

    tenantsGroup.MapPost("/{id:guid}/invitations", async (
        Guid id,
        CreateInvitationRequest request,
        HttpContext httpContext,
        InviteMemberCommand command,
        CancellationToken cancellationToken) =>
    {
        var res = await command.ExecuteAsync(id, request, httpContext.TraceIdentifier, cancellationToken);
        return res.Success
            ? WriteCreatedJsonBytes(res.Data, httpContext, $"/api/v1/tenants/{id}/invitations/{res.Data!.InvitationId}")
            : WriteProblemBytes(res.ErrorCode, res.ErrorMessage, res.StatusCode, httpContext.TraceIdentifier);
    })
    .WithTags("IAM");

    tenantsGroup.MapGet("/{id:guid}/members", async (
        Guid id,
        ITenantIamRepository repo,
        ICurrentIdentity currentIdentity,
        ICatalogIdentityQueries identityQueries,
        CancellationToken cancellationToken) =>
    {
        if (!currentIdentity.IsAuthenticated || string.IsNullOrWhiteSpace(currentIdentity.Issuer) || string.IsNullOrWhiteSpace(currentIdentity.Subject))
            return Results.Unauthorized();
        var user = await identityQueries.FindActiveUserByExternalIdentityAsync(currentIdentity.Issuer, currentIdentity.Subject, cancellationToken);
        if (user is null) return Results.Forbid();
        if (!await repo.IsActiveTenantAdminOrOwnerAsync(id, user.UserId, cancellationToken)) return Results.Forbid();
        return WriteJsonBytes(await repo.ListMembersAsync(id, cancellationToken));
    })
    .WithTags("IAM");

    tenantsGroup.MapPatch("/{id:guid}/members/{userId:guid}", async (
        Guid id,
        Guid userId,
        UpdateMemberRequest request,
        HttpContext httpContext,
        UpdateTenantMemberCommand command,
        CancellationToken cancellationToken) =>
    {
        var res = await command.ExecuteAsync(id, userId, request, httpContext.TraceIdentifier, cancellationToken);
        return res.Success
            ? WriteJsonBytes(res.Data)
            : WriteProblemBytes(res.ErrorCode, res.ErrorMessage, res.StatusCode, httpContext.TraceIdentifier);
    })
    .WithTags("IAM");
}

static void MapPlatformEndpoints(RouteGroupBuilder apiV1)
{
    var platformGroup = apiV1.MapGroup("/platform")
        .RequireAuthorization("PlatformOperatorOnly")
        .WithTags("Platform Operations");

    platformGroup.MapGet("/tenants", async (
        IPlatformOperationsRepository repository,
        CancellationToken cancellationToken) =>
    {
        var tenants = await repository.ListTenantsDiagnosticsAsync(cancellationToken);
        return WriteJsonBytes(tenants, statusCode: StatusCodes.Status200OK);
    });

    platformGroup.MapGet("/tenants/{id:guid}/diagnostics", async (
        Guid id,
        GetTenantDiagnosticsQuery query,
        CancellationToken cancellationToken) =>
    {
        var diag = await query.ExecuteAsync(id, cancellationToken);
        return diag is null ? Results.NotFound() : WriteJsonBytes(diag);
    });

    platformGroup.MapPost("/tenants/{id:guid}/lifecycle", async (
        Guid id,
        TenantLifecycleRequest request,
        HttpContext httpContext,
        ICurrentIdentity currentIdentity,
        ICatalogIdentityQueries identityQueries,
        TransitionTenantLifecycleCommand command,
        CancellationToken cancellationToken) =>
    {
        if (string.IsNullOrWhiteSpace(currentIdentity.Issuer) || string.IsNullOrWhiteSpace(currentIdentity.Subject))
            return Results.Unauthorized();

        var actor = await identityQueries.FindActiveUserByExternalIdentityAsync(
            currentIdentity.Issuer, currentIdentity.Subject, cancellationToken);
        if (actor is null) return Results.Forbid();

        var res = await command.ExecuteAsync(id, actor.UserId, request, httpContext.TraceIdentifier, cancellationToken);
        return res.Success
            ? WriteJsonBytes(res.Data)
            : WriteProblemBytes(res.ErrorCode, res.ErrorMessage, res.StatusCode, httpContext.TraceIdentifier);
    });
}

static void MapFinanceEndpoints(RouteGroupBuilder apiV1)
{
    var finance = apiV1.MapGroup(string.Empty)
        .WithTags("Finance");

    finance.MapPut("/projects/{projectId:guid}/budget", async (
        Guid projectId,
        SetProjectBudgetRequest request,
        HttpContext httpContext,
        SetProjectBudgetCommand command,
        CancellationToken cancellationToken) =>
    {
        var res = await command.ExecuteAsync(projectId, request, httpContext.TraceIdentifier, cancellationToken);
        return res.Success
            ? WriteJsonBytes(res.Data, statusCode: res.StatusCode)
            : WriteProblemBytes(res.ErrorCode, res.ErrorMessage, res.StatusCode, httpContext.TraceIdentifier);
    });

    finance.MapPost("/expenses", async (
        CreateExpenseRequest request,
        HttpContext httpContext,
        CreateExpenseCommand command,
        CancellationToken cancellationToken) =>
    {
        var res = await command.ExecuteAsync(request, httpContext.TraceIdentifier, cancellationToken);
        return res.Success
            ? WriteCreatedJsonBytes(res.Data, httpContext, $"/api/v1/expenses/{res.Data!.Id}")
            : WriteProblemBytes(res.ErrorCode, res.ErrorMessage, res.StatusCode, httpContext.TraceIdentifier);
    });

    finance.MapPost("/expenses/{id:guid}/review", async (
        Guid id,
        ReviewExpenseRequest request,
        HttpContext httpContext,
        ReviewExpenseCommand command,
        CancellationToken cancellationToken) =>
    {
        var res = await command.ExecuteAsync(id, request, httpContext.TraceIdentifier, cancellationToken);
        return res.Success
            ? WriteJsonBytes(res.Data, statusCode: res.StatusCode)
            : WriteProblemBytes(res.ErrorCode, res.ErrorMessage, res.StatusCode, httpContext.TraceIdentifier);
    });

    finance.MapGet("/reports/budget", async (
        Guid? projectId,
        HttpContext httpContext,
        GetBudgetReportQuery query,
        CancellationToken cancellationToken) =>
    {
        var res = await query.ExecuteAsync(projectId, cancellationToken);
        return res.Success
            ? WriteJsonBytes(res.Data, statusCode: res.StatusCode)
            : WriteProblemBytes(res.ErrorCode, res.ErrorMessage, res.StatusCode, httpContext.TraceIdentifier);
    });
}

file sealed class RawBytesResult(byte[] payload, int statusCode, string contentType) : IResult
{
    public Task ExecuteAsync(HttpContext httpContext)
    {
        httpContext.Response.StatusCode = statusCode;
        httpContext.Response.ContentType = contentType;
        if (payload.Length > 0)
            httpContext.Response.ContentLength = payload.Length;
        return payload.Length == 0
            ? Task.CompletedTask
            : httpContext.Response.Body.WriteAsync(payload, httpContext.RequestAborted).AsTask();
    }
}

public sealed record DevTokenRequest(string Subject, string Email, string Name = "Dev User");

public partial class Program { }
