using System.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MiniERP.Data;
using MiniERP.Security;
using Npgsql;

namespace MiniERP.Controllers;

public sealed record ManualLine(string? Code, decimal Debit, decimal Credit);
public sealed record ManualEntry(Guid RequestId, DateOnly Date, string? Description, ManualLine?[]? Lines);
public sealed record ManualReversal(DateOnly Date);

[ApiController]
[Route("api/accounting/manual")]
[Authorize(Roles = AppRoles.Administrator + "," + AppRoles.Accountant)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[RequestSizeLimit(16384)]
public sealed class ManualAccountingController(AppDbContext db) : ControllerBase
{
    // Control accounts must be posted only by their respective business workflows.
    private static readonly HashSet<string> Allowed = ["1000", "1010", "3000", "5100", "5200", "5300"];

    [HttpPost]
    public async Task<IActionResult> Post(ManualEntry input, CancellationToken ct)
    {
        if (input.RequestId == Guid.Empty || input.Date == DateOnly.MinValue ||
            string.IsNullOrWhiteSpace(input.Description) || input.Description.Length > 200 ||
            input.Lines is not { Length: >= 2 and <= 6 } ||
            input.Lines.Any(l => l is null || l.Code is null || !Allowed.Contains(l.Code) ||
                !ValidMoney(l.Debit) || !ValidMoney(l.Credit) || (l.Debit > 0) == (l.Credit > 0)))
            return Problem(statusCode: 400, detail: "Kontrolloni datën, përshkrimin, llogaritë dhe shumat (dy shifra dhjetore). Lejohen vetëm llogaritë e arkës, bankës, kapitalit dhe shpenzimeve operative.");
        var lines = input.Lines.Select(l => l!).ToArray();
        if (lines.Select(l => l.Code).Distinct().Count() != lines.Length || lines.Sum(l => l.Debit) != lines.Sum(l => l.Credit))
            return Problem(statusCode: 400, detail: "Çdo llogari duhet të paraqitet vetëm një herë. Debiti dhe krediti duhet të jenë të barabartë.");
        var source = $"manual:{input.RequestId:N}";
        var description = input.Description.Trim();
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            await db.Database.ExecuteSqlRawAsync("LOCK TABLE erp.periods IN SHARE MODE", ct);
            var existing = await FindBySource(source, ct);
            if (existing is not null)
            {
                var previous = await Lines(existing.Id, ct);
                var same = existing.Date == input.Date && existing.Description == description &&
                    previous.Length == lines.Length && lines.All(l => previous.Any(p => p.Code == l.Code && p.Debit == l.Debit && p.Credit == l.Credit));
                return same ? Ok(new { id = existing.Id }) : Problem(statusCode: 409, detail: "Kërkesa është përdorur me të dhëna të tjera.");
            }
            if (await Closed(input.Date, ct)) return Problem(statusCode: 409, detail: "Periudha kontabël është e mbyllur.");
            var id = await CreateHeader(input.Date, description, source, ct);
            foreach (var l in lines)
            {
                var inserted = await db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO erp.journal_lines ("JournalEntryId", "AccountId", "Debit", "Credit")
                    SELECT {id}, "Id", {l.Debit}, {l.Credit} FROM erp.accounts
                    WHERE "Code" = {l.Code} AND "Active"
                    """, ct);
                if (inserted != 1) return Problem(statusCode: 409, detail: "Llogaria nuk ekziston ose është joaktive.");
            }
            await tx.CommitAsync(ct);
            return StatusCode(201, new { id });
        }
        catch (PostgresException ex) when (Concurrent(ex))
        { return Problem(statusCode: 409, detail: "Regjistrimet ndryshuan njëkohësisht. Provoni të njëjtën kërkesë."); }
    }

    [HttpPost("{id:int}/reverse")]
    public async Task<IActionResult> Reverse(int id, ManualReversal input, CancellationToken ct)
    {
        if (input.Date == DateOnly.MinValue) return Problem(statusCode: 400, detail: "Zgjidhni datën e kundërregjistrimit.");
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            await db.Database.ExecuteSqlRawAsync("LOCK TABLE erp.periods IN SHARE MODE", ct);
            var original = await db.Database.SqlQuery<ManualHeader>($"""
                SELECT "Id", "Date", "Description", "Source" FROM erp.journals WHERE "Id" = {id} AND "Sealed"
                """).SingleOrDefaultAsync(ct);
            if (original is null) return NotFound();
            if (!original.Source.StartsWith("manual:", StringComparison.Ordinal) || !Guid.TryParseExact(original.Source[7..], "N", out _))
                return Problem(statusCode: 409, detail: "Lejohen vetëm kundërregjistrimet e ditarit manual. Përdorni modulin burimor për dokumentet dhe pagesat.");
            var source = $"manual-reversal:{id}";
            var existing = await FindBySource(source, ct);
            if (existing is not null)
                return existing.Date == input.Date ? Ok(new { id = existing.Id }) : Problem(statusCode: 409, detail: "Regjistrimi është kundërregjistruar më parë.");
            if (input.Date < original.Date) return Problem(statusCode: 400, detail: "Data nuk mund të jetë para regjistrimit origjinal.");
            if (await Closed(input.Date, ct)) return Problem(statusCode: 409, detail: "Periudha kontabël është e mbyllur.");
            var reversalId = await CreateHeader(input.Date, $"Kundërregjistrim i ditarit #{id}", source, ct);
            var inserted = await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO erp.journal_lines ("JournalEntryId", "AccountId", "Debit", "Credit")
                SELECT {reversalId}, "AccountId", "Credit", "Debit" FROM erp.journal_lines WHERE "JournalEntryId" = {id}
                """, ct);
            if (inserted < 2) return Problem(statusCode: 409, detail: "Ditari origjinal nuk ka rreshta të vlefshëm.");
            await tx.CommitAsync(ct);
            return StatusCode(201, new { id = reversalId });
        }
        catch (PostgresException ex) when (Concurrent(ex))
        { return Problem(statusCode: 409, detail: "Regjistrimet ndryshuan njëkohësisht. Provoni përsëri."); }
    }

    private static bool ValidMoney(decimal value) => value >= 0 && value <= 99_999_999_999_999.99m && decimal.Round(value, 2) == value;
    private static bool Concurrent(PostgresException ex) => ex.SqlState is PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.DeadlockDetected or PostgresErrorCodes.UniqueViolation;
    private Task<bool> Closed(DateOnly date, CancellationToken ct) => db.Periods.AsNoTracking().AnyAsync(p => p.Closed && p.Start <= date && p.End >= date, ct);
    private Task<ManualHeader?> FindBySource(string source, CancellationToken ct) => db.Database.SqlQuery<ManualHeader>($"""
        SELECT "Id", "Date", "Description", "Source" FROM erp.journals WHERE "Source" = {source} AND "Sealed"
        """).SingleOrDefaultAsync(ct);
    private Task<JournalDetailRow[]> Lines(int id, CancellationToken ct) => db.Database.SqlQuery<JournalDetailRow>($"""
        SELECT l."Id", a."Code", a."Name", l."Debit", l."Credit" FROM erp.journal_lines l
        JOIN erp.accounts a ON a."Id" = l."AccountId" WHERE l."JournalEntryId" = {id}
        """).ToArrayAsync(ct);
    private async Task<int> CreateHeader(DateOnly date, string description, string source, CancellationToken ct)
    {
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO erp.journals ("Date", "Description", "Source", "CreatedBy", "CreatedAt")
            VALUES ({date}, {description}, {source}, {User.Identity!.Name!}, {DateTime.UtcNow})
            """, ct);
        return await db.Database.SqlQuery<int>($"""SELECT "Id" AS "Value" FROM erp.journals WHERE "Source" = {source}""").SingleAsync(ct);
    }
}

public sealed class ManualHeader
{
    public int Id { get; set; }
    public DateOnly Date { get; set; }
    public string Description { get; set; } = "";
    public string Source { get; set; } = "";
}
