using System.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MiniERP.Data;
using MiniERP.Models;
using MiniERP.Security;
using Npgsql;

namespace MiniERP.Controllers;

public sealed record NewPeriod(DateOnly Start, DateOnly End);
public sealed record PeriodState(bool? Closed);

[ApiController]
[Route("api/accounting/periods")]
[Authorize(Roles = AppRoles.Administrator + "," + AppRoles.Accountant)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AccountingManagementController(AppDbContext db) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Create(NewPeriod input, CancellationToken ct)
    {
        if (input.Start == DateOnly.MinValue || input.End == DateOnly.MinValue || input.End < input.Start || input.End == DateOnly.MaxValue)
            return Problem(statusCode: 400, detail: "Kontrolloni datat e periudhës.");
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
            // Conflicts with the SHARE lock acquired before any posting snapshot.
            await db.Database.ExecuteSqlRawAsync("LOCK TABLE erp.periods IN SHARE ROW EXCLUSIVE MODE", ct);
            var existing = await db.Periods.SingleOrDefaultAsync(p => p.Start == input.Start && p.End == input.End, ct);
            if (existing is not null) return Ok(existing);
            if (await db.Periods.AnyAsync(p => p.Start <= input.End && p.End >= input.Start, ct))
                return Problem(statusCode: 409, detail: "Periudha mbivendoset me një periudhë ekzistuese.");
            var period = new AccountingPeriod { Start = input.Start, End = input.End, Closed = false };
            db.Periods.Add(period);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return StatusCode(201, period);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.ExclusionViolation })
        { return Problem(statusCode: 409, detail: "Periudha mbivendoset me një periudhë ekzistuese."); }
    }

    [HttpPut("{id:int}/state")]
    public async Task<IActionResult> ChangeState(int id, PeriodState input, CancellationToken ct)
    {
        if (input.Closed is null) return Problem(statusCode: 400, detail: "Zgjidhni statusin e periudhës.");
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        await db.Database.ExecuteSqlRawAsync("LOCK TABLE erp.periods IN SHARE ROW EXCLUSIVE MODE", ct);
        var period = await db.Periods.SingleOrDefaultAsync(p => p.Id == id, ct);
        if (period is null) return NotFound();
        period.Closed = input.Closed.Value;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Ok(period);
    }
}

[ApiController]
[Route("api/accounting/ledger")]
[Authorize(Roles = AppRoles.Administrator + "," + AppRoles.Accountant)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class LedgerController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get([FromQuery] string? code, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(code) || code.Length > 50 || from is null || to is null || from.Value > to.Value || to.Value == DateOnly.MaxValue)
            return Problem(statusCode: 400, detail: "Zgjidhni llogarinë dhe intervalin e vlefshëm të datave.");
        var start = from.Value;
        var end = to.Value;
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var account = await db.Database.SqlQuery<LedgerAccount>($"""
            SELECT "Id", "Code", "Name", "Category" FROM erp.accounts WHERE "Code" = {code}
            """).SingleOrDefaultAsync(ct);
        if (account is null) return NotFound();
        var opening = await db.Database.SqlQuery<decimal>($"""
            SELECT COALESCE(SUM(l."Debit" - l."Credit"), 0) AS "Value"
            FROM erp.journal_lines l JOIN erp.journals j ON j."Id" = l."JournalEntryId"
            WHERE l."AccountId" = {account.Id} AND j."Sealed" AND j."Date" < {start}
            """).SingleAsync(ct);
        var rows = await db.Database.SqlQuery<LedgerMovement>($"""
            SELECT l."Id", j."Id" AS "JournalId", j."Date", j."Description", j."Source", l."Debit", l."Credit"
            FROM erp.journal_lines l JOIN erp.journals j ON j."Id" = l."JournalEntryId"
            WHERE l."AccountId" = {account.Id} AND j."Sealed" AND j."Date" >= {start} AND j."Date" <= {end}
            """).OrderBy(l => l.Date).ThenBy(l => l.JournalId).ThenBy(l => l.Id).Take(5001).ToArrayAsync(ct);
        if (rows.Length > 5000) return Problem(statusCode: 400, detail: "Mbi 5000 lëvizje. Zgjidhni një interval më të shkurtër.");
        var balance = opening;
        var entries = rows.Select(l => new { l.Id, l.JournalId, l.Date, l.Description, l.Source, l.Debit, l.Credit,
            balance = balance += l.Debit - l.Credit }).ToArray();
        await tx.CommitAsync(ct);
        return Ok(new { account, from = start, to = end, openingBalance = opening, entries,
            totalDebit = rows.Sum(l => l.Debit), totalCredit = rows.Sum(l => l.Credit), closingBalance = balance });
    }
}

public sealed class LedgerAccount
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Category { get; set; } = "";
}
public sealed class LedgerMovement
{
    public int Id { get; set; }
    public int JournalId { get; set; }
    public DateOnly Date { get; set; }
    public string Description { get; set; } = "";
    public string Source { get; set; } = "";
    public decimal Debit { get; set; }
    public decimal Credit { get; set; }
}
