using Microsoft.EntityFrameworkCore;
using MiniERP.Data;

namespace MiniERP.Services;

internal sealed record DocumentSettlement(decimal Paid, decimal Credited, decimal Refunded)
{
    internal static async Task<Dictionary<int, DocumentSettlement>> Load(AppDbContext db, int[] ids, CancellationToken ct)
    {
        if (ids.Length == 0) return [];
        var payments = await db.Payments.AsNoTracking()
            .Where(p => ids.Contains(p.DocumentId) && !p.Reversed)
            .GroupBy(p => p.DocumentId).Select(g => new { Id = g.Key, Amount = g.Sum(p => p.Amount) })
            .ToDictionaryAsync(p => p.Id, p => p.Amount, ct);
        var notes = await db.DocumentReturns.AsNoTracking().Where(n => ids.Contains(n.DocumentId))
            .GroupBy(n => n.DocumentId).Select(g => new { Id = g.Key, Credit = g.Sum(n => n.Total), Refund = g.Sum(n => n.Refund) })
            .ToDictionaryAsync(n => n.Id, ct);
        return ids.ToDictionary(id => id, id =>
        {
            var note = notes.GetValueOrDefault(id);
            return new DocumentSettlement(payments.GetValueOrDefault(id) - (note?.Refund ?? 0),
                note?.Credit ?? 0, note?.Refund ?? 0);
        });
    }

    internal static async Task<DocumentSettlement> For(AppDbContext db, int id, CancellationToken ct) =>
        (await Load(db, [id], ct))[id];
}
