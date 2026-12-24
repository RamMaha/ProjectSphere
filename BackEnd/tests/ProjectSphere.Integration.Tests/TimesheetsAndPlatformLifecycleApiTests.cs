using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace ProjectSphere.Integration.Tests;

public sealed class TimesheetsAndPlatformLifecycleApiTests
{
    private static HttpClient CreateTenantClient(ProjectSphereTestFactory factory, string subject, Guid tenantId)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            ProjectSphereTestFactory.TestAuthHandler.SchemeName, subject);
        client.DefaultRequestHeaders.Add("X-Tenant-Id", tenantId.ToString());
        return client;
    }

    private static HttpClient CreatePlatformOperatorClient(ProjectSphereTestFactory factory)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            ProjectSphereTestFactory.TestAuthHandler.SchemeName, "user-a|PlatformOperator");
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
        root.ValueKind == JsonValueKind.Object &&
        root.TryGetProperty("data", out var data) &&
        data.ValueKind == JsonValueKind.Object
            ? data
            : root;

    private static Guid TryGetGuid(JsonElement obj, params string[] names)
    {
        foreach (var name in names)
        {
            if (obj.TryGetProperty(name, out var prop) && prop.TryGetGuid(out var id))
                return id;
        }
        throw new Xunit.Sdk.XunitException($"Missing GUID property [{string.Join(", ", names)}] in: {obj}");
    }

    [Fact]
    public async Task Timesheet_LogEntry_Submit_And_Review_HappyPath()
    {
        await using var factory = new ProjectSphereTestFactory();
        using var client = CreateTenantClient(factory, "user-a", factory.TenantAId);

        var entryRes = await client.PostAsJsonAsync("/api/v1/time-entries", new
        {
            projectId = factory.SeededProjectId,
            taskId = factory.SeededTaskId,
            workDate = "2026-12-24",
            hours = 4.5m,
            notes = "Integration test entry"
        });
        await AssertStatusAsync(entryRes, HttpStatusCode.Created);

        var entryJson = UnwrapData(await entryRes.Content.ReadFromJsonAsync<JsonElement>());
        var timesheetId = TryGetGuid(entryJson, "timesheetId", "TimesheetId", "id", "Id");

        var submitRes = await client.PostAsync($"/api/v1/timesheets/{timesheetId}/submit", content: null);
        await AssertStatusAsync(submitRes, HttpStatusCode.OK);

        var reviewRes = await client.PostAsJsonAsync($"/api/v1/timesheets/{timesheetId}/review", new
        {
            decision = "Approve",
            reason = "Approved in integration test"
        });
        await AssertStatusAsync(reviewRes, HttpStatusCode.OK);
    }

    [Fact]
    public async Task Platform_Diagnostics_And_Lifecycle_Transition_HappyPath()
    {
        await using var factory = new ProjectSphereTestFactory();
        using var operatorClient = CreatePlatformOperatorClient(factory);

        var listRes = await operatorClient.GetAsync("/api/v1/platform/tenants");
        await AssertStatusAsync(listRes, HttpStatusCode.OK);

        var diagRes = await operatorClient.GetAsync($"/api/v1/platform/tenants/{factory.TenantAId}/diagnostics");
        await AssertStatusAsync(diagRes, HttpStatusCode.OK);

        var suspendRes = await operatorClient.PostAsJsonAsync(
            $"/api/v1/platform/tenants/{factory.TenantAId}/lifecycle",
            new { action = "Suspend", reason = "Maintenance check" });
        await AssertStatusAsync(suspendRes, HttpStatusCode.OK);

        var reactivateRes = await operatorClient.PostAsJsonAsync(
            $"/api/v1/platform/tenants/{factory.TenantAId}/lifecycle",
            new { action = "Reactivate", reason = "Maintenance complete" });
        await AssertStatusAsync(reactivateRes, HttpStatusCode.OK);
    }
}
