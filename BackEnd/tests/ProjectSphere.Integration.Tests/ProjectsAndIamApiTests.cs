using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace ProjectSphere.Integration.Tests;

public sealed class ProjectsAndIamApiTests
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
    public async Task MembersList_NonAdminMember_Returns403Forbidden()
    {
        await using var factory = new ProjectSphereTestFactory();
        using var memberClient = CreateTenantClient(factory, "user-ab", factory.TenantAId);

        var res = await memberClient.GetAsync($"/api/v1/tenants/{factory.TenantAId}/members");

        await AssertStatusAsync(res, HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task MembersList_TenantOwner_Returns200Ok()
    {
        await using var factory = new ProjectSphereTestFactory();
        using var ownerClient = CreateTenantClient(factory, "user-a", factory.TenantAId);

        var res = await ownerClient.GetAsync($"/api/v1/tenants/{factory.TenantAId}/members");

        await AssertStatusAsync(res, HttpStatusCode.OK);
        var body = await res.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(body);
        Assert.Equal(JsonValueKind.Array, doc.RootElement.ValueKind);
        Assert.NotEmpty(doc.RootElement.EnumerateArray());
    }

    [Fact]
    public async Task CreateProject_MissingTenantHeader_Returns400BadRequest()
    {
        await using var factory = new ProjectSphereTestFactory();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            ProjectSphereTestFactory.TestAuthHandler.SchemeName, "user-a");

        var res = await client.PostAsJsonAsync("/api/v1/projects", new
        {
            code = "PRJ-99",
            name = "Test Project",
            startDate = "2026-01-10",
            endDate = "2026-06-30",
            priority = 2
        });

        await AssertStatusAsync(res, HttpStatusCode.BadRequest);
    }
}
