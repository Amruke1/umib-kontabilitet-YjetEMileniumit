using System.ComponentModel.DataAnnotations;
using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MiniERP.Data;
using MiniERP.Models;
using Npgsql;

namespace MiniERP.Services;

public sealed record ReturnItem(int ProductId, decimal Quantity);
public sealed record NewReturn(Guid RequestId, DateOnly Date, [Required, StringLength(100)] string Reference,
    [Required, MinLength(1), MaxLength(40)] List<ReturnItem> Lines, string? RefundMethod);
public sealed record ReturnLineView(int ProductId, decimal Quantity, decimal Net, decimal Vat, int VatRate);
public sealed record ReturnView(int Id, int DocumentId, DateOnly Date, string Reference, decimal Net, decimal Vat,
    decimal Total, decimal Refund, string? RefundMethod, ReturnLineView[] Lines);

public sealed class ReturnWorkflow(AppDbContext db)
{
    private static InventoryException Invalid(string message) => new(400, message);
    private static InventoryException Conflict(string message) => new(409, message);
    private static InventoryException Missing() => new(404, "Dokumenti nuk ekziston.");
    private static decimal Money(decimal amount) => decimal.Round(amount, 2, MidpointRounding.AwayFromZero);
    private static decimal Four(decimal amount) => decimal.Round(amount, 4, MidpointRounding.AwayFromZero);
    private const decimal MaxMoney = 99_999_999_999_999.99m;

    public async Task<ReturnView[]> List(int documentId, CancellationToken ct)
    {
        if (!await db.Documents.AnyAsync(d => d.Id == documentId, ct)) throw Missing();
        var notes = await db.DocumentReturns.AsNoTracking().Include(n => n.Lines)
            .Where(n => n.DocumentId == documentId).OrderBy(n => n.Id).ToArrayAsync(ct);
        return notes.Select(View).ToArray();
    }

    public async Task<ReturnView> Post(int documentId, NewReturn input, string actor, CancellationToken ct)
    {
        if (input.RequestId == Guid.Empty || input.Date == DateOnly.MinValue || string.IsNullOrWhiteSpace(input.Reference) ||
            input.Lines is null || input.Lines.Count is < 1 or > 40 ||
            input.Lines.Any(l => l is null || l.ProductId <= 0 || l.Quantity <= 0 || Four(l.Quantity) != l.Quantity) ||
            input.Lines.Select(l => l.ProductId).Distinct().Count() != input.Lines.Count ||
            input.RefundMethod is not (null or "cash" or "bank"))
            throw Invalid("Kontrolloni datën, referencën, sasitë dhe metodën e rimbursimit.");
        var fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            documentId, input.Date, Reference = input.Reference.Trim(), input.RefundMethod,
            Lines = input.Lines.OrderBy(l => l.ProductId).Select(l => new
            { l.ProductId, Quantity = l.Quantity.ToString("G29", CultureInfo.InvariantCulture) })
        })));
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            await db.ExecuteAsync($"LOCK TABLE erp.periods IN SHARE MODE", ct);
            var prior = await db.DocumentReturns.AsNoTracking().Include(n => n.Lines)
                .SingleOrDefaultAsync(n => n.RequestId == input.RequestId, ct);
            if (prior is not null)
            {
                if (prior.Fingerprint != fingerprint) throw Conflict("Kërkesa e kthimit është përdorur me të dhëna të tjera.");
                return View(prior);
            }
            var original = await db.Documents.AsNoTracking().Include(d => d.Lines)
                .SingleOrDefaultAsync(d => d.Id == documentId, ct) ?? throw Missing();
            if (original.Status != "posted" || input.Date < original.Date)
                throw Conflict("Kthimi kërkon një dokument të postuar dhe datë të vlefshme.");
            if (await db.Periods.AnyAsync(p => p.Closed && p.Start <= input.Date && p.End >= input.Date, ct))
                throw Conflict("Periudha e kthimit është e mbyllur.");
            var history = await db.DocumentReturns.AsNoTracking().Include(n => n.Lines)
                .Where(n => n.DocumentId == documentId).ToListAsync(ct);
            if (history.Any(n => n.Date > input.Date)) throw Conflict("Data nuk mund të jetë para një kthimi të mëparshëm.");
            var priorLines = history.SelectMany(n => n.Lines).ToArray();
            var note = new DocumentReturn
            {
                DocumentId = documentId, RequestId = input.RequestId, Fingerprint = fingerprint,
                Date = input.Date, Reference = input.Reference.Trim()
            };
            var productIds = input.Lines.Select(l => l.ProductId).ToArray();
            await PostingChronology.RequireStockDate(db, productIds, input.Date, ct);
            await PostingChronology.RequireSettlementDate(db, documentId, input.Date, ct);
            var products = await db.Products.Where(p => productIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
            var movements = await db.StockMovements.AsNoTracking()
                .Where(m => m.DocumentId == documentId && m.ReturnId == null).ToDictionaryAsync(m => m.ProductId, ct);
            var stockMovements = new List<StockMovement>();
            var sale = original.Kind == "sale";
            foreach (var item in input.Lines)
            {
                var line = original.Lines.SingleOrDefault(l => l.ProductId == item.ProductId);
                if (line is null || !products.TryGetValue(item.ProductId, out var product) ||
                    !movements.TryGetValue(item.ProductId, out var movement))
                    throw Conflict("Produkti nuk ka një rresht dhe lëvizje stokut origjinale.");
                var previous = priorLines.Where(l => l.ProductId == item.ProductId).ToArray();
                var quantity = previous.Sum(l => l.Quantity) + item.Quantity;
                if (quantity > line.Quantity) throw Conflict($"Kthimi tejkalon sasinë origjinale për {line.Sku}.");
                // Cumulative rounding makes several partial notes equal the original amount exactly.
                var net = Money(line.Amount * quantity / line.Quantity) - previous.Sum(l => l.Net);
                var originalVat = Money(line.Amount * line.VatRate / 100m);
                var vat = Money(originalVat * quantity / line.Quantity) - previous.Sum(l => l.Vat);
                decimal cost;
                if (sale)
                {
                    cost = Money(Math.Abs(movement.Value) * quantity / line.Quantity) - previous.Sum(l => l.Cost);
                    product.Stock += item.Quantity;
                    product.StockValue += cost;
                }
                else
                {
                    if (product.Stock - product.Reserved < item.Quantity)
                        throw Conflict($"Stoku i lirë nuk mjafton për kthimin e {line.Sku}.");
                    cost = item.Quantity == product.Stock ? product.StockValue : Money(product.StockValue * item.Quantity / product.Stock);
                    product.Stock -= item.Quantity;
                    product.StockValue -= cost;
                }
                if (product.Stock > MaxMoney || product.StockValue > MaxMoney)
                    throw Conflict("Sasia ose vlera e stokut tejkalon kufirin.");
                product.AverageCost = product.Stock == 0 ? 0 : Four(product.StockValue / product.Stock);
                note.Lines.Add(new DocumentReturnLine { ProductId = item.ProductId, Quantity = item.Quantity,
                    Net = net, Vat = vat, VatRate = line.VatRate, Cost = cost });
                stockMovements.Add(new StockMovement { DocumentId = documentId, ProductId = item.ProductId,
                    Date = input.Date, Quantity = sale ? item.Quantity : -item.Quantity,
                    Value = sale ? cost : -cost, UnitCost = Four(cost / item.Quantity) });
            }
            note.Net = note.Lines.Sum(l => l.Net);
            note.Vat = note.Lines.Sum(l => l.Vat);
            note.Total = note.Net + note.Vat;
            if (note.Total <= 0) throw Invalid("Shuma e kthimit duhet të jetë të paktën 0,01 EUR.");
            var settlement = await DocumentSettlement.For(db, documentId, ct);
            note.Refund = Math.Max(0, settlement.Paid - (original.Total - settlement.Credited - note.Total));
            if (note.Refund > 0)
            {
                if (input.RefundMethod is null) throw Invalid("Zgjidhni mënyrën e rimbursimit të shumës së paguar.");
                if (await db.Payments.AnyAsync(p => p.DocumentId == documentId && !p.Reversed && p.Date > input.Date, ct))
                    throw Conflict("Data e rimbursimit nuk mund të jetë para pagesës.");
                note.RefundMethod = input.RefundMethod;
            }
            db.DocumentReturns.Add(note);
            await db.SaveChangesAsync(ct);
            foreach (var movement in stockMovements) movement.ReturnId = note.Id;
            db.StockMovements.AddRange(stockMovements);
            await Journal(note, sale, actor, ct);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return View(note);
        }
        catch (Exception ex) when (ex.GetBaseException() is PostgresException
            { SqlState: PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.DeadlockDetected or PostgresErrorCodes.UniqueViolation })
        { throw Conflict("Dokumenti, stoku ose pagesa ndryshoi njëkohësisht. Rifreskoni dhe provoni përsëri."); }
    }

    private async Task Journal(DocumentReturn note, bool sale, string actor, CancellationToken ct)
    {
        var entries = new Dictionary<string, decimal>();
        void Add(string code, decimal signed) => entries[code] = entries.GetValueOrDefault(code) + signed;
        var cost = note.Lines.Sum(l => l.Cost);
        if (sale)
        {
            Add("4000", note.Net); Add("2100", note.Vat); Add("1100", -note.Total);
            Add("1200", cost); Add("5000", -cost);
            if (note.Refund > 0) { Add("1100", note.Refund); Add(note.RefundMethod == "cash" ? "1000" : "1010", -note.Refund); }
        }
        else
        {
            Add("2000", note.Total); Add("1300", -note.Vat); Add("1200", -cost);
            Add("5300", cost - note.Net); // Difference from current weighted inventory valuation.
            if (note.Refund > 0) { Add("2000", -note.Refund); Add(note.RefundMethod == "cash" ? "1000" : "1010", note.Refund); }
        }
        var lines = entries.Where(e => e.Value != 0).ToArray();
        var source = $"return:{note.Id}";
        var description = $"Kreditnotë #{note.Id} · Dokumenti #{note.DocumentId} · {note.Reference}";
        await db.ExecuteAsync($"""
            INSERT INTO erp.journals ("Date", "Description", "Source", "CreatedBy", "CreatedAt")
            VALUES ({note.Date}, {description}, {source}, {actor}, {DateTime.UtcNow})
            """, ct);
        var codes = lines.Select(l => l.Key).ToArray();
        var amounts = lines.Select(l => l.Value).ToArray();
        var inserted = await db.ExecuteAsync($"""
            INSERT INTO erp.journal_lines ("JournalEntryId", "AccountId", "Debit", "Credit")
            SELECT j."Id", a."Id", greatest(line.amount, 0), greatest(-line.amount, 0)
            FROM erp.journals j CROSS JOIN unnest({codes}::text[], {amounts}::numeric[]) AS line(code, amount)
            JOIN erp.accounts a ON a."Code" = line.code AND a."Active" WHERE j."Source" = {source}
            """, ct);
        if (inserted != lines.Length) throw Conflict("Mungojnë llogaritë për kreditnotën.");
    }

    private static ReturnView View(DocumentReturn note) => new(note.Id, note.DocumentId, note.Date,
        note.Reference, note.Net, note.Vat, note.Total, note.Refund, note.RefundMethod,
        note.Lines.OrderBy(l => l.ProductId).Select(l => new ReturnLineView(l.ProductId, l.Quantity, l.Net, l.Vat, l.VatRate)).ToArray());
}
