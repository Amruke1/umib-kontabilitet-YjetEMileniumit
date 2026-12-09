using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MiniERP.Data;
using MiniERP.Models;
using MiniERP.Security;

namespace MiniERP.Controllers;

[ApiController]
[Route("api/suppliers")]
[Authorize(Policy = AccessPolicies.SupplierRead)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SuppliersController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<List<Supplier>>> Get(CancellationToken ct) =>
        await db.Suppliers.AsNoTracking().OrderBy(supplier => supplier.Name).ThenBy(supplier => supplier.Id).ToListAsync(ct);

    [HttpGet("{id:int}")]
    public async Task<ActionResult<Supplier>> GetOne(int id, CancellationToken ct) =>
        await db.Suppliers.AsNoTracking().SingleOrDefaultAsync(supplier => supplier.Id == id, ct) is { } supplier
            ? Ok(supplier) : NotFound();

    [HttpPost]
    [Authorize(Policy = AccessPolicies.Administration)]
    public Task<ActionResult<Supplier>> Post(SupplierRequest input, CancellationToken ct) => Save(null, input, ct);

    [HttpPut("{id:int}")]
    [Authorize(Policy = AccessPolicies.Administration)]
    public Task<ActionResult<Supplier>> Put(int id, SupplierRequest input, CancellationToken ct) => Save(id, input, ct);

    private async Task<ActionResult<Supplier>> Save(int? id, SupplierRequest input, CancellationToken ct)
    {
        var email = string.IsNullOrWhiteSpace(input.Email) ? null : input.Email.Trim();
        if (email is not null && !new EmailAddressAttribute().IsValid(email))
        {
            ModelState.AddModelError(nameof(input.Email), "Shkruani një adresë email të vlefshme.");
            return ValidationProblem(ModelState);
        }

        var supplier = id is null ? new Supplier() : await db.Suppliers.FindAsync([id.Value], ct);
        if (supplier is null) return NotFound();
        supplier.Name = input.Name.Trim();
        supplier.Email = email;
        supplier.Phone = string.IsNullOrWhiteSpace(input.Phone) ? null : input.Phone.Trim();
        supplier.Active = input.Active;
        if (id is null) db.Suppliers.Add(supplier);
        await db.SaveChangesAsync(ct);
        return id is null ? Created($"/api/suppliers/{supplier.Id}", supplier) : Ok(supplier);
    }
}

public sealed class SupplierRequest
{
    [Required(ErrorMessage = "Shkruani emrin e furnitorit."), StringLength(150)]
    public string Name { get; init; } = string.Empty;
    [StringLength(254)]
    public string? Email { get; init; }
    [StringLength(30)]
    public string? Phone { get; init; }
    public bool Active { get; init; } = true;
}
