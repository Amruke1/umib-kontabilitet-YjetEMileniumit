using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MiniERP.Security;
using Xunit;
using static MiniERP.Api.Tests.RoleFixture;

namespace MiniERP.Api.Tests;

[Collection("Roles")]
public sealed class FinancialReportsTests(RoleFixture fixture)
{
    private async Task<JsonElement> Post(string path, object input)
    {
        using var response = await Send(fixture.Admin, HttpMethod.Post, path, input);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }
    private async Task Act(int id, string action)
    {
        using var response = await Send(fixture.Admin, HttpMethod.Post, $"/api/documents/{id}/actions/{action}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
    private Task<JsonElement> Reports(string from, string to) => fixture.Admin.GetFromJsonAsync<JsonElement>($"/api/accounting/reports?from={from}&to={to}");
    private static decimal Amount(JsonElement report, string section, string property) => report.GetProperty(section).GetProperty(property).GetDecimal();
    private static int Id(JsonElement element) => element.GetProperty("id").GetInt32();
    private Task<JsonElement> Manual(string date, string debit, string credit, decimal amount) => Post("/api/accounting/manual", new {
        requestId = Guid.NewGuid(), date, description = "Financial report test", lines = new[] {
            new { code = debit, debit = amount, credit = 0m }, new { code = credit, debit = 0m, credit = amount } } });

    [IntegrationFact]
    public async Task Reports_match_posted_sales_payments_capital_and_historical_reversal()
    {
        const string date = "2093-06-10";
        const string path = "/api/documents";
        var product = Id(await Post("/api/products", new { name = "Report product", sku = $"report-{Guid.NewGuid():N}", salePrice = 150m }));
        var supplier = Id(await Post("/api/suppliers", new { name = "Report supplier" }));
        var customer = Id(await Post("/api/customers", new { name = "Report customer" }));
        var purchase = Id(await Post(path, new { kind = "purchase", partyId = supplier, date, dueDate = date, reference = "Report purchase", requestId = Guid.NewGuid(), lines = new[] { new { productId = product, quantity = 1m, unitPrice = 100m } } }));
        await Act(purchase, "confirm"); await Act(purchase, "post");
        var sale = Id(await Post(path, new { kind = "sale", partyId = customer, date, dueDate = date, reference = "Report sale", requestId = Guid.NewGuid(), lines = new[] { new { productId = product, quantity = 1m, unitPrice = (decimal?)null } } }));
        await Act(sale, "reserve"); await Act(sale, "confirm"); await Act(sale, "post");
        var receipt = Id(await Post("/api/payments", new { requestId = Guid.NewGuid(), documentId = sale, date, amount = 40m, method = "bank", reference = "Report receipt" }));
        await Post("/api/payments", new { requestId = Guid.NewGuid(), documentId = purchase, date, amount = 30m, method = "bank", reference = "Report payment" });
        await Manual(date, "1010", "3000", 200m);
        await Manual(date, "5100", "1010", 25m);
        await Manual(date, "1000", "1010", 5m); // internal transfer, not a cash flow
        using var reversed = await Send(fixture.Admin, HttpMethod.Post, $"/api/payments/{receipt}/reverse", new { date = "2093-06-11" });
        Assert.Equal(HttpStatusCode.OK, reversed.StatusCode);
        var report = await Reports(date, date);
        Assert.Equal(150m, Amount(report, "income", "revenue"));
        Assert.Equal(100m, Amount(report, "income", "cost"));
        Assert.Equal(50m, Amount(report, "income", "gross"));
        Assert.Equal(25m, Amount(report, "income", "profit"));
        Assert.Equal(33.33m, Amount(report, "income", "grossMargin"));
        Assert.Equal(16.67m, Amount(report, "income", "profitMargin"));
        Assert.Equal(-15m, Amount(report, "cashFlow", "operating"));
        Assert.Equal(200m, Amount(report, "cashFlow", "financing"));
        Assert.Equal(185m, Amount(report, "cashFlow", "net"));
        Assert.Equal(0m, Amount(report, "cashFlow", "difference"));
        Assert.Equal(0m, Amount(report, "balanceSheet", "difference"));
        Assert.Equal(0m, Amount(report, "receivables", "difference"));
        Assert.Equal(0m, Amount(report, "payables", "difference"));
        decimal DocumentBalance(JsonElement r, string section, int id) => r.GetProperty(section).GetProperty("documents").EnumerateArray().Single(d => Id(d) == id).GetProperty("balance").GetDecimal();
        Assert.Equal(110m, DocumentBalance(report, "receivables", sale));
        Assert.Equal(70m, DocumentBalance(report, "payables", purchase));
        var after = await Reports("2093-06-11", "2093-06-11");
        Assert.Equal(150m, DocumentBalance(after, "receivables", sale));
        Assert.Equal(-40m, Amount(after, "cashFlow", "operating"));
        Assert.Equal(0m, Amount(after, "income", "revenue"));
        Assert.Equal(JsonValueKind.Null, after.GetProperty("income").GetProperty("profitMargin").ValueKind);
        Assert.Equal(Amount(report, "cashFlow", "closingCash"), Amount(after, "cashFlow", "openingCash"));
        Assert.Equal(0m, Amount(after, "receivables", "difference"));
    }

    [IntegrationFact]
    public async Task Mixed_cash_journal_is_flagged_and_reconciles()
    {
        const string date = "2094-06-10";
        await Post("/api/accounting/manual", new { requestId = Guid.NewGuid(), date, description = "Mixed report entry", lines = new[] {
            new { code = "1010", debit = 70m, credit = 0m }, new { code = "5100", debit = 30m, credit = 0m }, new { code = "3000", debit = 0m, credit = 100m } } });
        var report = await Reports(date, date);
        Assert.Equal(70m, Amount(report, "cashFlow", "unclassified"));
        Assert.Equal(1, report.GetProperty("cashFlow").GetProperty("unclassifiedCount").GetInt32());
        Assert.Equal(0m, Amount(report, "cashFlow", "difference"));
        Assert.Equal(-30m, Amount(report, "income", "profit"));
        Assert.Equal(0m, Amount(report, "balanceSheet", "difference"));
    }

    [IntegrationFact]
    public async Task Reports_validate_dates_and_finance_role()
    {
        const string path = "/api/accounting/reports?from=2093-06-01&to=2093-06-30";
        using var anonymous = fixture.Factory.NewClient();
        var sales = await fixture.NewUser(AppRoles.Salesperson);
        using var seller = await fixture.Login(sales.UserName);
        var accountant = await fixture.NewUser(AppRoles.Accountant);
        using var finance = await fixture.Login(accountant.UserName);
        using var noLogin = await anonymous.GetAsync(path);
        using var denied = await seller.GetAsync(path);
        using var allowed = await finance.GetAsync(path);
        using var invalid = await fixture.Admin.GetAsync("/api/accounting/reports?from=2093-06-30&to=2093-06-01");
        Assert.Equal(HttpStatusCode.Unauthorized, noLogin.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    }
}
