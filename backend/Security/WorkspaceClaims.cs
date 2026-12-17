using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using MiniERP.Models;

namespace MiniERP.Security;

public sealed class WorkspaceClaims(UserManager<ApplicationUser> users, RoleManager<IdentityRole<int>> roles,
    IOptions<IdentityOptions> options) : UserClaimsPrincipalFactory<ApplicationUser, IdentityRole<int>>(users, roles, options)
{
    private const string ClaimType = "mini-erp-workspace";

    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(ApplicationUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);
        identity.AddClaim(new Claim(ClaimType, user.WorkspaceId.ToString("N")));
        return identity;
    }

    public static Guid GetWorkspaceId(ClaimsPrincipal? user)
    {
        if (user?.Identity?.IsAuthenticated != true) return Guid.Empty;
        return Guid.TryParseExact(user.FindFirstValue(ClaimType), "N", out var id)
            ? id : throw new InvalidOperationException("An authenticated account requires a workspace.");
    }
}
