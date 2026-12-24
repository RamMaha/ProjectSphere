using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace ProjectSphere.Integration.Tests;

public sealed class IamInvitationAndMemberApiTests
{
    private static HttpClient CreateTenantClient(
        ProjectSphereTestFactory factory,
        string subject,
        Guid? tenantId = null)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            ProjectSphereTestFactory.TestAuthHandler.SchemeName, subject);

        if (tenantId is not null)
            client.DefaultRequestHeaders.Add("X-Tenant-Id", tenantId.Value.ToString());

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


    private static string? TryExtractToken(JsonElement obj)
    {
        string[] preferredNames =
        [
            "invitationToken", "InvitationToken",
            "token", "Token",
            "inviteToken", "InviteToken",
            "rawToken", "RawToken",
            "secret", "Secret"
        ];

        foreach (var name in preferredNames)
        {
            if (obj.TryGetProperty(name, out var prop) && prop.ValueKind == JsonValueKind.String)
            {
                var value = prop.GetString();
                if (!string.IsNullOrWhiteSpace(value))
                    return value;
            }
        }

        if (obj.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in obj.EnumerateObject())
            {
                if (prop.Value.ValueKind == JsonValueKind.String &&
                    prop.Name.Contains("token", StringComparison.OrdinalIgnoreCase))
                {
                    var value = prop.Value.GetString();
                    if (!string.IsNullOrWhiteSpace(value))
                        return value;
                }
            }
        }

        return null;
    }

    private static async Task<string> ResolveUserEmailAsync(HttpClient ownerClient, Guid tenantId, Guid userId)
    {
        var membersRes = await ownerClient.GetAsync($"/api/v1/tenants/{tenantId}/members");
        await AssertStatusAsync(membersRes, HttpStatusCode.OK);

        using var membersDoc = JsonDocument.Parse(await membersRes.Content.ReadAsStringAsync());
        var root = UnwrapData(membersDoc.RootElement);
        var membersArray = root.ValueKind == JsonValueKind.Array
            ? root
            : (root.TryGetProperty("items", out var items) && items.ValueKind == JsonValueKind.Array ? items : default);

        if (membersArray.ValueKind == JsonValueKind.Array)
        {
            foreach (var member in membersArray.EnumerateArray())
            {
                if (member.TryGetProperty("userId", out var uidProp) &&
                    uidProp.TryGetGuid(out var id) &&
                    id == userId &&
                    member.TryGetProperty("primaryEmail", out var emailProp) &&
                    emailProp.ValueKind == JsonValueKind.String)
                {
                    var email = emailProp.GetString();
                    if (!string.IsNullOrWhiteSpace(email))
                        return email;
                }
            }
        }

        return "ab@test.local";
    }

    [Fact]
    public async Task AcceptInvitation_EmptyToken_Returns400InvalidToken()
    {
        await using var factory = new ProjectSphereTestFactory();
        using var acceptClient = CreateTenantClient(factory, "user-ab");

        var res = await acceptClient.PostAsJsonAsync(
            "/api/v1/invitations/accept",
            new { invitationToken = string.Empty });

        await AssertStatusAsync(res, HttpStatusCode.BadRequest);
        var body = await res.Content.ReadAsStringAsync();
        Assert.Contains("INVALID_TOKEN", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Invitation_Create_Accept_And_RejectReplay()
    {
        await using var factory = new ProjectSphereTestFactory();
        using var ownerClient = CreateTenantClient(factory, "user-a", factory.TenantAId);

        var inviteeEmail = await ResolveUserEmailAsync(ownerClient, factory.TenantAId, factory.UserABId);

        var inviteRes = await ownerClient.PostAsJsonAsync(
            $"/api/v1/tenants/{factory.TenantAId}/invitations",
            new
            {
                email = inviteeEmail,
                roleCode = "Member"
            });
        await AssertStatusAsync(inviteRes, HttpStatusCode.Created);

        var inviteBody = await inviteRes.Content.ReadAsStringAsync();
        using var inviteDoc = JsonDocument.Parse(inviteBody);
        var inviteJson = UnwrapData(inviteDoc.RootElement);
        var token = TryExtractToken(inviteJson);

        Assert.False(
            string.IsNullOrWhiteSpace(token),
            $"Could not find an invitation token in POST /invitations response. Body: {inviteBody}");

        using var acceptClient = CreateTenantClient(factory, "user-ab");
        var acceptRes = await acceptClient.PostAsJsonAsync(
            "/api/v1/invitations/accept",
            new { invitationToken = token });
        await AssertStatusAsync(acceptRes, HttpStatusCode.OK);

        // Replaying an already-accepted invitation token should fail with 400/409
        var replayRes = await acceptClient.PostAsJsonAsync(
            "/api/v1/invitations/accept",
            new { invitationToken = token });
        var replayBody = await replayRes.Content.ReadAsStringAsync();
        Assert.True(
            replayRes.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Conflict,
            $"Expected 400 or 409 on replay, got {(int)replayRes.StatusCode}. Body: {replayBody}");
    }

    [Fact]
    public async Task MemberPatch_NonAdmin_Returns403_And_OwnerUpdate_Succeeds()
    {
        await using var factory = new ProjectSphereTestFactory();

        using var memberClient = CreateTenantClient(factory, "user-ab", factory.TenantAId);
        var forbiddenRes = await memberClient.PatchAsJsonAsync(
            $"/api/v1/tenants/{factory.TenantAId}/members/{factory.UserABId}",
            new { membershipState = "Active", roles = new[] { "ProjectManager" } });
        await AssertStatusAsync(forbiddenRes, HttpStatusCode.Forbidden);

        using var ownerClient = CreateTenantClient(factory, "user-a", factory.TenantAId);
        var okRes = await ownerClient.PatchAsJsonAsync(
            $"/api/v1/tenants/{factory.TenantAId}/members/{factory.UserABId}",
            new { membershipState = "Active", roles = new[] { "ProjectManager" } });
        await AssertStatusAsync(okRes, HttpStatusCode.OK);

        var membersRes = await ownerClient.GetAsync($"/api/v1/tenants/{factory.TenantAId}/members");
        await AssertStatusAsync(membersRes, HttpStatusCode.OK);
        var membersBody = await membersRes.Content.ReadAsStringAsync();
        Assert.Contains(factory.UserABId.ToString(), membersBody, StringComparison.OrdinalIgnoreCase);
    }
}
