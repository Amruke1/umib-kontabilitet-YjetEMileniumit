using System.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MiniERP.Data;
using MiniERP.Security;

namespace MiniERP.Controllers;

[ApiController]
[Route("api/analytics")]
[Authorize(Roles = AppRoles.Administrator + "," + AppRoles.Accountant)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AnalyticsController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get([FromQuery] DateOnly? from, [FromQuery] DateOnly? to,
        [FromQuery] string? sort, CancellationToken ct)
    {
        if (from is not DateOnly start || to is not DateOnly end || start == DateOnly.MinValue ||
            end == DateOnly.MaxValue || start > end)
            return Problem(statusCode: 400, detail: "Zgjidhni një interval të vlefshëm të datave.");
        var monthCount = (end.Year - start.Year) * 12 + end.Month - start.Month + 1;
        if (monthCount > 24 || sort is not (null or "revenue" or "quantity" or "profit"))
            return Problem(statusCode: 400, detail: "Zgjidhni deri në 24 muaj kalendarikë dhe një renditje të vlefshme.");
        var ranking = sort ?? "revenue";

        // Both queries use the same committed, business-specific snapshot. No catalogue
        // price is used for historical sales or valuations, and drafts never contribute.
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var recorded = await db.Query<AnalyticsMonth>($"""
            SELECT date_trunc('month', j."Date"::timestamp)::date AS "Month",
                COALESCE(SUM(l."Credit" - l."Debit") FILTER (WHERE a."Category" = 'revenue'), 0) AS "Revenue",
                COALESCE(SUM(l."Credit" - l."Debit") FILTER (WHERE a."Code" = '4000'), 0) AS "SalesRevenue",
                COALESCE(SUM(l."Debit" - l."Credit") FILTER (WHERE a."Category" = 'expense' AND a."Code" = '5000'), 0) AS "Cost",
                COALESCE(SUM(l."Debit" - l."Credit") FILTER (WHERE a."Category" = 'expense' AND a."Code" <> '5000'), 0) AS "Expenses",
                COALESCE(SUM(l."Debit" - l."Credit") FILTER (WHERE a."Code" IN ('1000', '1010')), 0) AS "NetCash",
                (COUNT(DISTINCT j."Id") FILTER (WHERE a."Code" = '4000' AND j."Source" LIKE 'document:%' AND l."Credit" > 0))::int AS "Invoices"
            FROM erp.journals j
            JOIN erp.journal_lines l ON l."JournalEntryId" = j."Id"
            JOIN erp.accounts a ON a."Id" = l."AccountId"
            WHERE j."Sealed" AND j."Date" BETWEEN {start} AND {end}
            GROUP BY date_trunc('month', j."Date"::timestamp)::date
            """).ToArrayAsync(ct);
        var byMonth = recorded.ToDictionary(row => row.Month);
        var first = new DateOnly(start.Year, start.Month, 1);
        var months = Enumerable.Range(0, monthCount).Select(offset =>
        {
            var date = first.AddMonths(offset);
            return byMonth.GetValueOrDefault(date) ?? new AnalyticsMonth { Month = date };
        }).ToArray();

        // Revenue and sold quantities are historical line snapshots. Original sale cost
        // comes from its physical movement; return cost comes from the immutable credit
        // note line. Returns are negative on their own posting date, not the sale date.
        // If legacy data is missing or has ambiguous cost movements, do not invent cost.
        var products = await db.Query<AnalyticsProduct>($"""
            WITH sale_lines AS (
                SELECT l."ProductId" AS product_id, l."Quantity" AS sold, 0::numeric AS returned,
                    l."Amount" AS revenue,
                    CASE WHEN m.n = 1 AND m.quantity = -l."Quantity" AND m.cost >= 0
                         THEN m.cost ELSE NULL END AS cost
                FROM erp.documents d
                JOIN erp.journals j ON j."Source" = 'document:' || d."Id"::text
                JOIN erp.document_lines l ON l."DocumentId" = d."Id"
                LEFT JOIN LATERAL (
                    SELECT COUNT(*) AS n, SUM(s."Quantity") AS quantity, -SUM(s."Value") AS cost
                    FROM erp.stock_movements s
                    WHERE s."DocumentId" = d."Id" AND s."ProductId" = l."ProductId"
                      AND s."ReturnId" IS NULL AND s."StockCountId" IS NULL
                ) m ON true
                WHERE d."Kind" = 'sale' AND j."Sealed" AND j."Date" BETWEEN {start} AND {end}
                UNION ALL
                SELECT l."ProductId", 0::numeric, l."Quantity", -l."Net", -l."Cost"
                FROM erp.document_returns n
                JOIN erp.documents d ON d."Id" = n."DocumentId"
                JOIN erp.journals j ON j."Source" = 'return:' || n."Id"::text
                JOIN erp.return_lines l ON l."ReturnId" = n."Id"
                WHERE d."Kind" = 'sale' AND j."Sealed" AND j."Date" BETWEEN {start} AND {end}
            ), grouped AS (
                SELECT product_id, SUM(sold) AS sold, SUM(returned) AS returned, SUM(revenue) AS revenue,
                    CASE WHEN COUNT(*) FILTER (WHERE cost IS NULL) = 0 THEN SUM(cost) END AS cost,
                    (COUNT(*) FILTER (WHERE cost IS NULL))::int AS missing
                FROM sale_lines GROUP BY product_id
            )
            SELECT p."Id" AS "ProductId", p."Sku", p."Name",
                g.sold AS "SoldQuantity", g.returned AS "ReturnedQuantity", g.sold - g.returned AS "NetQuantity",
                g.revenue AS "NetRevenue", g.cost AS "Cost", g.revenue - g.cost AS "GrossProfit",
                g.missing AS "MissingCostLines", (COUNT(*) OVER())::int AS "TotalProducts",
                SUM(g.revenue) OVER() AS "AllRevenue", SUM(g.cost) OVER() AS "AllKnownCost",
                (SUM(g.missing) OVER())::int AS "AllMissingCostLines"
            FROM grouped g JOIN erp.products p ON p."Id" = g.product_id
            ORDER BY CASE {ranking}
                WHEN 'quantity' THEN g.sold - g.returned
                WHEN 'profit' THEN g.revenue - g.cost
                ELSE g.revenue END DESC NULLS LAST, p."Id"
            LIMIT 20
            """).ToArrayAsync(ct);

        var revenue = months.Sum(m => m.Revenue);
        var salesRevenue = months.Sum(m => m.SalesRevenue);
        var cost = months.Sum(m => m.Cost);
        var expenses = months.Sum(m => m.Expenses);
        var profit = revenue - cost - expenses;
        var firstProduct = products.FirstOrDefault();
        var productRevenue = firstProduct?.AllRevenue ?? 0m;
        var missingCostLines = firstProduct?.AllMissingCostLines ?? 0;
        var productCost = missingCostLines == 0 ? firstProduct?.AllKnownCost ?? 0m : (decimal?)null;
        await tx.CommitAsync(ct);
        return Ok(new
        {
            from = start, to = end, sort = ranking,
            summary = new
            {
                revenue, salesRevenue, cost, expenses, gross = revenue - cost, profit,
                margin = revenue > 0 ? (decimal?)decimal.Round(profit / revenue * 100m, 2) : null,
                netCash = months.Sum(m => m.NetCash), invoices = months.Sum(m => m.Invoices)
            },
            months = months.Select(m => new { m.Month, m.Revenue, m.Cost, m.Expenses,
                profit = m.Revenue - m.Cost - m.Expenses, m.NetCash, m.Invoices }),
            products = products.Select(p => new { p.ProductId, p.Sku, p.Name, p.SoldQuantity, p.ReturnedQuantity,
                p.NetQuantity, p.NetRevenue, p.Cost, p.GrossProfit, p.MissingCostLines,
                margin = p.NetRevenue > 0 && p.GrossProfit is decimal gross
                    ? (decimal?)decimal.Round(gross / p.NetRevenue * 100m, 2) : null }),
            productTotals = new
            {
                count = firstProduct?.TotalProducts ?? 0,
                revenue = productRevenue, cost = productCost,
                revenueDifference = salesRevenue - productRevenue,
                costDifference = productCost.HasValue ? cost - productCost.Value : (decimal?)null,
                missingCostLines
            }
        });
    }
}

// Unmapped SQL projections, not new database entities.
public sealed class AnalyticsMonth
{
    public DateOnly Month { get; set; }
    public decimal Revenue { get; set; }
    public decimal SalesRevenue { get; set; }
    public decimal Cost { get; set; }
    public decimal Expenses { get; set; }
    public decimal NetCash { get; set; }
    public int Invoices { get; set; }
}

public sealed class AnalyticsProduct
{
    public int ProductId { get; set; }
    public string Sku { get; set; } = "";
    public string Name { get; set; } = "";
    public decimal SoldQuantity { get; set; }
    public decimal ReturnedQuantity { get; set; }
    public decimal NetQuantity { get; set; }
    public decimal NetRevenue { get; set; }
    public decimal? Cost { get; set; }
    public decimal? GrossProfit { get; set; }
    public int MissingCostLines { get; set; }
    public int TotalProducts { get; set; }
    public decimal AllRevenue { get; set; }
    public decimal? AllKnownCost { get; set; }
    public int AllMissingCostLines { get; set; }
}
