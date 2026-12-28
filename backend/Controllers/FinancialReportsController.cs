using System.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MiniERP.Data;
using MiniERP.Security;

namespace MiniERP.Controllers;

[ApiController]
[Route("api/accounting/reports")]
[Authorize(Roles = AppRoles.Administrator + "," + AppRoles.Accountant)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class FinancialReportsController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get([FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken ct)
    {
        if (from is null || to is null || from.Value == DateOnly.MinValue || to.Value == DateOnly.MaxValue || from.Value > to.Value)
            return Problem(statusCode: 400, detail: "Zgjidhni një interval të vlefshëm të datave.");
        var start = from.Value;
        var end = to.Value;
        // All statements and subsidiary balances use the same committed snapshot.
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var accounts = await db.Query<ReportAccount>($"""
            SELECT a."Code", a."Name", a."Category",
                COALESCE(SUM(l."Debit" - l."Credit") FILTER (WHERE j."Date" < {start}), 0) AS "Opening",
                COALESCE(SUM(l."Debit" - l."Credit") FILTER (WHERE j."Date" >= {start} AND j."Date" <= {end}), 0) AS "Movement"
            FROM erp.accounts a
            LEFT JOIN erp.journal_lines l ON l."AccountId" = a."Id"
            LEFT JOIN erp.journals j ON j."Id" = l."JournalEntryId" AND j."Sealed" AND j."Date" <= {end}
            GROUP BY a."Code", a."Name", a."Category"
            """).OrderBy(a => a.Code).ToArrayAsync(ct);
        decimal Closing(string category) => accounts.Where(a => a.Category == category).Sum(a => a.Opening + a.Movement);
        decimal Code(string code) => accounts.Where(a => a.Code == code).Sum(a => a.Opening + a.Movement);
        var revenue = -accounts.Where(a => a.Category == "revenue").Sum(a => a.Movement);
        var cost = accounts.Where(a => a.Category == "expense" && a.Code == "5000").Sum(a => a.Movement);
        var expenses = accounts.Where(a => a.Category == "expense" && a.Code != "5000").Sum(a => a.Movement);
        var gross = revenue - cost;
        var profit = gross - expenses;
        var assets = Closing("asset");
        var liabilities = -Closing("liability");
        var bookedEquity = -Closing("equity");
        var unclosedProfit = -Closing("revenue") - Closing("expense");
        var equity = bookedEquity + unclosedProfit;
        var cashAccounts = accounts.Where(a => a.Code is "1000" or "1010").ToArray();
        var openingCash = cashAccounts.Sum(a => a.Opening);
        var closingCash = cashAccounts.Sum(a => a.Opening + a.Movement);

        // Net cash per journal. Internal transfers cancel; ambiguous mixed entries
        // are reported separately, not guessed. Current chart has no investing accounts.
        var flows = await db.Query<ReportCashFlow>($"""
            WITH classified AS (
                SELECT j."Id", l."Debit" - l."Credit" AS amount,
                    CASE WHEN a."Code" IN ('1000','1010') THEN 'cash'
                         WHEN a."Code" IN ('1100','1200','1300','2000','2100') OR a."Category" IN ('revenue','expense') THEN 'operating'
                         WHEN a."Code" = '3000' THEN 'financing'
                         ELSE 'unclassified' END AS kind
                FROM erp.journals j JOIN erp.journal_lines l ON l."JournalEntryId" = j."Id"
                JOIN erp.accounts a ON a."Id" = l."AccountId"
                WHERE j."Sealed" AND j."Date" >= {start} AND j."Date" <= {end}
            ), per_journal AS (
                SELECT "Id", COALESCE(SUM(amount) FILTER (WHERE kind = 'cash'), 0) AS net,
                    CASE WHEN COUNT(DISTINCT kind) FILTER (WHERE kind <> 'cash') = 1
                         THEN MIN(kind) FILTER (WHERE kind <> 'cash') ELSE 'unclassified' END AS kind
                FROM classified GROUP BY "Id"
            )
            SELECT kind AS "Kind", SUM(net) AS "Amount", COUNT(*)::int AS "Count"
            FROM per_journal WHERE net <> 0 GROUP BY kind
            """).ToArrayAsync(ct);
        decimal Flow(string kind) => flows.Where(f => f.Kind == kind).Sum(f => f.Amount);
        var operating = Flow("operating");
        var financing = Flow("financing");
        var investing = Flow("investing");
        var unclassified = Flow("unclassified");
        var net = operating + financing + investing + unclassified;

        // Use the dates of the original and reversing sealed payment journals,
        // not the current Reversed flag, to reconstruct historical balances.
        var documents = await db.Query<ReportDocument>($"""
            WITH paid AS (
                SELECT p."DocumentId", SUM(CASE WHEN j."Source" = 'payment:' || p."Id"::text THEN p."Amount" ELSE -p."Amount" END) AS amount
                FROM erp.payments p JOIN erp.journals j ON j."Source" IN ('payment:' || p."Id"::text, 'payment-reversal:' || p."Id"::text)
                WHERE j."Sealed" AND j."Date" <= {end} GROUP BY p."DocumentId"
            )
            SELECT d."Id", d."Kind", d."PartyName", d."Reference", d."Date", d."DueDate", d."Total" - COALESCE(r.credit, 0) AS "Total",
                COALESCE(p.amount, 0) - COALESCE(r.refund, 0) AS "Paid",
                d."Total" - COALESCE(r.credit, 0) - COALESCE(p.amount, 0) + COALESCE(r.refund, 0) AS "Balance"
            FROM erp.documents d JOIN erp.journals j ON j."Source" = 'document:' || d."Id"::text AND j."Sealed" AND j."Date" <= {end}
            LEFT JOIN paid p ON p."DocumentId" = d."Id"
            LEFT JOIN LATERAL (
                SELECT sum(n."Total") AS credit, sum(n."Refund") AS refund
                FROM erp.document_returns n JOIN erp.journals rj ON rj."Source" = 'return:' || n."Id"::text
                WHERE n."DocumentId" = d."Id" AND rj."Sealed" AND rj."Date" <= {end}
            ) r ON true
            WHERE d."Total" - COALESCE(r.credit, 0) <> COALESCE(p.amount, 0) - COALESCE(r.refund, 0)
            """).OrderBy(d => d.DueDate).ThenBy(d => d.Id).Take(5001).ToArrayAsync(ct);
        if (documents.Length > 5000)
            return Problem(statusCode: 422, detail: "Raporti tejkalon 5000 dokumente të hapura. Kërkohet raportim i faqëzuar.");
        var receivables = documents.Where(d => d.Kind == "sale").ToArray();
        var payables = documents.Where(d => d.Kind == "purchase").ToArray();
        var ar = receivables.Sum(d => d.Balance);
        var ap = payables.Sum(d => d.Balance);
        var vatRates = await db.Query<VatReportRate>($"""
            WITH taxable AS (
                SELECT d."Kind" AS kind, l."VatRate" AS rate, l."Amount" AS net,
                    round(l."Amount" * l."VatRate" / 100, 2) AS vat
                FROM erp.documents d JOIN erp.document_lines l ON l."DocumentId" = d."Id"
                JOIN erp.journals j ON j."Source" = 'document:' || d."Id"::text
                WHERE j."Sealed" AND j."Date" BETWEEN {start} AND {end}
                UNION ALL
                SELECT d."Kind", l."VatRate", -l."Net", -l."Vat"
                FROM erp.document_returns n JOIN erp.return_lines l ON l."ReturnId" = n."Id"
                JOIN erp.documents d ON d."Id" = n."DocumentId"
                JOIN erp.journals j ON j."Source" = 'return:' || n."Id"::text
                WHERE j."Sealed" AND j."Date" BETWEEN {start} AND {end}
            )
            SELECT rates.rate AS "Rate",
                coalesce(sum(t.net) FILTER (WHERE t.kind = 'sale'), 0) AS "SalesNet",
                coalesce(sum(t.vat) FILTER (WHERE t.kind = 'sale'), 0) AS "SalesVat",
                coalesce(sum(t.net) FILTER (WHERE t.kind = 'purchase'), 0) AS "PurchaseNet",
                coalesce(sum(t.vat) FILTER (WHERE t.kind = 'purchase'), 0) AS "PurchaseVat"
            FROM (VALUES (0), (8), (18)) AS rates(rate) LEFT JOIN taxable t ON t.rate = rates.rate
            GROUP BY rates.rate ORDER BY rates.rate
            """).ToArrayAsync(ct);
        var outputVat = vatRates.Sum(r => r.SalesVat);
        var inputVat = vatRates.Sum(r => r.PurchaseVat);
        var outputLedger = -accounts.Where(a => a.Code == "2100").Sum(a => a.Movement);
        var inputLedger = accounts.Where(a => a.Code == "1300").Sum(a => a.Movement);
        await tx.CommitAsync(ct);
        return Ok(new
        {
            from = start, to = end,
            balanceSheet = new { assets, liabilities, bookedEquity, unclosedProfit, equity, difference = assets - liabilities - equity,
                accounts = accounts.Where(a => a.Category is "asset" or "liability" or "equity").Select(a => new { a.Code, a.Name, a.Category,
                    amount = (a.Opening + a.Movement) * (a.Category == "asset" ? 1m : -1m) }) },
            income = new { revenue, cost, gross, expenses, profit,
                grossMargin = revenue > 0 ? (decimal?)decimal.Round(gross / revenue * 100m, 2) : null,
                profitMargin = revenue > 0 ? (decimal?)decimal.Round(profit / revenue * 100m, 2) : null,
                accounts = accounts.Where(a => a.Category is "revenue" or "expense").Select(a => new { a.Code, a.Name, a.Category,
                    amount = a.Movement * (a.Category == "revenue" ? -1m : 1m) }) },
            cashFlow = new { openingCash, closingCash, operating, financing, investing, unclassified, net,
                unclassifiedCount = flows.Where(f => f.Kind == "unclassified").Sum(f => f.Count), difference = closingCash - openingCash - net },
            receivables = new { total = ar, ledger = Code("1100"), difference = ar - Code("1100"), overdue = receivables.Where(d => d.DueDate < end).Sum(d => d.Balance), documents = receivables },
            payables = new { total = ap, ledger = -Code("2000"), difference = ap + Code("2000"), overdue = payables.Where(d => d.DueDate < end).Sum(d => d.Balance), documents = payables },
            vat = new { rates = vatRates, outputVat, inputVat, netVat = outputVat - inputVat,
                outputLedger, inputLedger, difference = outputVat - inputVat - outputLedger + inputLedger,
                outputDifference = outputVat - outputLedger, inputDifference = inputVat - inputLedger }
        });
    }
}

public sealed class VatReportRate
{
    public int Rate { get; set; }
    public decimal SalesNet { get; set; }
    public decimal SalesVat { get; set; }
    public decimal PurchaseNet { get; set; }
    public decimal PurchaseVat { get; set; }
}

public sealed class ReportAccount
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Category { get; set; } = "";
    public decimal Opening { get; set; }
    public decimal Movement { get; set; }
}
public sealed class ReportCashFlow
{
    public string Kind { get; set; } = "";
    public decimal Amount { get; set; }
    public int Count { get; set; }
}
public sealed class ReportDocument
{
    public int Id { get; set; }
    public string Kind { get; set; } = "";
    public string PartyName { get; set; } = "";
    public string Reference { get; set; } = "";
    public DateOnly Date { get; set; }
    public DateOnly DueDate { get; set; }
    public decimal Total { get; set; }
    public decimal Paid { get; set; }
    public decimal Balance { get; set; }
}
