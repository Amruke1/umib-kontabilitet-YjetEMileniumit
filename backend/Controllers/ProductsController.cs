using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MiniERP.Data;
using MiniERP.Models;
using MiniERP.Security;
using Npgsql;

namespace MiniERP.Controllers;

[ApiController]
[Route("api/products")]
[Authorize(Policy = AccessPolicies.ProductRead)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed partial class ProductsController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<List<ProductResponse>>> Get(CancellationToken ct) =>
        await ProjectProducts(db.Products.AsNoTracking().OrderBy(product => product.Sku)).ToListAsync(ct);

    [HttpGet("{id:int}")]
    public async Task<ActionResult<ProductResponse>> GetOne(int id, CancellationToken ct) =>
        await ProjectProducts(db.Products.AsNoTracking().Where(product => product.Id == id))
            .SingleOrDefaultAsync(ct) is { } product
            ? Ok(product) : NotFound();

    [HttpPost]
    [Authorize(Policy = AccessPolicies.Administration)]
    public Task<ActionResult<ProductResponse>> Post(ProductRequest input, CancellationToken ct) =>
        Save(null, input, ct);

    [HttpPut("{id:int}")]
    [Authorize(Policy = AccessPolicies.Administration)]
    public Task<ActionResult<ProductResponse>> Put(int id, ProductRequest input, CancellationToken ct) =>
        Save(id, input, ct);

    private IQueryable<ProductResponse> ProjectProducts(IQueryable<Product> products)
    {
        var showPrice = !User.IsInRole(AppRoles.Warehouse);
        var showCost = User.IsInRole(AppRoles.Administrator) || User.IsInRole(AppRoles.Accountant);
        return products.Select(product => new ProductResponse(
            product.Id, product.Sku, product.Name, product.Stock, product.Reserved, product.Active,
            showPrice ? product.SalePrice : null, showCost ? product.AverageCost : null,
            showCost ? product.StockValue : null, product.MinimumStock,
            product.Active && product.Stock - product.Reserved <= product.MinimumStock));
    }

    private async Task<ActionResult<ProductResponse>> Save(int? id, ProductRequest input, CancellationToken ct)
    {
        var sku = input.Sku.Trim().ToUpperInvariant();
        if (!SkuFormat().IsMatch(sku))
            ModelState.AddModelError(nameof(input.Sku), "SKU duhet të fillojë me shkronjë ose numër dhe mund të përmbajë pikë, vizë ose nënvizë.");
        if (decimal.Round(input.SalePrice, 4) != input.SalePrice)
            ModelState.AddModelError(nameof(input.SalePrice), "Çmimi mund të ketë deri në katër shifra dhjetore.");
        if (input.MinimumStock is decimal minimum && decimal.Round(minimum, 4) != minimum)
            ModelState.AddModelError(nameof(input.MinimumStock), "Stoku minimal mund të ketë deri në katër shifra dhjetore.");
        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        var product = id is null ? new Product() : await db.Products.FindAsync([id.Value], ct);
        if (product is null) return NotFound();
        product.Sku = sku;
        product.Name = input.Name.Trim();
        product.SalePrice = input.SalePrice;
        product.Active = input.Active;
        // Old clients may omit this field; editing other fields must not reset an existing threshold.
        if (input.MinimumStock is decimal threshold) product.MinimumStock = threshold;
        if (id is null) db.Products.Add(product);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "products_sku_key" })
        {
            return Conflict(new ProblemDetails { Detail = "Një produkt me këtë SKU ekziston tashmë." });
        }

        var result = new ProductResponse(product.Id, product.Sku, product.Name, product.Stock,
            product.Reserved, product.Active, product.SalePrice, product.AverageCost, product.StockValue,
            product.MinimumStock, product.Active && product.Stock - product.Reserved <= product.MinimumStock);
        return id is null ? Created($"/api/products/{product.Id}", result) : Ok(result);
    }

    [GeneratedRegex(@"\A[A-Z0-9][A-Z0-9._-]{0,49}\z", RegexOptions.CultureInvariant)]
    private static partial Regex SkuFormat();
}

public sealed class ProductRequest
{
    [Required(ErrorMessage = "Shkruani SKU-në e produktit."), StringLength(50)]
    public string Sku { get; init; } = string.Empty;
    [Required(ErrorMessage = "Shkruani emrin e produktit."), StringLength(150)]
    public string Name { get; init; } = string.Empty;
    [Range(typeof(decimal), "0.0001", "9999999999.9999", ParseLimitsInInvariantCulture = true,
        ErrorMessage = "Shkruani një çmim pozitiv brenda kufirit të lejuar.")]
    public decimal SalePrice { get; init; }
    [Range(typeof(decimal), "0", "9999999999.9999", ParseLimitsInInvariantCulture = true,
        ErrorMessage = "Shkruani një stok minimal nga zero deri në kufirin e lejuar.")]
    public decimal? MinimumStock { get; init; }
    public bool Active { get; init; } = true;
}

public sealed record ProductResponse(int Id, string Sku, string Name, decimal Stock, decimal Reserved, bool Active,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? SalePrice,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? AverageCost,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? StockValue,
    decimal MinimumStock, bool NeedsRestock);
