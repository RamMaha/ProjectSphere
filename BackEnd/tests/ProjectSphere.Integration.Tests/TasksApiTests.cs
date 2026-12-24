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

    private static async Task AssertStatusAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(
            response.StatusCode == expected,
            $"Expected {(int)expected} ({expected}), got {(int)response.StatusCode} ({response.StatusCode}). Body: {body}");
    }

    private static JsonElement UnwrapData(JsonElement root) =>
        root.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Object ? data : root;

    private static Guid TryGetGuid(JsonElement obj, params string[] names)
    {
        foreach (var name in names)
        {
            if (obj.TryGetProperty(name, out var prop) && prop.TryGetGuid(out var id))
                return id;
        }

        throw new Xunit.Sdk.XunitException($"Missing GUID property [{string.Join(", ", names)}] in: {obj}");
    }

    private static string TryGetString(JsonElement obj, params string[] names)
    {
        foreach (var name in names)
        {
            if (obj.TryGetProperty(name, out var prop) && prop.ValueKind == JsonValueKind.String)
                return prop.GetString()!;
        }

        throw new Xunit.Sdk.XunitException($"Missing string property [{string.Join(", ", names)}] in: {obj}");
    }

    [Fact]
    public async Task TasksEndpoints_RequireTenantHeader()
    {
        await using var factory = new ProjectSphereTestFactory();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            ProjectSphereTestFactory.TestAuthHandler.SchemeName, "user-a");

        var res = await client.GetAsync($"/api/v1/projects/{factory.SeededProjectId}/tasks");

        await AssertStatusAsync(res, HttpStatusCode.BadRequest);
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
        await AssertStatusAsync(createRes, HttpStatusCode.Created);

        var created = UnwrapData(await createRes.Content.ReadFromJsonAsync<JsonElement>());
        var createdTaskId = TryGetGuid(created, "id", "Id", "taskId", "TaskId");
        var statusId = TryGetGuid(created, "statusId", "StatusId");
        var rowVersionBase64 = TryGetString(created, "rowVersionBase64", "RowVersionBase64");
        Assert.Equal("Wire CI checks", TryGetString(created, "title", "Title"));

        var listRes = await client.GetAsync($"/api/v1/projects/{factory.SeededProjectId}/tasks");
        await AssertStatusAsync(listRes, HttpStatusCode.OK);
        var listBody = await listRes.Content.ReadAsStringAsync();
        Assert.Contains(createdTaskId.ToString(), listBody, StringComparison.OrdinalIgnoreCase);

        var patchRes = await client.PatchAsJsonAsync($"/api/v1/tasks/{createdTaskId}", new
        {
            statusId,
            title = "Updated task",
            description = "Add API tests",
            priority = 1,
            rowVersionBase64
        });
        await AssertStatusAsync(patchRes, HttpStatusCode.OK);
        var patched = UnwrapData(await patchRes.Content.ReadFromJsonAsync<JsonElement>());
        Assert.Equal("Updated task", TryGetString(patched, "title", "Title"));

        var depRes = await client.PostAsJsonAsync("/api/v1/tasks/dependencies", new
        {
            taskId = createdTaskId,
            dependsOnTaskId = createdTaskId
        });
        await AssertStatusAsync(depRes, HttpStatusCode.BadRequest);

        var delRes = await client.DeleteAsync($"/api/v1/tasks/{createdTaskId}");
        await AssertStatusAsync(delRes, HttpStatusCode.OK);

        var afterDeleteListRes = await client.GetAsync($"/api/v1/projects/{factory.SeededProjectId}/tasks");
        await AssertStatusAsync(afterDeleteListRes, HttpStatusCode.OK);
        var afterDeleteListBody = await afterDeleteListRes.Content.ReadAsStringAsync();
        Assert.DoesNotContain(createdTaskId.ToString(), afterDeleteListBody, StringComparison.OrdinalIgnoreCase);
    }
}

