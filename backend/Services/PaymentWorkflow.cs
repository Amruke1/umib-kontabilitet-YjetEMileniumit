using System.ComponentModel.DataAnnotations;
using System.Data;
using Microsoft.EntityFrameworkCore;
using MiniERP.Data;
using MiniERP.Models;
using Npgsql;

namespace MiniERP.Services;

public sealed record PaymentDocument(int Id, string Kind, string PartyName, string Reference,
    DateOnly Date, DateOnly DueDate, decimal Total, decimal Paid, decimal Balance);
public sealed record NewPayment(Guid RequestId, int DocumentId, DateOnly Date, decimal Amount,
    [Required, StringLength(10)] string Method, [Required, StringLength(100)] string Reference);
public sealed record ReversePayment(DateOnly Date);

public sealed class PaymentWorkflow(AppDbContext db)
{
    private const int PageSize = 50;
    private static InventoryException Invalid(string text) => new(400, text);
    private static InventoryException Conflict(string text) => new(409, text);
    private static InventoryException Missing() => new(404, "Dokumenti ose pagesa nuk ekziston.");

    public async Task<PaymentDocument[]> Documents(string kind, int? beforeId, CancellationToken ct)
    {
        if (kind is not ("sale" or "purchase")) throw Invalid("Zgjidhni shitje ose blerje.");
        var query = db.Documents.AsNoTracking().Where(d => d.Kind == kind && d.Status == "posted");
        if (beforeId is int cursor) query = query.Where(d => d.Id < cursor);
        return await query.OrderByDescending(d => d.Id).Take(PageSize)
            .Select(d => new { Document = d, Paid = db.Payments.Where(p => p.DocumentId == d.Id && !p.Reversed).Sum(p => (decimal?)p.Amount) ?? 0m })
            .Select(x => new PaymentDocument(x.Document.Id, x.Document.Kind, x.Document.PartyName, x.Document.Reference,
                x.Document.Date, x.Document.DueDate, x.Document.Total, x.Paid, x.Document.Total - x.Paid)).ToArrayAsync(ct);
    }

    public async Task<Payment[]> History(int documentId, int? beforeId, CancellationToken ct)
    {
        if (!await db.Documents.AnyAsync(d => d.Id == documentId, ct)) throw Missing();
        var query = db.Payments.AsNoTracking().Where(p => p.DocumentId == documentId);
        if (beforeId is int cursor) query = query.Where(p => p.Id < cursor);
        return await query.OrderByDescending(p => p.Id).Take(PageSize).ToArrayAsync(ct);
    }

    public async Task<(Payment Payment, bool Created)> Register(NewPayment input, string actor, CancellationToken ct)
    {
        if (input.RequestId == Guid.Empty || input.DocumentId <= 0 || input.Date == DateOnly.MinValue ||
            input.Amount <= 0 || input.Amount > 99_999_999_999_999.99m || decimal.Round(input.Amount, 2) != input.Amount ||
            input.Method is not ("cash" or "bank") || string.IsNullOrWhiteSpace(input.Reference) || input.Reference.Length > 100)
            throw Invalid("Kontrolloni dokumentin, datën, shumën (dy shifra dhjetore), metodën dhe referencën.");
        var reference = input.Reference.Trim();
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            await db.Database.ExecuteSqlRawAsync("LOCK TABLE erp.periods IN SHARE MODE", ct);
            var prior = await db.Payments.AsNoTracking().SingleOrDefaultAsync(p => p.RequestId == input.RequestId, ct);
            if (prior is not null)
            {
                if (prior.DocumentId != input.DocumentId || prior.Amount != input.Amount || prior.Date != input.Date ||
                    prior.Method != input.Method || prior.Reference != reference)
                    throw Conflict("Identifikuesi i kërkesës është përdorur me të dhëna të tjera.");
                return (prior, false);
            }
            var document = await db.Documents.AsNoTracking().SingleOrDefaultAsync(d => d.Id == input.DocumentId, ct) ?? throw Missing();
            if (document.Status != "posted") throw Conflict("Lejohen pagesa vetëm për dokumente të postuara.");
            if (input.Date < document.Date) throw Invalid("Data e pagesës nuk mund të jetë para datës së dokumentit.");
            await RequireOpenPeriod(input.Date, ct);
            var paid = await db.Payments.Where(p => p.DocumentId == document.Id && !p.Reversed).SumAsync(p => (decimal?)p.Amount, ct) ?? 0m;
            if (input.Amount > document.Total - paid) throw Conflict("Shuma tejkalon detyrimin e mbetur.");
            var payment = new Payment { RequestId = input.RequestId, DocumentId = document.Id, Date = input.Date,
                Amount = input.Amount, Method = input.Method, Reference = reference };
            db.Payments.Add(payment);
            await db.SaveChangesAsync(ct);
            await Journal(payment, document.Kind, input.Date, actor, false, ct);
            await tx.CommitAsync(ct);
            return (payment, true);
        }
        catch (Exception ex) when (Concurrent(ex))
        { throw Conflict("Pagesat ndryshuan njëkohësisht. Rifreskoni dhe provoni të njëjtën kërkesë."); }
    }

    public async Task<Payment> Reverse(int id, DateOnly date, string actor, CancellationToken ct)
    {
        if (date == DateOnly.MinValue) throw Invalid("Zgjidhni datën e kundërregjistrimit.");
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            await db.Database.ExecuteSqlRawAsync("LOCK TABLE erp.periods IN SHARE MODE", ct);
            var payment = await db.Payments.SingleOrDefaultAsync(p => p.Id == id, ct) ?? throw Missing();
            if (payment.Reversed) return payment;
            if (date < payment.Date) throw Invalid("Data e kundërregjistrimit nuk mund të jetë para pagesës.");
            await RequireOpenPeriod(date, ct);
            var document = await db.Documents.AsNoTracking().SingleAsync(d => d.Id == payment.DocumentId, ct);
            if (document.Status != "posted") throw Conflict("Dokumenti nuk është i postuar.");
            var originalSource = $"payment:{payment.Id}";
            var originalExists = await db.Database.SqlQuery<int>($"""
                SELECT count(*)::int AS "Value" FROM erp.journals WHERE "Source" = {originalSource} AND "Sealed"
                """).SingleAsync(ct);
            if (originalExists != 1) throw Conflict("Pagesa nuk ka regjistrimin origjinal kontabël. Kërkohet pajtim manual.");
            await Journal(payment, document.Kind, date, actor, true, ct);
            payment.Reversed = true;
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return payment;
        }
        catch (Exception ex) when (Concurrent(ex))
        { throw Conflict("Pagesa ndryshoi njëkohësisht. Rifreskoni dhe provoni përsëri."); }
    }

    private async Task RequireOpenPeriod(DateOnly date, CancellationToken ct)
    {
        if (await db.Periods.AsNoTracking().AnyAsync(p => p.Closed && p.Start <= date && p.End >= date, ct))
            throw Conflict("Periudha kontabël është e mbyllur.");
    }

    private async Task Journal(Payment payment, string kind, DateOnly date, string actor, bool reverse, CancellationToken ct)
    {
        var cash = payment.Method == "cash" ? "1000" : "1010";
        var debit = kind == "sale" ? cash : "2000";
        var credit = kind == "sale" ? "1100" : cash;
        if (reverse) (debit, credit) = (credit, debit);
        var source = reverse ? $"payment-reversal:{payment.Id}" : $"payment:{payment.Id}";
        var description = $"{(reverse ? "Kundërregjistrim" : "Pagesë")} #{payment.Id} · Dokumenti #{payment.DocumentId}";
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO erp.journals ("Date", "Description", "Source", "CreatedBy", "CreatedAt")
            VALUES ({date}, {description}, {source}, {actor}, {DateTime.UtcNow})
            """, ct);
        var inserted = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO erp.journal_lines ("JournalEntryId", "AccountId", "Debit", "Credit")
            SELECT j."Id", a."Id", CASE WHEN a."Code" = {debit} THEN {payment.Amount} ELSE 0 END,
                CASE WHEN a."Code" = {credit} THEN {payment.Amount} ELSE 0 END
            FROM erp.journals j CROSS JOIN erp.accounts a
            WHERE j."Source" = {source} AND a."Active" AND a."Code" IN ({debit}, {credit})
            """, ct);
        if (inserted != 2) throw Conflict("Mungojnë llogaritë kontabël aktive për pagesën.");
    }

    private static bool Concurrent(Exception ex)
    {
        var pg = ex as PostgresException ?? (ex as DbUpdateException)?.InnerException as PostgresException;
        return pg is { SqlState: PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.DeadlockDetected or PostgresErrorCodes.UniqueViolation };
    }
}
