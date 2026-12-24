using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace ProjectSphere.Integration.Tests;

public sealed class IdentityAndHealthSmokeApiTests
{
    private static HttpClient CreateClient(ProjectSphereTestFactory factory, string? subject = null)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        if (!string.IsNullOrWhiteSpace(subject))
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
                ProjectSphereTestFactory.TestAuthHandler.SchemeName, subject);
        }
        return client;
    }

    [Fact]
    public async Task Health_ReturnsOk_WithoutAuth()
    {
        await using var factory = new ProjectSphereTestFactory();
        using var client = CreateClient(factory);

        var response = await client.GetAsync("/health");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Healthy", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Me_And_MyTenants_ReturnSeededIdentityAndTenants()
    {
        await using var factory = new ProjectSphereTestFactory();
        using var client = CreateClient(factory, "user-ab");

        var meResponse = await client.GetAsync("/api/v1/me");
        var meBody = await meResponse.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, meResponse.StatusCode);

        using var meDoc = JsonDocument.Parse(meBody);
        Assert.True(
            meDoc.RootElement.TryGetProperty("primaryEmail", out var emailProp) ||
            meDoc.RootElement.TryGetProperty("PrimaryEmail", out emailProp),
            $"Expected email property in /me response: {meBody}");
        Assert.Equal("ab@test.local", emailProp.GetString(), ignoreCase: true);

        var tenantsResponse = await client.GetAsync("/api/v1/my-tenants");
        var tenantsBody = await tenantsResponse.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, tenantsResponse.StatusCode);
        Assert.Contains(factory.TenantAId.ToString(), tenantsBody, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(factory.TenantBId.ToString(), tenantsBody, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Me_WithoutAuth_Returns401()
    {
        await using var factory = new ProjectSphereTestFactory();
        using var client = CreateClient(factory);

        var response = await client.GetAsync("/api/v1/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
