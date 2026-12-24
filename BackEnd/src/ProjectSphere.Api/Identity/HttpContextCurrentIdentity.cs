using System.Security.Claims;
using ProjectSphere.Application.Identity;

namespace ProjectSphere.Api.Identity;

public sealed class HttpContextCurrentIdentity(IHttpContextAccessor httpContextAccessor)
    : ICurrentIdentity
{
    public bool IsAuthenticated =>
        httpContextAccessor.HttpContext?.User.Identity?.IsAuthenticated == true;

    public string? Issuer =>
        FindClaim("iss");

    public string? Subject =>
        FindClaim(ClaimTypes.NameIdentifier) ?? FindClaim("sub");

    public string? Email =>
        FindClaim(ClaimTypes.Email) ?? FindClaim("email");

    public string? DisplayName =>
        FindClaim("name") ?? FindClaim(ClaimTypes.GivenName);

    private string? FindClaim(string claimType) =>
        httpContextAccessor.HttpContext?.User.FindFirstValue(claimType);
}
