using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MiniERP.Data;
using MiniERP.Security;

namespace MiniERP.Controllers;

[ApiController]
[Route("api/accounting")]
[Authorize(Roles = AppRoles.Administrator + "," + AppRoles.Accountant)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AccountingController(AppDbContext db) : ControllerBase
{
    [HttpGet("trial-balance")]
    public async Task<IActionResult> TrialBalance([FromQuery] DateOnly? asOf, CancellationToken ct)
    {
        // A single statement gives every account the same database snapshot.
        var through = asOf ?? DateOnly.MaxValue;
        var rows = await db.Database.SqlQuery<AccountBalanceRow>($"""
            SELECT a."Id", a."Code", a."Name", a."Category", a."Active",
                   COALESCE(t.debit, 0) AS "Debit", COALESCE(t.credit, 0) AS "Credit"
            FROM erp.accounts a
            LEFT JOIN (
                SELECT l."AccountId", SUM(l."Debit") AS debit, SUM(l."Credit") AS credit
                FROM erp.journal_lines l JOIN erp.journals j ON j."Id" = l."JournalEntryId"
                WHERE j."Sealed" AND j."Date" <= {through}
                GROUP BY l."AccountId"
            ) t ON t."AccountId" = a."Id"
            """).OrderBy(a => a.Code).ToArrayAsync(ct);
        var debit = rows.Sum(a => a.Debit);
        var credit = rows.Sum(a => a.Credit);
        return Ok(new { asOf, accounts = rows.Select(a => new { a.Id, a.Code, a.Name, a.Category, a.Active, a.Debit, a.Credit,
                closingDebit = Math.Max(a.Debit - a.Credit, 0m), closingCredit = Math.Max(a.Credit - a.Debit, 0m) }),
            totalDebit = debit, totalCredit = credit, difference = debit - credit,
            totalClosingDebit = rows.Sum(a => Math.Max(a.Debit - a.Credit, 0m)),
            totalClosingCredit = rows.Sum(a => Math.Max(a.Credit - a.Debit, 0m)),
            balanced = debit == credit });
    }

    [HttpGet("journals")]
    public async Task<IActionResult> Journals([FromQuery] DateOnly? from, [FromQuery] DateOnly? to,
        [FromQuery] int? beforeId, CancellationToken ct)
    {
        if ((from.HasValue && to.HasValue && from.Value > to.Value) || beforeId is <= 0)
            return Problem(statusCode: 400, detail: "Kontrolloni intervalin e datave dhe faqen e kërkuar.");
        var start = from ?? DateOnly.MinValue;
        var end = to ?? DateOnly.MaxValue;
        var cursor = (long?)beforeId ?? (long)int.MaxValue + 1;
        var rows = await db.Database.SqlQuery<JournalSummaryRow>($"""
            SELECT j."Id", j."Date", j."Description", j."Source", j."CreatedBy",
                   SUM(l."Debit") AS "Debit", SUM(l."Credit") AS "Credit"
            FROM erp.journals j JOIN erp.journal_lines l ON l."JournalEntryId" = j."Id"
            WHERE j."Sealed" AND j."Date" >= {start} AND j."Date" <= {end} AND j."Id" < {cursor}
            GROUP BY j."Id", j."Date", j."Description", j."Source", j."CreatedBy"
            """).OrderByDescending(j => j.Id).Take(51).ToArrayAsync(ct);
        var page = rows.Take(50).ToArray();
        return Ok(new { entries = page, nextBeforeId = rows.Length > 50 ? (int?)page[^1].Id : null });
    }

    [HttpGet("journals/{id:int}")]
    public async Task<IActionResult> Journal(int id, CancellationToken ct)
    {
        var lines = await db.Database.SqlQuery<JournalDetailRow>($"""
            SELECT l."Id", a."Code", a."Name", l."Debit", l."Credit"
            FROM erp.journal_lines l
            JOIN erp.journals j ON j."Id" = l."JournalEntryId"
            JOIN erp.accounts a ON a."Id" = l."AccountId"
            WHERE j."Id" = {id} AND j."Sealed"
            """).OrderBy(l => l.Id).ToArrayAsync(ct);
        if (lines.Length == 0) return Problem(statusCode: 404, detail: "Ditari i postuar nuk u gjet.");
        return Ok(lines);
    }

    [HttpGet("periods")]
    public async Task<IActionResult> Periods(CancellationToken ct) =>
        Ok(await db.Periods.AsNoTracking().OrderByDescending(p => p.Start).ThenByDescending(p => p.Id).ToArrayAsync(ct));
}

// Read-only SQL projection types; not new database tables or tracked entities.
public sealed class AccountBalanceRow
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Category { get; set; } = "";
    public bool Active { get; set; }
    public decimal Debit { get; set; }
    public decimal Credit { get; set; }
}

public sealed class JournalSummaryRow
{
    public int Id { get; set; }
    public DateOnly Date { get; set; }
    public string Description { get; set; } = "";
    public string Source { get; set; } = "";
    public string CreatedBy { get; set; } = "";
    public decimal Debit { get; set; }
    public decimal Credit { get; set; }
}

public sealed class JournalDetailRow
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public decimal Debit { get; set; }
    public decimal Credit { get; set; }
}
