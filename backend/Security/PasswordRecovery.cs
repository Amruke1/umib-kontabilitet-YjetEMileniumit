using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using MiniERP.Models;

namespace MiniERP.Security;

public sealed class PasswordRecovery(UserManager<ApplicationUser> users)
{
    private const string Provider = "MiniERP-Recovery";
    private const string Name = "RecoveryCodeHash";

    public async Task<string?> Issue(ApplicationUser user)
    {
        var code = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        var result = await users.SetAuthenticationTokenAsync(user, Provider, Name, Hash(user, code));
        return result.Succeeded ? code : null;
    }

    public async Task<bool> Matches(ApplicationUser user, string code)
    {
        var stored = await users.GetAuthenticationTokenAsync(user, Provider, Name);
        return stored is not null && CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(stored), Encoding.UTF8.GetBytes(Hash(user, code)));
    }

    public async Task<IdentityResult> Reset(ApplicationUser user, string password)
    {
        var token = await users.GeneratePasswordResetTokenAsync(user);
        var changed = await users.ResetPasswordAsync(user, token, password);
        if (!changed.Succeeded) return changed;
        var consumed = await Revoke(user);
        if (!consumed.Succeeded) return consumed;
        var unlocked = await users.SetLockoutEndDateAsync(user, null);
        if (!unlocked.Succeeded) return unlocked;
        return await users.ResetAccessFailedCountAsync(user);
    }

    public Task<IdentityResult> Revoke(ApplicationUser user) =>
        users.RemoveAuthenticationTokenAsync(user, Provider, Name);

    private static string Hash(ApplicationUser user, string code) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(user.Id + ":" + code.Trim().ToUpperInvariant())));
}
