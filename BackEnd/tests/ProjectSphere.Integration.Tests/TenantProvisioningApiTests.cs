using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace ProjectSphere.Integration.Tests;

public sealed class TenantProvisioningApiTests
{
    private static HttpClient CreateUserClient(ProjectSphereTestFactory factory, string subject, string? idempotencyKey = null)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            ProjectSphereTestFactory.TestAuthHandler.SchemeName, subject);

        if (!string.IsNullOrWhiteSpace(idempotencyKey))
            client.DefaultRequestHeaders.Add("Idempotency-Key", idempotencyKey);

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

    [Fact]
    public async Task RegisterTenant_IdempotencyKey_ReplaysSameTenantOnRetry()
    {
        await using var factory = new ProjectSphereTestFactory();
        var idempotencyKey = $"idem-{Guid.NewGuid():N}";
        var slug = $"acme-{Guid.NewGuid().ToString("N")[..8]}";

        var payload = new
        {
            name = "Acme Corp",
            slug,
            region = "me-central1",
            planCode = "starter"
        };

        using var client1 = CreateUserClient(factory, "user-a", idempotencyKey);
        var firstRes = await client1.PostAsJsonAsync("/api/v1/tenants", payload);
        await AssertStatusAsync(firstRes, HttpStatusCode.Accepted);

        var firstJson = UnwrapData(await firstRes.Content.ReadFromJsonAsync<JsonElement>());
        var firstTenantId = TryGetGuid(firstJson, "tenantId", "TenantId", "id", "Id");

        using var client2 = CreateUserClient(factory, "user-a", idempotencyKey);
        var replayRes = await client2.PostAsJsonAsync("/api/v1/tenants", payload);
        await AssertStatusAsync(replayRes, HttpStatusCode.OK);

        var replayJson = UnwrapData(await replayRes.Content.ReadFromJsonAsync<JsonElement>());
        var replayTenantId = TryGetGuid(replayJson, "tenantId", "TenantId", "id", "Id");

        Assert.Equal(firstTenantId, replayTenantId);
    }

    [Fact]
    public async Task GetTenantStatus_UnknownId_Returns404NotFound()
    {
        await using var factory = new ProjectSphereTestFactory();
        using var client = CreateUserClient(factory, "user-a");

        var res = await client.GetAsync($"/api/v1/tenants/{Guid.NewGuid()}/status");

        await AssertStatusAsync(res, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Register_Status_And_Provision_Flow()
    {
        await using var factory = new ProjectSphereTestFactory();
        var idempotencyKey = $"idem-{Guid.NewGuid():N}";
        var slug = $"beta-{Guid.NewGuid().ToString("N")[..8]}";

        using var client = CreateUserClient(factory, "user-a", idempotencyKey);

        var registerRes = await client.PostAsJsonAsync("/api/v1/tenants", new
        {
            name = "Beta Labs",
            slug,
            region = "me-central1",
            planCode = "starter"
        });
        await AssertStatusAsync(registerRes, HttpStatusCode.Accepted);

        var regJson = UnwrapData(await registerRes.Content.ReadFromJsonAsync<JsonElement>());
        var tenantId = TryGetGuid(regJson, "tenantId", "TenantId", "id", "Id");

        var statusRes = await client.GetAsync($"/api/v1/tenants/{tenantId}/status");
        await AssertStatusAsync(statusRes, HttpStatusCode.OK);

        var provisionRes = await client.PostAsync($"/api/v1/tenants/{tenantId}/provision", content: null);
        await AssertStatusAsync(provisionRes, HttpStatusCode.Accepted);
        Assert.Equal($"/api/v1/tenants/{tenantId}/status", provisionRes.Headers.Location?.OriginalString);
    }
}
