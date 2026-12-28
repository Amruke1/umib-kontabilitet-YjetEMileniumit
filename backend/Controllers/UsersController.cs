using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using MiniERP.Data;
using MiniERP.Models;
using MiniERP.Security;

namespace MiniERP.Controllers;

[ApiController]
[Route("api/users")]
[RequestSizeLimit(8192)]
[Authorize(Policy = AccessPolicies.Administration)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class UsersController(UserManager<ApplicationUser> users, AuthDbContext db, PasswordRecovery recovery) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get()
    {
        var accounts = await (from user in db.Users.AsNoTracking()
                              join membership in db.UserRoles on user.Id equals membership.UserId
                              join role in db.Roles on membership.RoleId equals role.Id
                              where user.WorkspaceId == WorkspaceId
                              orderby user.UserName
                              select new UserSummary(user.Id, user.UserName!, user.DisplayName,
                                  role.Name!, user.IsActive)).ToListAsync();
        return Ok(accounts);
    }

    [HttpPost]
    public async Task<IActionResult> Post(CreateUserRequest input)
    {
        if (!AppRoles.All.Contains(input.Role))
            return BadRequest(new ProblemDetails { Detail = "Zgjidhni një nga katër rolet e sistemit." });
        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync(AccountLock.Sql);
        if (!await IsCurrentAdministrator()) return Forbid();
        var user = new ApplicationUser
        {
            UserName = input.UserName.Trim(), DisplayName = input.DisplayName.Trim(), WorkspaceId = WorkspaceId
        };
        var created = await users.CreateAsync(user, input.Password);
        if (!created.Succeeded) return ValidationProblem(new ValidationProblemDetails(IdentitySetup.Errors(created)));
        var assigned = await users.AddToRoleAsync(user, input.Role);
        if (!assigned.Succeeded) return ValidationProblem(new ValidationProblemDetails(IdentitySetup.Errors(assigned)));
        await transaction.CommitAsync();
        return Created($"/api/users/{user.Id}", new UserSummary(user.Id, user.UserName!, user.DisplayName, input.Role, true));
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Put(int id, UpdateUserRequest input)
    {
        if (!AppRoles.All.Contains(input.Role))
            return BadRequest(new ProblemDetails { Detail = "Zgjidhni një nga katër rolet e sistemit." });
        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync(AccountLock.Sql);
        if (!await IsCurrentAdministrator()) return Forbid();
        var user = await users.FindByIdAsync(id.ToString());
        if (user is null || user.WorkspaceId != WorkspaceId) return NotFound();
        if (users.GetUserId(User) == id.ToString())
            return BadRequest(new ProblemDetails { Detail = "Nuk mund ta ndryshoni rolin ose statusin e llogarisë suaj këtu." });
        user.DisplayName = input.DisplayName.Trim();
        user.IsActive = input.IsActive;
        var updated = await users.UpdateAsync(user);
        if (!updated.Succeeded) return ValidationProblem(new ValidationProblemDetails(IdentitySetup.Errors(updated)));
        var previousRoles = await users.GetRolesAsync(user);
        if (previousRoles.Count != 1 || previousRoles[0] != input.Role)
        {
            var removed = await users.RemoveFromRolesAsync(user, previousRoles);
            if (!removed.Succeeded) return ValidationProblem(new ValidationProblemDetails(IdentitySetup.Errors(removed)));
            var assigned = await users.AddToRoleAsync(user, input.Role);
            if (!assigned.Succeeded) return ValidationProblem(new ValidationProblemDetails(IdentitySetup.Errors(assigned)));
        }
        var revoked = await users.UpdateSecurityStampAsync(user);
        if (!revoked.Succeeded) return ValidationProblem(new ValidationProblemDetails(IdentitySetup.Errors(revoked)));
        var removedRecovery = await recovery.Revoke(user);
        if (!removedRecovery.Succeeded) return ValidationProblem(new ValidationProblemDetails(IdentitySetup.Errors(removedRecovery)));
        await transaction.CommitAsync();
        return Ok(new UserSummary(user.Id, user.UserName!, user.DisplayName, input.Role, user.IsActive));
    }

    [HttpPost("{id:int}/recovery-code")]
    [EnableRateLimiting("authentication")]
    public async Task<IActionResult> RecoveryCode(int id, RecoveryCodeRequest input)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync(AccountLock.Sql);
        if (!await IsCurrentAdministrator()) return Forbid();
        var administrator = await users.GetUserAsync(User);
        if (administrator is null || !await users.CheckPasswordAsync(administrator, input.CurrentPassword))
            return BadRequest(new ProblemDetails { Detail = "Fjalëkalimi aktual nuk është i saktë." });
        var user = await users.FindByIdAsync(id.ToString());
        if (user is null || user.WorkspaceId != WorkspaceId) return NotFound();
        if (!user.IsActive || await users.IsInRoleAsync(user, AppRoles.Administrator))
            return BadRequest(new ProblemDetails { Detail = "Kodi i stafit lejohet vetëm për llogaritë aktive të roleve të tjera." });
        var code = await recovery.Issue(user);
        if (code is null) return Problem("Kodi nuk u krijua. Provoni përsëri.");
        await tx.CommitAsync();
        return Ok(new { code });
    }

    private async Task<bool> IsCurrentAdministrator()
    {
        if (!int.TryParse(users.GetUserId(User), out var currentId)) return false;
        var current = await db.Users.AsNoTracking().SingleOrDefaultAsync(user => user.Id == currentId);
        return current is { IsActive: true } && current.WorkspaceId == WorkspaceId &&
            await users.IsInRoleAsync(current, AppRoles.Administrator);
    }

    private Guid WorkspaceId => WorkspaceClaims.GetWorkspaceId(User);
}

public sealed class CreateUserRequest : NewAccountRequest
{
    [Required]
    public string Role { get; init; } = string.Empty;
}

public sealed class UpdateUserRequest
{
    [Required(ErrorMessage = "Shkruani emrin e plotë."), MaxLength(100)]
    public string DisplayName { get; init; } = string.Empty;
    [Required]
    public string Role { get; init; } = string.Empty;
    public bool IsActive { get; init; }
}
