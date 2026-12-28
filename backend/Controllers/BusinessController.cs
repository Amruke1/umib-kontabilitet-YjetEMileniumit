using System.ComponentModel.DataAnnotations;
using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MiniERP.Data;
using MiniERP.Models;
using MiniERP.Security;

namespace MiniERP.Controllers;

[ApiController]
[Route("api/business")]
[Authorize]
[RequestSizeLimit(8192)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class BusinessController(AuthDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get() => Ok(new
    {
        profile = await db.BusinessProfiles.AsNoTracking().SingleOrDefaultAsync(profile => profile.WorkspaceId == WorkspaceId),
        currency = "EUR"
    });

    [HttpPut]
    [Authorize(Policy = AccessPolicies.Administration)]
    public async Task<IActionResult> Put(BusinessProfileRequest input)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync(AccountLock.Sql);
        var profile = await db.BusinessProfiles.FindAsync(WorkspaceId);
        var previousSeller = profile is null ? null : InvoiceSeller.FromProfile(profile, reconstructed: true);
        if (profile is null)
        {
            profile = new BusinessProfile { WorkspaceId = WorkspaceId };
            db.BusinessProfiles.Add(profile);
        }
        profile.Name = input.Name.Trim();
        profile.RegistrationNumber = Clean(input.RegistrationNumber);
        profile.VatNumber = Clean(input.VatNumber);
        profile.Email = Clean(input.Email);
        profile.Phone = Clean(input.Phone);
        profile.Address = Clean(input.Address);
        await db.SaveChangesAsync();
        // Older sales with no saved seller get the first available profile, never a later edit.
        var seller = (previousSeller ?? InvoiceSeller.FromProfile(profile, reconstructed: true)).Serialize();
        var schema = WorkspaceId == Guid.Empty ? "erp" : WorkspaceProvisioner.SchemaName(WorkspaceId);
        var backfill = FormattableStringFactory.Create(
            $"UPDATE {schema}.documents SET \"SellerSnapshot\" = {{0}}::jsonb WHERE \"Kind\" = 'sale' AND \"Status\" = 'posted' AND \"SellerSnapshot\" IS NULL",
            seller);
        await db.Database.ExecuteSqlInterpolatedAsync(backfill);
        await transaction.CommitAsync();
        return Ok(new { profile, currency = "EUR" });
    }

    private Guid WorkspaceId => WorkspaceClaims.GetWorkspaceId(User);

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public sealed class BusinessProfileRequest
{
    private string? email;
    [Required, MaxLength(150)]
    public string Name { get; init; } = string.Empty;
    [MaxLength(50)]
    public string? RegistrationNumber { get; init; }
    [MaxLength(50), RegularExpression(@"[0-9]+")]
    public string? VatNumber { get; init; }
    [EmailAddress, MaxLength(254)]
    public string? Email
    {
        get => email;
        init => email = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
    [MaxLength(30)]
    public string? Phone { get; init; }
    [MaxLength(300)]
    public string? Address { get; init; }
}
