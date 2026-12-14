using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MiniERP.Security;
using Npgsql;
using Xunit;
using static MiniERP.Api.Tests.RoleFixture;

namespace MiniERP.Api.Tests;

[Collection("Roles")]
public sealed class ManualAccountingTests(RoleFixture fixture)
{
    [IntegrationFact]
    public async Task Manual_capital_and_expenses_post_once_and_reverse_without_editing_history()
    {
        const string date = "2098-06-10";
        var requestId = Guid.NewGuid();
        var entry = new { requestId, date, description = "Capital test", lines = new[] {
            new { code = "1010", debit = 200m, credit = 0m }, new { code = "3000", debit = 0m, credit = 200m } } };
        var before = await fixture.Admin.GetFromJsonAsync<JsonElement>("/api/accounting/trial-balance");
        using var posted = await Send(fixture.Admin, HttpMethod.Post, "/api/accounting/manual", entry);
        Assert.Equal(HttpStatusCode.Created, posted.StatusCode);
        var id = (await posted.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
        using var repeated = await Send(fixture.Admin, HttpMethod.Post, "/api/accounting/manual", entry);
        Assert.Equal(HttpStatusCode.OK, repeated.StatusCode);
        Assert.Equal(id, (await repeated.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32());
        using var expense = await Send(fixture.Admin, HttpMethod.Post, "/api/accounting/manual", new {
            requestId = Guid.NewGuid(), date, description = "Rent test", lines = new[] {
                new { code = "5100", debit = 25m, credit = 0m }, new { code = "1010", debit = 0m, credit = 25m } } });
        Assert.Equal(HttpStatusCode.Created, expense.StatusCode);
        var after = await fixture.Admin.GetFromJsonAsync<JsonElement>("/api/accounting/trial-balance");
        Assert.Equal(225m, after.GetProperty("totalDebit").GetDecimal() - before.GetProperty("totalDebit").GetDecimal());
        Assert.True(after.GetProperty("balanced").GetBoolean());
        using var reverse = await Send(fixture.Admin, HttpMethod.Post, $"/api/accounting/manual/{id}/reverse", new { date });
        Assert.Equal(HttpStatusCode.Created, reverse.StatusCode);
        var reversalId = (await reverse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
        using var again = await Send(fixture.Admin, HttpMethod.Post, $"/api/accounting/manual/{id}/reverse", new { date });
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        Assert.Equal(reversalId, (await again.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32());
        var lines = await fixture.Admin.GetFromJsonAsync<JsonElement>($"/api/accounting/journals/{id}");
        Assert.Contains(lines.EnumerateArray(), l => l.GetProperty("code").GetString() == "1010" && l.GetProperty("debit").GetDecimal() == 200m);
        var reversed = await fixture.Admin.GetFromJsonAsync<JsonElement>($"/api/accounting/journals/{reversalId}");
        Assert.Contains(reversed.EnumerateArray(), l => l.GetProperty("code").GetString() == "1010" && l.GetProperty("credit").GetDecimal() == 200m);
    }

    [IntegrationFact]
    public async Task Manual_posting_rejects_unbalanced_control_accounts_and_unauthorized_roles()
    {
        object Entry(string creditCode, decimal credit) => new { requestId = Guid.NewGuid(), date = "2098-07-10", description = "Invalid test", lines = new[] {
            new { code = "1010", debit = 50m, credit = 0m }, new { code = creditCode, debit = 0m, credit } } };
        var before = await fixture.Admin.GetFromJsonAsync<JsonElement>("/api/accounting/trial-balance");
        using var unbalanced = await Send(fixture.Admin, HttpMethod.Post, "/api/accounting/manual", Entry("3000", 49m));
        using var control = await Send(fixture.Admin, HttpMethod.Post, "/api/accounting/manual", Entry("1100", 50m));
        Assert.Equal(HttpStatusCode.BadRequest, unbalanced.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, control.StatusCode);
        var sales = await fixture.NewUser(AppRoles.Salesperson);
        using var client = await fixture.Login(sales.UserName);
        using var denied = await Send(client, HttpMethod.Post, "/api/accounting/manual", Entry("3000", 50m));
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        await using (var db = new NpgsqlConnection(fixture.Connection))
        {
            await db.OpenAsync();
            await using var closed = new NpgsqlCommand("""
                INSERT INTO erp.periods ("Start", "End", "Closed") VALUES ('2098-07-01', '2098-07-31', true)
                """, db);
            await closed.ExecuteNonQueryAsync();
        }
        using var closedPeriod = await Send(fixture.Admin, HttpMethod.Post, "/api/accounting/manual", Entry("3000", 50m));
        Assert.Equal(HttpStatusCode.Conflict, closedPeriod.StatusCode);
        var after = await fixture.Admin.GetFromJsonAsync<JsonElement>("/api/accounting/trial-balance");
        Assert.Equal(before.GetProperty("totalDebit").GetDecimal(), after.GetProperty("totalDebit").GetDecimal());
        Assert.Equal(before.GetProperty("totalCredit").GetDecimal(), after.GetProperty("totalCredit").GetDecimal());
    }
}
