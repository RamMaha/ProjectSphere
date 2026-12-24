
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace ProjectSphere.Integration.Tests;

public sealed class TimesheetsApiTests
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

    [Fact]
    public async Task TimeEntriesAndTimesheets_HappyPath_AndSubmitReview()
    {
        await using var factory = new ProjectSphereTestFactory();
        using var client = CreateTenantClient(factory, "user-a", factory.TenantAId);

        var entryRes = await client.PostAsJsonAsync("/api/v1/time-entries", new
        {
            taskId = factory.SeededTaskId,
            workDate = "2026-12-24",
            hours = 4.0,
            notes = "Integration test work"
        });
        await AssertStatusAsync(entryRes, HttpStatusCode.Created);

        var listRes = await client.GetAsync("/api/v1/timesheets");
        await AssertStatusAsync(listRes, HttpStatusCode.OK);
        var listBody = await listRes.Content.ReadAsStringAsync();
        using var listDoc = JsonDocument.Parse(listBody);
        Assert.Equal(JsonValueKind.Array, listDoc.RootElement.ValueKind);
        Assert.NotEmpty(listDoc.RootElement.EnumerateArray());

        var missingTimesheetId = Guid.NewGuid();
        var submitRes = await client.PostAsync($"/api/v1/timesheets/{missingTimesheetId}/submit", content: null);
        await AssertStatusAsync(submitRes, HttpStatusCode.NotFound);

        var reviewRes = await client.PostAsJsonAsync($"/api/v1/timesheets/{missingTimesheetId}/review", new
        {
            decision = "Approved",
            comment = "Looks good"
        });
        await AssertStatusAsync(reviewRes, HttpStatusCode.NotFound);
    }
}

