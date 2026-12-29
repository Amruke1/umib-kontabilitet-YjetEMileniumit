using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MiniERP.Data;
using MiniERP.Models;
using MiniERP.Security;
using MiniERP.Services;

namespace MiniERP.Controllers;

[ApiController]
[Route("api/auth")]
[RequestSizeLimit(8192)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AuthController(
    UserManager<ApplicationUser> users,
    SignInManager<ApplicationUser> signIn,
    AuthDbContext db,
    WorkspaceProvisioner workspaces,
    IAntiforgery antiforgery,
    IOptions<AuthSetupOptions> setup,
    PasswordRecovery recovery,
    ActivityTrail activity) : ControllerBase
{
    [HttpGet("csrf")]
    [AllowAnonymous]
    public IActionResult Csrf() => Ok(new { token = antiforgery.GetAndStoreTokens(HttpContext).RequestToken });

    [HttpGet("setup")]
    [AllowAnonymous]
    public async Task<IActionResult> SetupStatus() => Ok(new
    {
        required = !setup.Value.AllowTesterRegistration && !await db.Users.AnyAsync(user => user.WorkspaceId == Guid.Empty),
        available = setup.Value.BootstrapToken.Length >= 32,
        registrationAvailable = setup.Value.AllowTesterRegistration
    });

    [HttpPost("setup")]
    [AllowAnonymous]
    [EnableRateLimiting("authentication")]
    public async Task<IActionResult> Setup(BootstrapRequest input)
    {
        var expected = setup.Value.BootstrapToken;
        if (expected.Length < 32 || !CryptographicOperations.FixedTimeEquals(
            SHA256.HashData(Encoding.UTF8.GetBytes(expected)),
            SHA256.HashData(Encoding.UTF8.GetBytes(input.SetupToken))))
            return Unauthorized(new ProblemDetails { Detail = "Kodi i konfigurimit nuk është i saktë." });

        ApplicationUser user;
        await using (var transaction = await db.Database.BeginTransactionAsync())
        {
            await db.Database.ExecuteSqlRawAsync(AccountLock.Sql);
            if (await db.Users.AnyAsync(account => account.WorkspaceId == Guid.Empty))
                return Conflict(new ProblemDetails { Detail = "Administratori fillestar është krijuar tashmë." });
            user = new ApplicationUser { UserName = input.UserName.Trim(), DisplayName = input.DisplayName.Trim() };
            var created = await users.CreateAsync(user, input.Password);
            if (!created.Succeeded) return ValidationProblem(new ValidationProblemDetails(IdentitySetup.Errors(created)));
            var assigned = await users.AddToRoleAsync(user, AppRoles.Administrator);
            if (!assigned.Succeeded) return ValidationProblem(new ValidationProblemDetails(IdentitySetup.Errors(assigned)));
            await transaction.CommitAsync();
        }
        await signIn.SignInAsync(user, isPersistent: false);
        var summary = await Summary(user);
        await RecordAuthentication(user, summary, "setup", 200);
        return Ok(summary);
    }

    [HttpPost("register")]
    [AllowAnonymous]
    [EnableRateLimiting("authentication")]
    public async Task<IActionResult> Register(NewAccountRequest input, CancellationToken ct)
    {
        if (!setup.Value.AllowTesterRegistration)
            return StatusCode(StatusCodes.Status403Forbidden,
                new ProblemDetails { Detail = "Regjistrimi publik nuk është aktiv në këtë instalim." });
        ApplicationUser user;
        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            await db.Database.ExecuteSqlRawAsync(AccountLock.Sql, ct);
            user = new ApplicationUser
            {
                UserName = input.UserName.Trim(),
                DisplayName = input.DisplayName.Trim(),
                WorkspaceId = Guid.NewGuid()
            };
            var created = await users.CreateAsync(user, input.Password);
            if (!created.Succeeded) return ValidationProblem(new ValidationProblemDetails(IdentitySetup.Errors(created)));
            var assigned = await users.AddToRoleAsync(user, AppRoles.Administrator);
            if (!assigned.Succeeded) return ValidationProblem(new ValidationProblemDetails(IdentitySetup.Errors(assigned)));
            await workspaces.CreateAsync(user.WorkspaceId, ct);
            await transaction.CommitAsync(ct);
        }
        await signIn.SignInAsync(user, isPersistent: false);
        var summary = await Summary(user);
        await RecordAuthentication(user, summary, "register", 201);
        return StatusCode(StatusCodes.Status201Created, summary);
    }

    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting("authentication")]
    public async Task<IActionResult> Login(LoginRequest input)
    {
        var user = await users.FindByNameAsync(input.UserName.Trim());
        if (user is null || !user.IsActive)
            return Unauthorized(new ProblemDetails { Detail = "Emri i përdoruesit ose fjalëkalimi nuk është i saktë." });
        var result = await signIn.PasswordSignInAsync(user, input.Password, isPersistent: false, lockoutOnFailure: true);
        if (!result.Succeeded)
            return Unauthorized(new ProblemDetails { Detail = "Emri i përdoruesit ose fjalëkalimi nuk është i saktë. Pas shumë tentativave, provoni më vonë." });
        var summary = await Summary(user);
        await RecordAuthentication(user, summary, "login", 200);
        return Ok(summary);
    }

    [HttpGet("me")]
    [Authorize]
    public async Task<IActionResult> Me()
    {
        var user = await users.GetUserAsync(User);
        return user is { IsActive: true } ? Ok(await Summary(user)) : Unauthorized();
    }

    [HttpPut("profile")]
    [Authorize]
    public async Task<IActionResult> Profile(UpdateProfileRequest input)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync(AccountLock.Sql);
        var user = await users.GetUserAsync(User);
        if (user is not { IsActive: true }) return Unauthorized();
        user.DisplayName = input.DisplayName.Trim();
        var updated = await users.UpdateAsync(user);
        if (!updated.Succeeded) return ValidationProblem(new ValidationProblemDetails(IdentitySetup.Errors(updated)));
        await transaction.CommitAsync();
        await signIn.RefreshSignInAsync(user);
        return Ok(await Summary(user));
    }

    [HttpPost("logout")]
    [Authorize]
    public async Task<IActionResult> Logout()
    {
        var user = await users.GetUserAsync(User);
        if (user is not null)
        {
            var revoked = await users.UpdateSecurityStampAsync(user);
            if (!revoked.Succeeded) return Problem("Dalja nuk u përfundua. Provoni përsëri.");
        }
        await signIn.SignOutAsync();
        return NoContent();
    }

    [HttpPost("password")]
    [Authorize]
    [EnableRateLimiting("authentication")]
    public async Task<IActionResult> Password(ChangePasswordRequest input)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync(AccountLock.Sql);
        var user = await users.GetUserAsync(User);
        if (user is not { IsActive: true }) return Unauthorized();
        var result = await users.ChangePasswordAsync(user, input.CurrentPassword, input.NewPassword);
        if (!result.Succeeded) return ValidationProblem(new ValidationProblemDetails(IdentitySetup.Errors(result)));
        var revoked = await recovery.Revoke(user);
        if (!revoked.Succeeded) return ValidationProblem(new ValidationProblemDetails(IdentitySetup.Errors(revoked)));
        await tx.CommitAsync();
        await signIn.RefreshSignInAsync(user);
        return NoContent();
    }

    [HttpPost("recovery-code")]
    [Authorize]
    [EnableRateLimiting("authentication")]
    public async Task<IActionResult> RecoveryCode(RecoveryCodeRequest input)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync(AccountLock.Sql);
        var user = await users.GetUserAsync(User);
        if (user is not { IsActive: true } || !await users.CheckPasswordAsync(user, input.CurrentPassword))
            return BadRequest(new ProblemDetails { Detail = "Fjalëkalimi aktual nuk është i saktë." });
        var code = await recovery.Issue(user);
        if (code is null) return Problem("Kodi nuk u krijua. Provoni përsëri.");
        await tx.CommitAsync();
        return Ok(new { code });
    }

    [HttpPost("recover")]
    [AllowAnonymous]
    [EnableRateLimiting("authentication")]
    public async Task<IActionResult> Recover(RecoverPasswordRequest input)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync(AccountLock.Sql);
        var user = await users.FindByNameAsync(input.UserName.Trim());
        if (user is not { IsActive: true } || !await recovery.Matches(user, input.Code))
            return BadRequest(new ProblemDetails { Detail = "Llogaria ose kodi i rikuperimit nuk është i vlefshëm." });
        var result = await recovery.Reset(user, input.NewPassword);
        if (!result.Succeeded) return ValidationProblem(new ValidationProblemDetails(IdentitySetup.Errors(result)));
        var summary = await Summary(user);
        await tx.CommitAsync();
        await RecordAuthentication(user, summary, "recover-password", 204);
        return NoContent();
    }

    // Anonymous authentication endpoints must use the account that was actually
    // authenticated, not request-body identifiers or an earlier session's principal.
    private Task RecordAuthentication(ApplicationUser user, UserSummary summary, string action, int status) =>
        activity.RecordAsync(new ActivityActor(user.WorkspaceId, user.Id, summary.UserName, summary.Role),
            "security", action, user.Id, status);

    private async Task<UserSummary> Summary(ApplicationUser user) => new(
        user.Id, user.UserName!, user.DisplayName, (await users.GetRolesAsync(user)).Single(), user.IsActive);
}

public sealed record UserSummary(int Id, string UserName, string DisplayName, string Role, bool IsActive);

public sealed class UpdateProfileRequest
{
    [Required(ErrorMessage = "Shkruani emrin e plotë."), MaxLength(100)]
    public string DisplayName { get; init; } = string.Empty;
}

public sealed class LoginRequest
{
    [Required(ErrorMessage = "Shkruani emrin e përdoruesit."), MaxLength(100)]
    public string UserName { get; init; } = string.Empty;
    [Required(ErrorMessage = "Shkruani fjalëkalimin."), MaxLength(128)]
    public string Password { get; init; } = string.Empty;
}

public class NewAccountRequest
{
    [Required(ErrorMessage = "Shkruani emrin e përdoruesit."), StringLength(100, MinimumLength = 3)]
    public string UserName { get; init; } = string.Empty;
    [Required(ErrorMessage = "Shkruani emrin e plotë."), MaxLength(100)]
    public string DisplayName { get; init; } = string.Empty;
    [Required(ErrorMessage = "Shkruani fjalëkalimin."), StringLength(128, MinimumLength = 12,
        ErrorMessage = "Fjalëkalimi duhet të ketë nga 12 deri në 128 karaktere.")]
    public string Password { get; init; } = string.Empty;
}

public sealed class BootstrapRequest : NewAccountRequest
{
    [Required(ErrorMessage = "Shkruani kodin privat të konfigurimit."), MaxLength(256)]
    public string SetupToken { get; init; } = string.Empty;
}

public sealed class ChangePasswordRequest
{
    [Required, MaxLength(128)]
    public string CurrentPassword { get; init; } = string.Empty;
    [Required, StringLength(128, MinimumLength = 12, ErrorMessage = "Fjalëkalimi duhet të ketë nga 12 deri në 128 karaktere.")]
    public string NewPassword { get; init; } = string.Empty;
}

public sealed class RecoveryCodeRequest
{
    [Required, MaxLength(128)]
    public string CurrentPassword { get; init; } = "";
}

public sealed class RecoverPasswordRequest
{
    [Required, MaxLength(100)]
    public string UserName { get; init; } = "";
    [Required, StringLength(48, MinimumLength = 48)]
    public string Code { get; init; } = "";
    [Required, StringLength(128, MinimumLength = 12)]
    public string NewPassword { get; init; } = "";
}
