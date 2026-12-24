using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace ProjectSphere.Integration.Tests;

public sealed class FinanceApiTests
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

    private static bool TryGetBool(JsonElement obj, params string[] names)
    {
        foreach (var name in names)
        {
            if (obj.TryGetProperty(name, out var prop) && prop.ValueKind is JsonValueKind.True or JsonValueKind.False)
                return prop.GetBoolean();
        }

        throw new Xunit.Sdk.XunitException($"Missing bool property [{string.Join(", ", names)}] in: {obj}");
    }

    private static decimal TryGetDecimal(JsonElement obj, params string[] names)
    {
        foreach (var name in names)
        {
            if (obj.TryGetProperty(name, out var prop) && prop.TryGetDecimal(out var val))
                return val;
        }

        throw new Xunit.Sdk.XunitException($"Missing decimal property [{string.Join(", ", names)}] in: {obj}");
    }

    [Fact]
    public async Task FinanceEndpoints_RequireTenantHeader()
    {
        await using var factory = new ProjectSphereTestFactory();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            ProjectSphereTestFactory.TestAuthHandler.SchemeName, "user-a");

        var res = await client.GetAsync("/api/v1/reports/budget");

        await AssertStatusAsync(res, HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task BudgetAndExpenses_SetBudget_CreateApproveExpense_AndReport()
    {
        await using var factory = new ProjectSphereTestFactory();
        using var client = CreateTenantClient(factory, "user-a", factory.TenantAId);

        // TenantSettings is unseeded in the in-memory test DB, so GetReportingCurrencyAsync defaults to "USD".
        var budgetRes = await client.PutAsJsonAsync($"/api/v1/projects/{factory.SeededProjectId}/budget", new
        {
            approvedAmount = 10000m,
            currency = "USD"
        });
        await AssertStatusAsync(budgetRes, HttpStatusCode.OK);

        var budgetJson = UnwrapData(await budgetRes.Content.ReadFromJsonAsync<JsonElement>());
        Assert.Equal(factory.SeededProjectId, TryGetGuid(budgetJson, "projectId", "ProjectId"));
        Assert.Equal("USD", TryGetString(budgetJson, "currency", "Currency"));

        var expenseRes = await client.PostAsJsonAsync("/api/v1/expenses", new
        {
            projectId = factory.SeededProjectId,
            categoryId = factory.SeededExpenseCategoryId,
            amount = 250m,
            currency = "USD",
            expenseDate = "2026-12-24",
            submitImmediately = true
        });
        await AssertStatusAsync(expenseRes, HttpStatusCode.Created);

        var expenseJson = UnwrapData(await expenseRes.Content.ReadFromJsonAsync<JsonElement>());
        var expenseId = TryGetGuid(expenseJson, "id", "Id");

        var reviewRes = await client.PostAsJsonAsync($"/api/v1/expenses/{expenseId}/review", new
        {
            decision = "Approve",
            reason = "Verified receipt"
        });
        await AssertStatusAsync(reviewRes, HttpStatusCode.OK);

        var reviewedJson = UnwrapData(await reviewRes.Content.ReadFromJsonAsync<JsonElement>());
        Assert.Equal("Approved", TryGetString(reviewedJson, "status", "Status"));

        var reportRes = await client.GetAsync($"/api/v1/reports/budget?projectId={factory.SeededProjectId}");
        await AssertStatusAsync(reportRes, HttpStatusCode.OK);

        var reportBody = await reportRes.Content.ReadAsStringAsync();
        Assert.Contains(factory.SeededProjectId.ToString(), reportBody, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SetBudget_CurrencyMismatch_Returns409Conflict()
    {
        await using var factory = new ProjectSphereTestFactory();
        using var client = CreateTenantClient(factory, "user-a", factory.TenantAId);

        var res = await client.PutAsJsonAsync($"/api/v1/projects/{factory.SeededProjectId}/budget", new
        {
            approvedAmount = 10000m,
            currency = "AED"
        });

        await AssertStatusAsync(res, HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task ReviewExpense_AlreadyApproved_Returns409Conflict()
    {
        await using var factory = new ProjectSphereTestFactory();
        using var client = CreateTenantClient(factory, "user-a", factory.TenantAId);

        var budgetRes = await client.PutAsJsonAsync($"/api/v1/projects/{factory.SeededProjectId}/budget", new
        {
            approvedAmount = 5000m,
            currency = "USD"
        });
        await AssertStatusAsync(budgetRes, HttpStatusCode.OK);

        var expenseRes = await client.PostAsJsonAsync("/api/v1/expenses", new
        {
            projectId = factory.SeededProjectId,
            categoryId = factory.SeededExpenseCategoryId,
            amount = 150m,
            currency = "USD",
            expenseDate = "2026-12-24",
            submitImmediately = true
        });
        await AssertStatusAsync(expenseRes, HttpStatusCode.Created);

        var expenseJson = UnwrapData(await expenseRes.Content.ReadFromJsonAsync<JsonElement>());
        var expenseId = TryGetGuid(expenseJson, "id", "Id");

        var firstReview = await client.PostAsJsonAsync($"/api/v1/expenses/{expenseId}/review", new
        {
            decision = "Approve",
            reason = "Initial approval"
        });
        await AssertStatusAsync(firstReview, HttpStatusCode.OK);

        var secondReview = await client.PostAsJsonAsync($"/api/v1/expenses/{expenseId}/review", new
        {
            decision = "Reject",
            reason = "Attempting post-approval change"
        });
        await AssertStatusAsync(secondReview, HttpStatusCode.Conflict);
        var body = await secondReview.Content.ReadAsStringAsync();
        Assert.Contains("EXPENSE_LOCKED", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task BudgetReport_OverBudgetExpense_FlagsIsOverBudget()
    {
        await using var factory = new ProjectSphereTestFactory();
        using var client = CreateTenantClient(factory, "user-a", factory.TenantAId);

        var budgetRes = await client.PutAsJsonAsync($"/api/v1/projects/{factory.SeededProjectId}/budget", new
        {
            approvedAmount = 100m,
            currency = "USD"
        });
        await AssertStatusAsync(budgetRes, HttpStatusCode.OK);

        var expenseRes = await client.PostAsJsonAsync("/api/v1/expenses", new
        {
            projectId = factory.SeededProjectId,
            categoryId = factory.SeededExpenseCategoryId,
            amount = 250m,
            currency = "USD",
            expenseDate = "2026-12-24",
            submitImmediately = true
        });
        await AssertStatusAsync(expenseRes, HttpStatusCode.Created);

        var expenseJson = UnwrapData(await expenseRes.Content.ReadFromJsonAsync<JsonElement>());
        var expenseId = TryGetGuid(expenseJson, "id", "Id");

        var reviewRes = await client.PostAsJsonAsync($"/api/v1/expenses/{expenseId}/review", new
        {
            decision = "Approve",
            reason = "Approved despite overrun"
        });
        await AssertStatusAsync(reviewRes, HttpStatusCode.OK);

        var reportRes = await client.GetAsync($"/api/v1/reports/budget?projectId={factory.SeededProjectId}");
        await AssertStatusAsync(reportRes, HttpStatusCode.OK);

        var reportJson = UnwrapData(await reportRes.Content.ReadFromJsonAsync<JsonElement>());
        Assert.True(TryGetDecimal(reportJson, "totalVariance", "TotalVariance") < 0m);

        var projectsArray = reportJson.TryGetProperty("projects", out var pArr)
            ? pArr
            : reportJson.GetProperty("Projects");
        var row = projectsArray.EnumerateArray().First();
        Assert.True(TryGetBool(row, "isOverBudget", "IsOverBudget"));
    }
}