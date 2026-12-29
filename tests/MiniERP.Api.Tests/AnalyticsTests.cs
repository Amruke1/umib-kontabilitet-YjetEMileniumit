using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MiniERP.Controllers;
using MiniERP.Security;
using MiniERP.Services;
using Npgsql;
using Xunit;
using static MiniERP.Api.Tests.RoleFixture;

namespace MiniERP.Api.Tests;

[Collection("Roles")]
public sealed class AnalyticsTests(RoleFixture fixture)
{
    [IntegrationFact]
    public async Task Analytics_follow_posted_historical_sales_costs_returns_cash_and_rankings()
    {
        using var factory = new RoleFactory(fixture.Connection, fixture.BootstrapToken, true);
        using var owner = factory.NewClient();
        await Signup(owner);
        using (var profile = await Send(owner, HttpMethod.Put, "/api/business", new { name = "Analytics QA", vatNumber = "123456" }))
            Assert.Equal(HttpStatusCode.OK, profile.StatusCode);
        var a = await Product(owner, "A", 20m);
        var b = await Product(owner, "B", 100m);
        var supplier = Id(await Post(owner, "/api/suppliers", new { name = "Supplier" }));
        var customer = Id(await Post(owner, "/api/customers", new { name = "Customer" }));
        const string january = "2048-01-10", march = "2048-03-01";
        var purchase = await Document(owner, "purchase", supplier, january, [new(a, 10m, 10m, 18), new(b, 2m, 90m, 18)]);
        await PostDocument(owner, purchase, false);
        var sale = await Document(owner, "sale", customer, january, [new(a, 4m, null, 18), new(b, 1m, null, 18)]);
        await PostDocument(owner, sale, true);
        // Drafts must not affect rankings or invoice count.
        await Document(owner, "sale", customer, january, [new(a, 2m, null, 18)]);
        var payment = Id(await Post(owner, "/api/payments", new { requestId = Guid.NewGuid(), documentId = sale,
            date = "2048-01-11", amount = 100m, method = "bank", reference = "Receipt" }));
        await Manual(owner, january, "1010", "3000", 200m);
        await Manual(owner, "2048-01-20", "5100", "1010", 15m);
        await Post(owner, $"/api/documents/{sale}/returns", new { requestId = Guid.NewGuid(), date = march,
            reference = "Partial return", lines = new[] { new ReturnItem(a, 1m) } }, HttpStatusCode.OK);
        using (var reversed = await Send(owner, HttpMethod.Post, $"/api/payments/{payment}/reverse", new { date = "2048-03-02" }))
            Assert.Equal(HttpStatusCode.OK, reversed.StatusCode);
        using (var edit = await Send(owner, HttpMethod.Put, $"/api/products/{a}", new { name = "Renamed A", sku = "A-NEW", salePrice = 999m }))
            Assert.Equal(HttpStatusCode.OK, edit.StatusCode);
        var laterPurchase = await Document(owner, "purchase", supplier, "2048-04-01", [new(a, 1m, 70m)]);
        await PostDocument(owner, laterPurchase, false);

        var result = await Read(owner, "2048-01-01", "2048-03-31");
        var summary = result.GetProperty("summary");
        Assert.Equal(160m, Amount(summary, "revenue")); // 180 - 20, excluding VAT.
        Assert.Equal(120m, Amount(summary, "cost"));
        Assert.Equal(15m, Amount(summary, "expenses"));
        Assert.Equal(25m, Amount(summary, "profit"));
        Assert.Equal(185m, Amount(summary, "netCash"));
        Assert.Equal(1, summary.GetProperty("invoices").GetInt32());
        var months = result.GetProperty("months").EnumerateArray().ToArray();
        Assert.Equal(new[] { "2048-01-01", "2048-02-01", "2048-03-01" }, months.Select(m => m.GetProperty("month").GetString()).ToArray());
        Assert.Equal(180m, Amount(months[0], "revenue"));
        Assert.Equal(130m, Amount(months[0], "cost"));
        Assert.Equal(35m, Amount(months[0], "profit"));
        Assert.Equal(285m, Amount(months[0], "netCash"));
        Assert.Equal(0m, Amount(months[1], "revenue"));
        Assert.Equal(0m, Amount(months[1], "netCash"));
        Assert.Equal(-20m, Amount(months[2], "revenue"));
        Assert.Equal(-10m, Amount(months[2], "cost"));
        Assert.Equal(-10m, Amount(months[2], "profit"));
        Assert.Equal(-100m, Amount(months[2], "netCash"));
        var rows = result.GetProperty("products").EnumerateArray().ToArray();
        Assert.Equal(new[] { b, a }, rows.Select(p => p.GetProperty("productId").GetInt32()).ToArray());
        var row = rows[1];
        Assert.Equal("Renamed A", row.GetProperty("name").GetString());
        Assert.Equal("A-NEW", row.GetProperty("sku").GetString());
        Assert.Equal(4m, Amount(row, "soldQuantity"));
        Assert.Equal(1m, Amount(row, "returnedQuantity"));
        Assert.Equal(3m, Amount(row, "netQuantity"));
        Assert.Equal(60m, Amount(row, "netRevenue"));
        Assert.Equal(30m, Amount(row, "cost"));
        Assert.Equal(30m, Amount(row, "grossProfit"));
        Assert.Equal(50m, Amount(row, "margin"));
        var totals = result.GetProperty("productTotals");
        Assert.Equal(2, totals.GetProperty("count").GetInt32());
        Assert.Equal(0m, Amount(totals, "revenueDifference"));
        Assert.Equal(0m, Amount(totals, "costDifference"));

        foreach (var sort in new[] { "quantity", "profit" })
        {
            var ranked = await Read(owner, "2048-01-01", "2048-03-31", sort);
            Assert.Equal(a, ranked.GetProperty("products")[0].GetProperty("productId").GetInt32());
        }

        // Earlier reports remain unchanged after later returns, payments and catalogue edits.
        var before = await Read(owner, january, "2048-01-31");
        Assert.Equal(180m, Amount(before.GetProperty("summary"), "revenue"));
        Assert.Equal(130m, Amount(before.GetProperty("summary"), "cost"));
        var marchOnly = await Read(owner, march, "2048-03-31");
        var returned = Assert.Single(marchOnly.GetProperty("products").EnumerateArray());
        Assert.Equal(-1m, Amount(returned, "netQuantity"));
        Assert.Equal(-20m, Amount(returned, "netRevenue"));
        Assert.Equal(JsonValueKind.Null, returned.GetProperty("margin").ValueKind);
        Assert.Equal(JsonValueKind.Null, marchOnly.GetProperty("summary").GetProperty("margin").ValueKind);

        var official = await owner.GetFromJsonAsync<JsonElement>("/api/accounting/reports?from=2048-01-01&to=2048-03-31");
        foreach (var name in new[] { "revenue", "cost", "expenses", "profit" })
            Assert.Equal(Amount(official.GetProperty("income"), name), Amount(summary, name));
        Assert.Equal(Amount(official.GetProperty("cashFlow"), "net"), Amount(summary, "netCash"));
    }

    [IntegrationFact]
    public async Task Analytics_validate_filters_zero_months_and_finance_roles()
    {
        using var factory = new RoleFactory(fixture.Connection, fixture.BootstrapToken, true);
        using var owner = factory.NewClient();
        await Signup(owner);
        const string path = "/api/analytics?from=2048-01-15&to=2048-02-03";
        using var anonymous = factory.NewClient();
        using (var response = await anonymous.GetAsync(path))
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        foreach (var role in new[] { AppRoles.Salesperson, AppRoles.Warehouse, AppRoles.Accountant })
        {
            var staff = await Post(owner, "/api/users", new { userName = "analytics-" + Guid.NewGuid().ToString("N"),
                displayName = "QA", password = fixture.Password, role });
            using var client = factory.NewClient();
            using (var login = await Send(client, HttpMethod.Post, "/api/auth/login",
                new { userName = staff.GetProperty("userName").GetString(), password = fixture.Password }))
                Assert.Equal(HttpStatusCode.OK, login.StatusCode);
            using var response = await client.GetAsync(path);
            Assert.Equal(role == AppRoles.Accountant ? HttpStatusCode.OK : HttpStatusCode.Forbidden, response.StatusCode);
        }
        foreach (var bad in new[] { "", "?from=2048-01-01", "?from=2048-02-01&to=2048-01-01",
            "?from=2047-01-01&to=2049-01-01", "?from=2048-01-01&to=2048-02-01&sort=wrong", "?from=2048-01-01&to=not-a-date" })
        {
            using var response = await owner.GetAsync("/api/analytics" + bad);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }
        var empty = await Read(owner, "2048-01-15", "2048-02-03");
        Assert.Equal(0m, Amount(empty.GetProperty("summary"), "profit"));
        Assert.Equal(JsonValueKind.Null, empty.GetProperty("summary").GetProperty("margin").ValueKind);
        Assert.Empty(empty.GetProperty("products").EnumerateArray());
        Assert.Equal(2, empty.GetProperty("months").GetArrayLength());
        Assert.All(empty.GetProperty("months").EnumerateArray(), m => Assert.Equal(0m, Amount(m, "netCash")));
        var bounded = await Read(owner, "2047-01-15", "2048-12-03");
        Assert.Equal(24, bounded.GetProperty("months").GetArrayLength());
    }

    [IntegrationFact]
    public async Task Analytics_are_business_isolated_even_when_catalogue_ids_overlap()
    {
        using var factory = new RoleFactory(fixture.Connection, fixture.BootstrapToken, true);
        using var first = factory.NewClient();
        using var second = factory.NewClient();
        await Signup(first); await Signup(second);
        var firstProduct = await SoldProduct(first, "2049-01-01", 30m, 10m);
        var secondProduct = await SoldProduct(second, "2049-01-01", 70m, 25m);
        Assert.Equal(firstProduct, secondProduct);
        var a = await Read(first, "2049-01-01", "2049-01-31");
        var b = await Read(second, "2049-01-01", "2049-01-31");
        Assert.Equal(30m, Amount(a.GetProperty("summary"), "revenue"));
        Assert.Equal(70m, Amount(b.GetProperty("summary"), "revenue"));
        Assert.Equal(20m, Amount(Assert.Single(a.GetProperty("products").EnumerateArray()), "grossProfit"));
        Assert.Equal(45m, Amount(Assert.Single(b.GetProperty("products").EnumerateArray()), "grossProfit"));
    }

    [IntegrationFact]
    public async Task Analytics_expose_missing_historical_cost_instead_of_guessing_it()
    {
        using var factory = new RoleFactory(fixture.Connection, fixture.BootstrapToken, true);
        using var owner = factory.NewClient();
        var account = await Signup(owner);
        var productId = await SoldProduct(owner, "2050-01-01", 30m, 10m);
        await using var db = new NpgsqlConnection(fixture.Connection);
        await db.OpenAsync();
        // Deliberately emulate a damaged legacy stock history in an isolated TEST workspace.
        Guid workspace;
        await using (var find = new NpgsqlCommand("""SELECT "WorkspaceId" FROM auth.users WHERE "Id" = @id""", db))
        {
            find.Parameters.AddWithValue("id", account.Id);
            workspace = (Guid)(await find.ExecuteScalarAsync())!;
        }
        Assert.NotEqual(Guid.Empty, workspace);
        await using (var damage = new NpgsqlCommand($"""
            DELETE FROM workspace_{workspace:N}.stock_movements WHERE "ProductId" = @product AND "Quantity" < 0
            """, db))
        {
            damage.Parameters.AddWithValue("product", productId);
            Assert.Equal(1, await damage.ExecuteNonQueryAsync());
        }
        var result = await Read(owner, "2050-01-01", "2050-01-31");
        Assert.Equal(10m, Amount(result.GetProperty("summary"), "cost")); // Ledger remains correct.
        var row = Assert.Single(result.GetProperty("products").EnumerateArray());
        Assert.Equal(30m, Amount(row, "netRevenue"));
        Assert.Equal(JsonValueKind.Null, row.GetProperty("cost").ValueKind);
        Assert.Equal(JsonValueKind.Null, row.GetProperty("grossProfit").ValueKind);
        Assert.Equal(JsonValueKind.Null, row.GetProperty("margin").ValueKind);
        Assert.Equal(1, result.GetProperty("productTotals").GetProperty("missingCostLines").GetInt32());
        Assert.Equal(JsonValueKind.Null, result.GetProperty("productTotals").GetProperty("costDifference").ValueKind);
    }

    [IntegrationFact]
    public async Task Analytics_limit_product_rankings_without_losing_full_totals()
    {
        using var factory = new RoleFactory(fixture.Connection, fixture.BootstrapToken, true);
        using var owner = factory.NewClient();
        await Signup(owner);
        const string date = "2051-01-01";
        var ids = new List<int>();
        for (var i = 1; i <= 21; i++)
            ids.Add(await Product(owner, $"P-{i:D2}", i));
        var supplier = Id(await Post(owner, "/api/suppliers", new { name = "Supplier" }));
        var customer = Id(await Post(owner, "/api/customers", new { name = "Customer" }));
        var purchase = await Document(owner, "purchase", supplier, date,
            ids.Select(id => new NewInventoryLine(id, 1m, 1m)).ToArray());
        await PostDocument(owner, purchase, false);
        var sale = await Document(owner, "sale", customer, date,
            ids.Select(id => new NewInventoryLine(id, 1m, null)).ToArray());
        await PostDocument(owner, sale, true);
        var report = await Read(owner, date, date);
        var rows = report.GetProperty("products").EnumerateArray().ToArray();
        Assert.Equal(20, rows.Length);
        Assert.Equal(ids[^1], rows[0].GetProperty("productId").GetInt32());
        Assert.Equal(ids[1], rows[^1].GetProperty("productId").GetInt32());
        var totals = report.GetProperty("productTotals");
        Assert.Equal(21, totals.GetProperty("count").GetInt32());
        Assert.Equal(231m, Amount(totals, "revenue"));
        Assert.Equal(21m, Amount(totals, "cost"));
        Assert.Equal(0m, Amount(totals, "revenueDifference"));
        Assert.Equal(0m, Amount(totals, "costDifference"));
    }

    private async Task<UserSummary> Signup(HttpClient client)
    {
        var value = await Post(client, "/api/auth/register", new { userName = "analytics-" + Guid.NewGuid().ToString("N"),
            displayName = "Analytics QA", password = fixture.Password });
        return value.Deserialize<UserSummary>(new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
    }

    private static async Task<JsonElement> Post(HttpClient client, string path, object body, HttpStatusCode expected = HttpStatusCode.Created)
    {
        using var response = await Send(client, HttpMethod.Post, path, body);
        Assert.True(response.StatusCode == expected, await response.Content.ReadAsStringAsync());
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }
    private static int Id(JsonElement value) => value.GetProperty("id").GetInt32();
    private static decimal Amount(JsonElement value, string name) => value.GetProperty(name).GetDecimal();
    private static Task<JsonElement> Read(HttpClient client, string from, string to, string sort = "revenue") =>
        client.GetFromJsonAsync<JsonElement>($"/api/analytics?from={from}&to={to}&sort={sort}");
    private static async Task<int> Product(HttpClient client, string sku, decimal salePrice) =>
        Id(await Post(client, "/api/products", new { name = sku, sku, salePrice }));
    private static async Task<int> Document(HttpClient client, string kind, int partyId, string date, NewInventoryLine[] lines) =>
        Id(await Post(client, "/api/documents", new { kind, partyId, date, dueDate = date, reference = "Analytics QA", requestId = Guid.NewGuid(), lines }));
    private static async Task PostDocument(HttpClient client, int id, bool sale)
    {
        foreach (var action in sale ? new[] { "reserve", "confirm", "post" } : new[] { "confirm", "post" })
        {
            using var response = await Send(client, HttpMethod.Post, $"/api/documents/{id}/actions/{action}");
            Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        }
    }
    private static Task<JsonElement> Manual(HttpClient client, string date, string debit, string credit, decimal amount) =>
        Post(client, "/api/accounting/manual", new { requestId = Guid.NewGuid(), date, description = "Analytics QA", lines = new[] {
            new { code = debit, debit = amount, credit = 0m }, new { code = credit, debit = 0m, credit = amount } } });

    private static async Task<int> SoldProduct(HttpClient client, string date, decimal price, decimal cost)
    {
        var product = await Product(client, "SAME", price);
        var supplier = Id(await Post(client, "/api/suppliers", new { name = "Supplier" }));
        var customer = Id(await Post(client, "/api/customers", new { name = "Customer" }));
        var purchase = await Document(client, "purchase", supplier, date, [new(product, 2m, cost)]);
        await PostDocument(client, purchase, false);
        var sale = await Document(client, "sale", customer, date, [new(product, 1m, null)]);
        await PostDocument(client, sale, true);
        return product;
    }
}
