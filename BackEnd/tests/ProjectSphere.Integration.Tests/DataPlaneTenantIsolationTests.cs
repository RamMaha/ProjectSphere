using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace ProjectSphere.Integration.Tests;

public sealed class DataPlaneTenantIsolationTests
{
    public static TheoryData<string, string> TenantScopedEndpoints => new()
    {
        { "GET", "/api/v1/projects" },
        { "GET", "/api/v1/tasks/00000000-0000-0000-0000-000000000001" },
        { "POST", "/api/v1/time-entries" },
        { "GET", "/api/v1/timesheets" },
        { "GET", "/api/v1/expenses" },
        { "GET", "/api/v1/reports/budget" }
    };

    [Theory]
    [MemberData(nameof(TenantScopedEndpoints))]
    public async Task MissingTenantHeader_Returns400_ForAllDataPlaneRoutes(string method, string path)
    {
        await using var factory = new ProjectSphereTestFactory();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            ProjectSphereTestFactory.TestAuthHandler.SchemeName, "user-a");

        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (method == "POST")
            request.Content = JsonContent.Create(new { });

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [MemberData(nameof(TenantScopedEndpoints))]
    public async Task SpoofedTenantHeader_Returns403_ForAllDataPlaneRoutes(string method, string path)
    {
        await using var factory = new ProjectSphereTestFactory();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            ProjectSphereTestFactory.TestAuthHandler.SchemeName, "user-a");
        client.DefaultRequestHeaders.Add("X-Tenant-Id", factory.TenantBId.ToString());

        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (method == "POST")
            request.Content = JsonContent.Create(new { });

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.DoesNotContain(factory.TenantDbFactory.RequestedTenantIds, id => id == factory.TenantBId);
    }
}
