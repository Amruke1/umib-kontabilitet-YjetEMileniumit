using Microsoft.EntityFrameworkCore;
using MiniERP.Data;

namespace MiniERP.Services;

// The current weighted-average cost and settlement balances are updated in posting order.
// Require chronological posting per affected product or document rather than rewriting history.
internal static class PostingChronology
{
    internal static async Task RequireStockDate(AppDbContext db, int[] productIds, DateOnly date, CancellationToken ct)
    {
        if (await db.StockMovements.AsNoTracking().AnyAsync(m => productIds.Contains(m.ProductId) && m.Date > date, ct))
            throw new InventoryException(409, "Data e postimit nuk mund të jetë para një lëvizjeje të mëvonshme të stokut për një nga produktet.");
    }

    internal static async Task RequireSettlementDate(AppDbContext db, int documentId, DateOnly date, CancellationToken ct)
    {
        // Include reversed payments: both the original payment date and the reversal date
        // are relevant to historical statements, even if the current net payment is zero.
        if (await db.Payments.AsNoTracking().AnyAsync(p => p.DocumentId == documentId && p.Date > date, ct) ||
            await db.DocumentReturns.AsNoTracking().AnyAsync(n => n.DocumentId == documentId && n.Date > date, ct) ||
            await db.Query<bool>($"""
                SELECT EXISTS (
                    SELECT 1 FROM erp.payments p JOIN erp.journals j
                        ON j."Source" = 'payment-reversal:' || p."Id"::text
                    WHERE p."DocumentId" = {documentId} AND j."Sealed" AND j."Date" > {date}
                ) AS "Value"
                """).SingleAsync(ct))
            throw new InventoryException(409, "Data nuk mund të jetë para një pagese, kreditnote ose kundërregjistrimi të mëvonshëm të këtij dokumenti.");
    }
}
