using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace ProjectSphere.Integration.Tests;

public sealed class TasksApiTests
{
    private static HttpClient CreateTenantClient(ProjectSphereTestFactory factory, string subject, Guid tenantId)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            ProjectSphereTestFactory.TestAuthHandler.SchemeName, subject);
        client.DefaultRequestHeaders.Add("X-Tenant-Id", tenantId.ToString());
        return client;
    }

    private static async Task AssertExpectedStatusAsync(
        HttpResponseMessage response,
        params HttpStatusCode[] allowed)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(
            allowed.Contains(response.StatusCode),
            $"Expected [{string.Join(", ", allowed)}], got {(int)response.StatusCode} ({response.StatusCode}). Body: {body}");
    }

    private static Guid? TryExtractId(JsonElement root)
    {
        foreach (var name in new[] { "id", "Id", "taskId", "TaskId" })
        {
            if (root.TryGetProperty(name, out var prop) && prop.TryGetGuid(out var id))
                return id;
        }

        if (root.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Object)
            return TryExtractId(data);

        return null;
    }

    private static Guid? TryExtractGuid(JsonElement root, params string[] names)
    {
        foreach (var name in names)
        {
            if (root.TryGetProperty(name, out var prop) && prop.TryGetGuid(out var id))
                return id;
        }

        if (root.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Object)
            return TryExtractGuid(data, names);

        return null;
    }

    private static string? TryExtractString(JsonElement root, params string[] names)
    {
        foreach (var name in names)
        {
            if (root.TryGetProperty(name, out var prop) && prop.ValueKind == JsonValueKind.String)
                return prop.GetString();
        }

        if (root.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Object)
            return TryExtractString(data, names);

        return null;
    }

    [Fact]
    public async Task TasksEndpoints_RequireTenantHeader()
    {
        await using var factory = new ProjectSphereTestFactory();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            ProjectSphereTestFactory.TestAuthHandler.SchemeName, "user-a");

        var res = await client.GetAsync($"/api/v1/projects/{factory.SeededProjectId}/tasks");

        await AssertExpectedStatusAsync(res, HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task TaskLifecycle_CreateListPatchDelete_AndDependencyCycle()
    {
        await using var factory = new ProjectSphereTestFactory();
        using var client = CreateTenantClient(factory, "user-a", factory.TenantAId);

        var createRes = await client.PostAsJsonAsync($"/api/v1/projects/{factory.SeededProjectId}/tasks", new
        {
            statusId = factory.SeededTaskStatusId,
            title = "Wire CI checks",
            description = "Add API tests",
            priority = 1
        });
        await AssertExpectedStatusAsync(createRes, HttpStatusCode.Created, HttpStatusCode.OK);

        var createdJson = await createRes.Content.ReadFromJsonAsync<JsonElement>();
        var createdTaskId = TryExtractId(createdJson) ?? factory.SeededTaskId;
        var statusId = TryExtractGuid(createdJson, "statusId", "StatusId")
            ?? factory.SeededTaskStatusId;
        var rowVersionBase64 = TryExtractString(createdJson, "rowVersionBase64", "RowVersionBase64")
            ?? factory.SeededProjectRowVersionBase64;

        var listRes = await client.GetAsync($"/api/v1/projects/{factory.SeededProjectId}/tasks");
        await AssertExpectedStatusAsync(listRes, HttpStatusCode.OK);

        var patchRes = await client.PatchAsJsonAsync($"/api/v1/tasks/{createdTaskId}", new
        {
            statusId,
            title = "Updated task",
            description = "Add API tests",
            priority = 1,
            rowVersionBase64
        });
        await AssertExpectedStatusAsync(patchRes, HttpStatusCode.OK);

        var depRes = await client.PostAsJsonAsync("/api/v1/tasks/dependencies", new
        {
            taskId = createdTaskId,
            dependsOnTaskId = createdTaskId
        });
        await AssertExpectedStatusAsync(depRes, HttpStatusCode.BadRequest, HttpStatusCode.Conflict);

        var delRes = await client.DeleteAsync($"/api/v1/tasks/{createdTaskId}");
        await AssertExpectedStatusAsync(delRes, HttpStatusCode.OK, HttpStatusCode.NoContent);
    }
}
