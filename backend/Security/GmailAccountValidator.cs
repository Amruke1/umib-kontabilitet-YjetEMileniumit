using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using MiniERP.Data;
using MiniERP.Models;

namespace MiniERP.Security;

// Gmail dots, plus tags and googlemail.com refer to the same mailbox.
// Keep the entered username for sign-in while reserving one mailbox globally.
public sealed class GmailAccountValidator(AuthDbContext db) : IUserValidator<ApplicationUser>
{
    public async Task<IdentityResult> ValidateAsync(UserManager<ApplicationUser> manager, ApplicationUser user)
    {
        var username = await manager.GetUserNameAsync(user);
        if (string.IsNullOrWhiteSpace(username)) return IdentityResult.Success;
        var duplicate = await db.Database.SqlQuery<bool>($"""
            SELECT EXISTS (
                SELECT 1 FROM auth.users
                WHERE "Id" <> {user.Id}
                  AND auth.gmail_mailbox("UserName") = auth.gmail_mailbox({username})
            ) AS "Value"
            """).SingleAsync();
        return duplicate
            ? IdentityResult.Failed(new IdentityError
                { Code = "DuplicateGmailAccount", Description = "Ky Gmail është përdorur tashmë për një llogari." })
            : IdentityResult.Success;
    }
}
