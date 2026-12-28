using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MiniERP.Security;
using Npgsql;
using Xunit;

namespace MiniERP.Api.Tests;

[Collection("Roles")]
public sealed class AccountingTests(RoleFixture fixture)
{
    [IntegrationFact]
    public async Task Posted_journal_is_visible_and_trial_balance_matches_database_with_cutoff()
    {
        const string date = "2099-12-14";
        var source = $"accounting-read-test:{Guid.NewGuid():N}";
        int id;
        await using (var db = new NpgsqlConnection(fixture.Connection))
        {
            await db.OpenAsync();
            await using var tx = await db.BeginTransactionAsync();
            await using var journal = new NpgsqlCommand("""
                INSERT INTO erp.journals ("Date", "Description", "Source", "CreatedBy", "CreatedAt")
                VALUES ('2099-12-14', 'Test expense', @source, 'test', now()) RETURNING "Id"
                """, db, tx);
            journal.Parameters.AddWithValue("source", source);
            id = (int)(await journal.ExecuteScalarAsync())!;
            await using var lines = new NpgsqlCommand("""
                INSERT INTO erp.journal_lines ("JournalEntryId", "AccountId", "Debit", "Credit")
                SELECT @id, "Id", CASE WHEN "Code" = '5100' THEN 25 ELSE 0 END,
                    CASE WHEN "Code" = '1010' THEN 25 ELSE 0 END
                FROM erp.accounts WHERE "Code" IN ('5100','1010')
                """, db, tx);
            lines.Parameters.AddWithValue("id", id);
            Assert.Equal(2, await lines.ExecuteNonQueryAsync());
            await tx.CommitAsync();
        }
        var before = await fixture.Admin.GetFromJsonAsync<JsonElement>("/api/accounting/trial-balance?asOf=2099-12-13");
        var after = await fixture.Admin.GetFromJsonAsync<JsonElement>($"/api/accounting/trial-balance?asOf={date}");
        Assert.True(after.GetProperty("balanced").GetBoolean());
        Assert.Equal(25m, after.GetProperty("totalDebit").GetDecimal() - before.GetProperty("totalDebit").GetDecimal());
        Assert.Equal(25m, after.GetProperty("totalCredit").GetDecimal() - before.GetProperty("totalCredit").GetDecimal());
        Assert.Equal(after.GetProperty("totalClosingDebit").GetDecimal(), after.GetProperty("totalClosingCredit").GetDecimal());
        Assert.Equal(15, after.GetProperty("accounts").GetArrayLength());
        Assert.Contains(after.GetProperty("accounts").EnumerateArray(), a => a.GetProperty("code").GetString() == "5400" && a.GetProperty("category").GetString() == "expense");
        static decimal Amount(JsonElement report, string code, string property) => report.GetProperty("accounts").EnumerateArray()
            .Single(a => a.GetProperty("code").GetString() == code).GetProperty(property).GetDecimal();
        Assert.Equal(25m, Amount(after, "5100", "debit") - Amount(before, "5100", "debit"));
        Assert.Equal(25m, Amount(after, "1010", "credit") - Amount(before, "1010", "credit"));
        var page = await fixture.Admin.GetFromJsonAsync<JsonElement>($"/api/accounting/journals?from={date}&to={date}");
        var entry = Assert.Single(page.GetProperty("entries").EnumerateArray());
        Assert.Equal(id, entry.GetProperty("id").GetInt32());
        Assert.Equal(source, entry.GetProperty("source").GetString());
        Assert.Equal(25m, entry.GetProperty("debit").GetDecimal());
        Assert.Equal(25m, entry.GetProperty("credit").GetDecimal());
        var older = await fixture.Admin.GetFromJsonAsync<JsonElement>($"/api/accounting/journals?from={date}&beforeId={id}");
        Assert.Empty(older.GetProperty("entries").EnumerateArray());
        var detail = await fixture.Admin.GetFromJsonAsync<JsonElement>($"/api/accounting/journals/{id}");
        Assert.Equal(2, detail.GetArrayLength());
        Assert.Contains(detail.EnumerateArray(), l => l.GetProperty("code").GetString() == "5100" && l.GetProperty("debit").GetDecimal() == 25m);
        Assert.Contains(detail.EnumerateArray(), l => l.GetProperty("code").GetString() == "1010" && l.GetProperty("credit").GetDecimal() == 25m);
        using var invalid = await fixture.Admin.GetAsync("/api/accounting/journals?from=2099-12-14&to=2099-12-13");
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    }

    [IntegrationFact]
    public async Task Accounting_reads_are_restricted_to_administrators_and_accountants()
    {
        using var anonymous = fixture.Factory.NewClient();
        var accountant = await fixture.NewUser(AppRoles.Accountant);
        var warehouse = await fixture.NewUser(AppRoles.Warehouse);
        var salesperson = await fixture.NewUser(AppRoles.Salesperson);
        using var finance = await fixture.Login(accountant.UserName);
        using var stock = await fixture.Login(warehouse.UserName);
        using var sales = await fixture.Login(salesperson.UserName);
        foreach (var path in new[] { "/api/accounting/trial-balance", "/api/accounting/journals", "/api/accounting/journals/2147483647", "/api/accounting/periods" })
        {
            using var noLogin = await anonymous.GetAsync(path);
            using var noStock = await stock.GetAsync(path);
            using var noSales = await sales.GetAsync(path);
            using var allowed = await finance.GetAsync(path);
            Assert.Equal(HttpStatusCode.Unauthorized, noLogin.StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, noStock.StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, noSales.StatusCode);
            Assert.Equal(path.EndsWith("2147483647") ? HttpStatusCode.NotFound : HttpStatusCode.OK, allowed.StatusCode);
        }
    }
}
