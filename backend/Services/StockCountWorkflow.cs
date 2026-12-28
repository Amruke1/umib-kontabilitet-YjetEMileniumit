using System.ComponentModel.DataAnnotations;
using System.Data;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using MiniERP.Data;
using MiniERP.Models;
using MiniERP.Security;
using Npgsql;

namespace MiniERP.Services;

public sealed record NewStockCount(Guid RequestId, int ProductId, DateOnly Date,
    decimal? ExpectedStock, decimal? CountedStock, [Required, StringLength(300)] string Reason);
public sealed record ApproveStockCount(decimal? UnitCost = null);
public sealed record StockCountView(int Id, int ProductId, string Sku, string Name, DateOnly Date, string Status,
    decimal ExpectedStock, decimal CountedStock, decimal Difference, string Reason,
    string CreatedBy, DateTime CreatedAt, string? FinalizedBy, DateTime? FinalizedAt,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? RequiresUnitCost,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? UnitCost,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? ValueDelta);

public sealed class StockCountWorkflow(AppDbContext db)
{
    private const int PageSize = 50;
    private const decimal MaxMoney = 99_999_999_999_999.99m;
    private const decimal MaxQuantity = 9_999_999_999.9999m;
    private const decimal MaxDecimal = 99_999_999_999_999.9999m;
    private static InventoryException Invalid(string text) => new(400, text);
    private static InventoryException Conflict(string text) => new(409, text);
    private static InventoryException Missing() => new(404, "Numërimi ose produkti nuk u gjet.");
    private static decimal RoundMoney(decimal value) => decimal.Round(value, 2, MidpointRounding.AwayFromZero);
    private static decimal Round4(decimal value) => decimal.Round(value, 4, MidpointRounding.AwayFromZero);
    private static bool ValidQuantity(decimal? value) => value is decimal n && n >= 0 && n <= MaxQuantity && Round4(n) == n;
    private static bool Finance(string role) => role is AppRoles.Administrator or AppRoles.Accountant;

    private static StockCountView View(StockCount count, string role)
    {
        var difference = count.CountedStock - count.ExpectedStock;
        return new(count.Id, count.ProductId, count.Sku, count.Name, count.Date, count.Status,
            count.ExpectedStock, count.CountedStock, difference, count.Reason,
            count.CreatedBy, count.CreatedAt, count.FinalizedBy, count.FinalizedAt,
            Finance(role) && count.Status == "draft" ? difference > 0 && count.ExpectedStockValue == 0 : null,
            Finance(role) ? count.UnitCost : null, Finance(role) ? count.ValueDelta : null);
    }

    public async Task<StockCountView[]> List(int? beforeId, string role, CancellationToken ct)
    {
        var query = db.StockCounts.AsNoTracking();
        if (beforeId is int cursor) query = query.Where(c => c.Id < cursor);
        return (await query.OrderByDescending(c => c.Id).Take(PageSize).ToArrayAsync(ct))
            .Select(c => View(c, role)).ToArray();
    }

    public async Task<StockCountView> Get(int id, string role, CancellationToken ct) =>
        View(await db.StockCounts.AsNoTracking().SingleOrDefaultAsync(c => c.Id == id, ct) ?? throw Missing(), role);

    private Task<int?> LatestMovement(int productId, CancellationToken ct) =>
        db.StockMovements.AsNoTracking().Where(m => m.ProductId == productId).MaxAsync(m => (int?)m.Id, ct);

    public async Task<(StockCountView Count, bool Created)> Create(NewStockCount input, string role, string actor, CancellationToken ct)
    {
        if (input.RequestId == Guid.Empty || input.ProductId <= 0 || input.Date == DateOnly.MinValue || input.Date == DateOnly.MaxValue ||
            !ValidQuantity(input.ExpectedStock) || !ValidQuantity(input.CountedStock) ||
            string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Length > 300)
            throw Invalid("Kontrolloni produktin, datën, arsyen dhe sasitë (deri në katër shifra dhjetore).");

        var expected = input.ExpectedStock!.Value;
        var counted = input.CountedStock!.Value;
        var reason = input.Reason.Trim();
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            var prior = await db.StockCounts.AsNoTracking().SingleOrDefaultAsync(c => c.RequestId == input.RequestId, ct);
            if (prior is not null)
            {
                if (prior.ProductId != input.ProductId || prior.Date != input.Date || prior.ExpectedStock != expected ||
                    prior.CountedStock != counted || prior.Reason != reason)
                    throw Conflict("Identifikuesi i kërkesës është përdorur me të dhëna të tjera.");
                return (View(prior, role), false);
            }
            var product = await db.Products.AsNoTracking().SingleOrDefaultAsync(p => p.Id == input.ProductId, ct) ?? throw Missing();
            if (!product.Active) throw Conflict("Produkti nuk është aktiv.");
            if (product.Stock != expected) throw Conflict("Stoku ndryshoi. Rifreskoni dhe përsëritni numërimin.");
            await PostingChronology.RequireStockDate(db, [product.Id], input.Date, ct);
            var count = new StockCount
            {
                RequestId = input.RequestId, ProductId = product.Id, Sku = product.Sku, Name = product.Name,
                Date = input.Date, ExpectedStock = expected, CountedStock = counted,
                ExpectedStockValue = product.StockValue, ExpectedMovementId = await LatestMovement(product.Id, ct),
                Reason = reason, CreatedBy = actor, CreatedAt = DateTime.UtcNow
            };
            db.StockCounts.Add(count);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return (View(count, role), true);
        }
        catch (Exception ex) when (Concurrent(ex))
        { throw Conflict("Stoku ose numërimi ndryshoi njëkohësisht. Rifreskoni dhe provoni përsëri."); }
    }

    public async Task<StockCountView> Post(int id, ApproveStockCount input, string role, string actor, CancellationToken ct)
    {
        if (!Finance(role)) throw new InventoryException(403, "Nuk keni leje për postim.");
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            // Use the same period lock as document, return and payment postings.
            await db.ExecuteAsync($"LOCK TABLE erp.periods IN SHARE MODE", ct);
            var count = await db.StockCounts.SingleOrDefaultAsync(c => c.Id == id, ct) ?? throw Missing();
            if (count.Status == "posted") return View(count, role);
            if (count.Status != "draft") throw Conflict("Numërimi nuk është draft.");
            var product = await db.Products.SingleOrDefaultAsync(p => p.Id == count.ProductId, ct) ?? throw Missing();
            if (!product.Active || product.Stock != count.ExpectedStock || product.StockValue != count.ExpectedStockValue ||
                await LatestMovement(product.Id, ct) != count.ExpectedMovementId)
                throw Conflict("Stoku ndryshoi pas numërimit. Anuloni draftin dhe krijoni një numërim të ri.");
            if (count.CountedStock < product.Reserved)
                throw Conflict("Sasia e numëruar është më e vogël se rezervimet. Rishikoni porositë para postimit.");
            if (await db.Periods.AsNoTracking().AnyAsync(p => p.Closed && p.Start <= count.Date && p.End >= count.Date, ct))
                throw Conflict("Periudha kontabël është e mbyllur.");
            await PostingChronology.RequireStockDate(db, [product.Id], count.Date, ct);

            var delta = count.CountedStock - count.ExpectedStock;
            var amount = Adjustment(product, delta, input.UnitCost);
            var valueDelta = delta < 0 ? -amount : amount;
            var unitCost = delta == 0 ? 0 : Round4(amount / Math.Abs(delta));
            var newValue = product.StockValue + valueDelta;
            if (newValue < 0 || newValue > MaxMoney || amount != RoundMoney(amount))
                throw Conflict("Vlera e stokut nuk mund të postohet pa pajtim kontabël.");
            var averageCost = count.CountedStock == 0 ? 0 : Round4(newValue / count.CountedStock);
            if (unitCost > MaxDecimal || averageCost > MaxDecimal)
                throw Conflict("Vlera ose kostoja e stokut tejkalon kufirin e lejuar.");

            if (delta != 0)
            {
                product.Stock = count.CountedStock;
                product.StockValue = newValue;
                product.AverageCost = averageCost;
                db.StockMovements.Add(new StockMovement
                {
                    ProductId = product.Id, StockCountId = count.Id, Date = count.Date,
                    Quantity = delta, UnitCost = unitCost, Value = valueDelta
                });
                if (amount > 0) await Journal(count, valueDelta, actor, ct);
            }
            count.Status = "posted";
            count.ValueDelta = valueDelta;
            count.UnitCost = unitCost;
            count.FinalizedBy = actor;
            count.FinalizedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return View(count, role);
        }
        catch (Exception ex) when (Concurrent(ex))
        { throw Conflict("Stoku ose numërimi ndryshoi njëkohësisht. Rifreskoni dhe provoni përsëri."); }
    }

    public async Task<StockCountView> Cancel(int id, string role, string actor, CancellationToken ct)
    {
        if (!Finance(role)) throw new InventoryException(403, "Nuk keni leje për anulim.");
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            var count = await db.StockCounts.SingleOrDefaultAsync(c => c.Id == id, ct) ?? throw Missing();
            if (count.Status == "cancelled") return View(count, role);
            if (count.Status != "draft") throw Conflict("Numërimi i postuar nuk mund të anulohet.");
            count.Status = "cancelled";
            count.FinalizedBy = actor;
            count.FinalizedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return View(count, role);
        }
        catch (Exception ex) when (Concurrent(ex))
        { throw Conflict("Numërimi ndryshoi njëkohësisht. Rifreskoni dhe provoni përsëri."); }
    }

    private static decimal Adjustment(Product product, decimal delta, decimal? suppliedCost)
    {
        if (delta > 0 && product.StockValue == 0)
        {
            if (suppliedCost is not decimal cost || cost <= 0 || cost > MaxQuantity || Round4(cost) != cost)
                throw Invalid("Për tepricën pa kosto të njohur, shkruani një kosto pozitive për njësi (deri në katër shifra dhjetore).");
            var amount = RoundMoney(delta * cost);
            if (amount <= 0 || amount > MaxMoney)
                throw Invalid("Vlera e tepricës duhet të jetë së paku 0.01 EUR dhe brenda kufirit të lejuar.");
            return amount;
        }
        if (suppliedCost.HasValue) throw Invalid("Kostoja llogaritet nga vlera mesatare e stokut.");
        if (delta == 0 || product.StockValue == 0) return 0;
        if (product.Stock <= 0) throw Conflict("Gjendja dhe vlera e stokut nuk përputhen.");
        if (delta == -product.Stock) return product.StockValue;
        if (delta < 0) return RoundMoney(product.StockValue * (-delta / product.Stock));
        var rate = product.StockValue / product.Stock;
        if (rate > MaxDecimal) throw Conflict("Kostoja e stokut tejkalon kufirin e lejuar.");
        return RoundMoney(delta * rate);
    }

    private async Task Journal(StockCount count, decimal valueDelta, string actor, CancellationToken ct)
    {
        var source = $"stock-count:{count.Id}";
        var description = $"Numërim fizik #{count.Id} · {count.Sku}";
        var debit = valueDelta > 0 ? "1200" : "5400";
        var credit = valueDelta > 0 ? "5400" : "1200";
        var amount = Math.Abs(valueDelta);
        await db.ExecuteAsync($"""
            INSERT INTO erp.journals ("Date", "Description", "Source", "CreatedBy", "CreatedAt")
            VALUES ({count.Date}, {description}, {source}, {actor}, {DateTime.UtcNow})
            """, ct);
        var inserted = await db.ExecuteAsync($"""
            INSERT INTO erp.journal_lines ("JournalEntryId", "AccountId", "Debit", "Credit")
            SELECT j."Id", a."Id", CASE WHEN a."Code" = {debit} THEN {amount} ELSE 0 END,
                CASE WHEN a."Code" = {credit} THEN {amount} ELSE 0 END
            FROM erp.journals j CROSS JOIN erp.accounts a
            WHERE j."Source" = {source} AND a."Active" AND a."Code" IN ({debit}, {credit})
            """, ct);
        if (inserted != 2) throw Conflict("Mungojnë llogaritë kontabël aktive për rregullimin e inventarit.");
    }

    private static bool Concurrent(Exception ex) => ex.GetBaseException() is PostgresException
    { SqlState: PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.DeadlockDetected or PostgresErrorCodes.UniqueViolation };
}
