using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MiniERP.Security;
using Npgsql;
using Xunit;
using static MiniERP.Api.Tests.RoleFixture;

namespace MiniERP.Api.Tests;

[Collection("Roles")]
public sealed class AccountingManagementTests(RoleFixture fixture)
{
    private static object Capital(string date, decimal amount, string description) => new
    {
        requestId = Guid.NewGuid(), date, description,
        lines = new[] { new { code = "1010", debit = amount, credit = 0m }, new { code = "3000", debit = 0m, credit = amount } }
    };

    [IntegrationFact]
    public async Task Period_creation_overlap_closure_reopening_and_permissions()
    {
        const string path = "/api/accounting/periods";
        var input = new { start = "2096-04-01", end = "2096-04-30" };
        var accountant = await fixture.NewUser(AppRoles.Accountant);
        using var finance = await fixture.Login(accountant.UserName);
        var sales = await fixture.NewUser(AppRoles.Salesperson);
        using var seller = await fixture.Login(sales.UserName);
        using var denied = await Send(seller, HttpMethod.Post, path, input);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        using var invalid = await Send(finance, HttpMethod.Post, path, new { start = "2096-05-01", end = "2096-04-01" });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        using var created = await Send(finance, HttpMethod.Post, path, input);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
        using var repeated = await Send(finance, HttpMethod.Post, path, input);
        Assert.Equal(HttpStatusCode.OK, repeated.StatusCode);
        Assert.Equal(id, (await repeated.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32());
        using var overlap = await Send(finance, HttpMethod.Post, path, new { start = "2096-04-30", end = "2096-05-31" });
        Assert.Equal(HttpStatusCode.Conflict, overlap.StatusCode);
        using var deniedClose = await Send(seller, HttpMethod.Put, $"{path}/{id}/state", new { closed = true });
        Assert.Equal(HttpStatusCode.Forbidden, deniedClose.StatusCode);
        using var close = await Send(finance, HttpMethod.Put, $"{path}/{id}/state", new { closed = true });
        Assert.Equal(HttpStatusCode.OK, close.StatusCode);
        Assert.True((await close.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("closed").GetBoolean());
        var entry = Capital("2096-04-30", 20m, "Closed period test");
        using var blocked = await Send(finance, HttpMethod.Post, "/api/accounting/manual", entry);
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        using var reopen = await Send(finance, HttpMethod.Put, $"{path}/{id}/state", new { closed = false });
        Assert.Equal(HttpStatusCode.OK, reopen.StatusCode);
        using var posted = await Send(finance, HttpMethod.Post, "/api/accounting/manual", entry);
        Assert.Equal(HttpStatusCode.Created, posted.StatusCode);
        var journalId = (await posted.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
        using var closeAgain = await Send(finance, HttpMethod.Put, $"{path}/{id}/state", new { closed = true });
        Assert.Equal(HttpStatusCode.OK, closeAgain.StatusCode);
        using var blockedReversal = await Send(finance, HttpMethod.Post, $"/api/accounting/manual/{journalId}/reverse", new { date = "2096-04-30" });
        Assert.Equal(HttpStatusCode.Conflict, blockedReversal.StatusCode);
        using var allowedReversal = await Send(finance, HttpMethod.Post, $"/api/accounting/manual/{journalId}/reverse", new { date = "2096-05-01" });
        Assert.Equal(HttpStatusCode.Created, allowedReversal.StatusCode);
    }

    [IntegrationFact]
    public async Task Ledger_opening_running_and_closing_balances_match_trial_balance()
    {
        const string path = "/api/accounting/ledger?code=1010&from=2097-02-01&to=2097-02-28";
        using var openingEntry = await Send(fixture.Admin, HttpMethod.Post, "/api/accounting/manual", Capital("2097-01-31", 80m, "Ledger opening"));
        Assert.Equal(HttpStatusCode.Created, openingEntry.StatusCode);
        using var debit = await Send(fixture.Admin, HttpMethod.Post, "/api/accounting/manual", Capital("2097-02-01", 30m, "Ledger debit"));
        Assert.Equal(HttpStatusCode.Created, debit.StatusCode);
        using var credit = await Send(fixture.Admin, HttpMethod.Post, "/api/accounting/manual", new {
            requestId = Guid.NewGuid(), date = "2097-02-28", description = "Ledger credit", lines = new[] {
                new { code = "5100", debit = 12m, credit = 0m }, new { code = "1010", debit = 0m, credit = 12m } } });
        Assert.Equal(HttpStatusCode.Created, credit.StatusCode);
        using var outside = await Send(fixture.Admin, HttpMethod.Post, "/api/accounting/manual", Capital("2097-03-01", 90m, "Outside cutoff"));
        Assert.Equal(HttpStatusCode.Created, outside.StatusCode);
        var result = await fixture.Admin.GetFromJsonAsync<JsonElement>(path);
        var trialOpening = await fixture.Admin.GetFromJsonAsync<JsonElement>("/api/accounting/trial-balance?asOf=2097-01-31");
        var trialClosing = await fixture.Admin.GetFromJsonAsync<JsonElement>("/api/accounting/trial-balance?asOf=2097-02-28");
        decimal Bank(JsonElement trial) {
            var bank = trial.GetProperty("accounts").EnumerateArray().Single(a => a.GetProperty("code").GetString() == "1010");
            return bank.GetProperty("debit").GetDecimal() - bank.GetProperty("credit").GetDecimal();
        }
        var opening = Bank(trialOpening);
        Assert.Equal(opening, result.GetProperty("openingBalance").GetDecimal());
        Assert.Equal(30m, result.GetProperty("totalDebit").GetDecimal());
        Assert.Equal(12m, result.GetProperty("totalCredit").GetDecimal());
        var entries = result.GetProperty("entries").EnumerateArray().ToArray();
        Assert.Equal(2, entries.Length);
        Assert.Equal(opening + 30m, entries[0].GetProperty("balance").GetDecimal());
        Assert.Equal(opening + 18m, entries[1].GetProperty("balance").GetDecimal());
        Assert.Equal(Bank(trialClosing), result.GetProperty("closingBalance").GetDecimal());
        using var anonymous = fixture.Factory.NewClient();
        using var denied = await anonymous.GetAsync(path);
        Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
        using var invalid = await fixture.Admin.GetAsync("/api/accounting/ledger?code=1010&from=2097-02-28&to=2097-02-01");
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        using var missing = await fixture.Admin.GetAsync("/api/accounting/ledger?code=UNKNOWN&from=2097-02-01&to=2097-02-28");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [IntegrationFact]
    public async Task Posting_waits_for_period_closure_and_rechecks_closed_status()
    {
        using var created = await Send(fixture.Admin, HttpMethod.Post, "/api/accounting/periods", new { start = "2095-10-01", end = "2095-10-31" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
        await using var writer = new NpgsqlConnection(fixture.Connection);
        await writer.OpenAsync();
        await using var tx = await writer.BeginTransactionAsync();
        await using (var close = new NpgsqlCommand("LOCK TABLE erp.periods IN SHARE ROW EXCLUSIVE MODE; UPDATE erp.periods SET \"Closed\" = true WHERE \"Id\" = @id", writer, tx))
        {
            close.Parameters.AddWithValue("id", id);
            await close.ExecuteNonQueryAsync();
        }
        var pending = Send(fixture.Admin, HttpMethod.Post, "/api/accounting/manual", Capital("2095-10-15", 3m, "Concurrent close"));
        var waited = false;
        await using var observer = new NpgsqlConnection(fixture.Connection);
        await observer.OpenAsync();
        try
        {
            for (var i = 0; i < 100; i++)
            {
                await using var check = new NpgsqlCommand("SELECT EXISTS (SELECT 1 FROM pg_locks WHERE relation = 'erp.periods'::regclass AND mode = 'ShareLock' AND NOT granted)", observer);
                if ((bool)(await check.ExecuteScalarAsync())!) { waited = true; break; }
                if (pending.IsCompleted) break;
                await Task.Delay(50);
            }
        }
        finally { await tx.CommitAsync(); }
        using var posted = await pending;
        Assert.True(waited, "Posting must wait for the period writer lock.");
        Assert.Equal(HttpStatusCode.Conflict, posted.StatusCode);
        await using var verify = new NpgsqlCommand("SELECT count(*) FROM erp.journals WHERE \"Description\" = 'Concurrent close'", observer);
        Assert.Equal(0L, await verify.ExecuteScalarAsync());
    }
}
