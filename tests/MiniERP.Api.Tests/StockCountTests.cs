using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using MiniERP.Api.Data.AuthMigrations;
using MiniERP.Controllers;
using MiniERP.Models;
using MiniERP.Security;
using MiniERP.Services;
using Npgsql;
using Xunit;
using static MiniERP.Api.Tests.RoleFixture;

namespace MiniERP.Api.Tests;

[Collection("Roles")]
public sealed class StockCountTests(RoleFixture fixture)
{
    private const string Day = "2046-01-01";
    private const string NextDay = "2046-01-02";

    [IntegrationFact]
    public async Task Stock_count_migration_preserves_legacy_movements_and_is_repeatable()
    {
        await using var db = new NpgsqlConnection(fixture.Connection);
        await db.OpenAsync();
        await using var tx = await db.BeginTransactionAsync();
        var schema = $"workspace_{Guid.NewGuid():N}";
        await using (var seed = new NpgsqlCommand($"""
            CREATE SCHEMA {schema};
            CREATE TABLE {schema}.products ("Id" int PRIMARY KEY);
            CREATE TABLE {schema}.stock_movements (
                "Id" int PRIMARY KEY, "ProductId" int NOT NULL, "DocumentId" int NOT NULL, "ReturnId" int);
            CREATE TABLE {schema}.accounts ("Code" text PRIMARY KEY, "Name" text NOT NULL, "Category" text NOT NULL);
            INSERT INTO {schema}.products VALUES (1);
            INSERT INTO {schema}.stock_movements VALUES (1, 1, 27, NULL);
            """, db, tx))
            await seed.ExecuteNonQueryAsync();
        var migration = Assert.Single(new AddStockCounts().UpOperations.OfType<SqlOperation>());
        for (var i = 0; i < 2; i++)
        {
            await using var apply = new NpgsqlCommand(migration.Sql, db, tx);
            await apply.ExecuteNonQueryAsync();
        }
        await using (var verify = new NpgsqlCommand($"""
            SELECT count(*) FROM {schema}.stock_movements WHERE "DocumentId" = 27 AND "StockCountId" IS NULL
            """, db, tx))
            Assert.Equal(1L, await verify.ExecuteScalarAsync());
        await using (var verify = new NpgsqlCommand($"""
            SELECT count(*) FROM {schema}.accounts WHERE "Code" = '5400' AND "Category" = 'expense'
            """, db, tx))
            Assert.Equal(1L, await verify.ExecuteScalarAsync());
        await tx.RollbackAsync();
    }

    [IntegrationFact]
    public async Task Count_shortage_is_approved_once_with_matching_stock_history_and_balanced_journal()
    {
        using var factory = new RoleFactory(fixture.Connection, fixture.BootstrapToken, true);
        using var owner = factory.NewClient();
        await Signup(owner);
        var product = await Product(owner);
        var supplier = await Post<Supplier>(owner, "/api/suppliers", new { name = "Supplier" });
        await Purchase(owner, supplier.Id, product.Id, 5);
        var input = Input(product.Id, 5, 4, NextDay);
        var count = await Post<StockCountView>(owner, "/api/stock-counts", input);
        Assert.Equal("draft", count.Status);
        Assert.Equal(-1m, count.Difference);
        Assert.Equal(5m, (await Read(owner, product.Id)).Stock);
        var repeat = await Post<StockCountView>(owner, "/api/stock-counts", input, HttpStatusCode.OK);
        Assert.Equal(count.Id, repeat.Id);
        await Expect(owner, $"/api/stock-counts/{count.Id}/post", new { }, HttpStatusCode.OK);
        await Expect(owner, $"/api/stock-counts/{count.Id}/post", new { }, HttpStatusCode.OK);
        var posted = (await owner.GetFromJsonAsync<StockCountView>($"/api/stock-counts/{count.Id}"))!;
        Assert.Equal("posted", posted.Status);
        Assert.Equal(-350m, posted.ValueDelta);
        Assert.Equal(350m, posted.UnitCost);
        var result = await Read(owner, product.Id);
        Assert.Equal(4m, result.Stock);
        Assert.Equal(1400m, result.StockValue);
        Assert.Equal(350m, result.AverageCost);
        var moves = (await owner.GetFromJsonAsync<StockMovementView[]>($"/api/stock-movements?productId={product.Id}"))!;
        Assert.Equal(2, moves.Length);
        var movement = Assert.Single(moves.Where(m => m.StockCountId == count.Id));
        Assert.Null(movement.DocumentId);
        Assert.Equal(-1m, movement.Quantity);
        Assert.Equal(-350m, movement.Value);
        await Journal(owner, count.Id, "5400", "1200", 350);
        await Expect(owner, $"/api/stock-counts/{count.Id}/cancel", null, HttpStatusCode.Conflict);
        var before = await owner.GetFromJsonAsync<JsonElement>($"/api/accounting/trial-balance?asOf={Day}");
        var after = await owner.GetFromJsonAsync<JsonElement>($"/api/accounting/trial-balance?asOf={NextDay}");
        Assert.Equal(1750m, Balance(before, "1200"));
        Assert.Equal(1400m, Balance(after, "1200"));
        Assert.Equal(350m, Balance(after, "5400"));
        Assert.True(after.GetProperty("balanced").GetBoolean());

        // Even if later movements restore the exact quantity and value, the old draft is stale.
        var old = await Post<StockCountView>(owner, "/api/stock-counts", Input(product.Id, 4, 3, NextDay));
        var gain = await Post<StockCountView>(owner, "/api/stock-counts", Input(product.Id, 4, 5, NextDay));
        Assert.False(gain.RequiresUnitCost == true);
        await Expect(owner, $"/api/stock-counts/{gain.Id}/post", new { unitCost = 1m }, HttpStatusCode.BadRequest);
        await Expect(owner, $"/api/stock-counts/{gain.Id}/post", new { }, HttpStatusCode.OK);
        await Journal(owner, gain.Id, "1200", "5400", 350);
        var loss = await Post<StockCountView>(owner, "/api/stock-counts", Input(product.Id, 5, 4, NextDay));
        await Expect(owner, $"/api/stock-counts/{loss.Id}/post", new { }, HttpStatusCode.OK);
        Assert.Equal(4m, (await Read(owner, product.Id)).Stock);
        Assert.Equal(1400m, (await Read(owner, product.Id)).StockValue);
        await Expect(owner, $"/api/stock-counts/{old.Id}/post", new { }, HttpStatusCode.Conflict);
    }

    [IntegrationFact]
    public async Task Empty_stock_surplus_requires_cost_and_equal_count_does_not_create_a_movement()
    {
        using var factory = new RoleFactory(fixture.Connection, fixture.BootstrapToken, true);
        using var owner = factory.NewClient();
        await Signup(owner);
        var product = await Product(owner);
        var count = await Post<StockCountView>(owner, "/api/stock-counts", Input(product.Id, 0, 2, Day));
        Assert.True(count.RequiresUnitCost == true);
        await Expect(owner, $"/api/stock-counts/{count.Id}/post", new { }, HttpStatusCode.BadRequest);
        await Expect(owner, $"/api/stock-counts/{count.Id}/post", new { unitCost = -10m }, HttpStatusCode.BadRequest);
        Assert.Equal(0m, (await Read(owner, product.Id)).Stock);
        await Expect(owner, $"/api/stock-counts/{count.Id}/post", new { unitCost = 25.5m }, HttpStatusCode.OK);
        Assert.Equal(51m, (await Read(owner, product.Id)).StockValue);
        await Journal(owner, count.Id, "1200", "5400", 51);
        var equal = await Post<StockCountView>(owner, "/api/stock-counts", Input(product.Id, 2, 2, NextDay));
        await Expect(owner, $"/api/stock-counts/{equal.Id}/post", new { }, HttpStatusCode.OK);
        var movements = (await owner.GetFromJsonAsync<StockMovementView[]>($"/api/stock-movements?productId={product.Id}"))!;
        Assert.Single(movements);
        var journals = await owner.GetFromJsonAsync<JsonElement>("/api/accounting/journals");
        Assert.Single(journals.GetProperty("entries").EnumerateArray());
        var correction = await Post<StockCountView>(owner, "/api/stock-counts", Input(product.Id, 2, 0, NextDay));
        await Expect(owner, $"/api/stock-counts/{correction.Id}/post", new { }, HttpStatusCode.OK);
        Assert.Equal(0m, (await Read(owner, product.Id)).StockValue);
        await Journal(owner, correction.Id, "5400", "1200", 51);
    }

    [IntegrationFact]
    public async Task Stale_reserved_closed_and_backdated_counts_cannot_change_stock()
    {
        using var factory = new RoleFactory(fixture.Connection, fixture.BootstrapToken, true);
        using var owner = factory.NewClient();
        await Signup(owner);
        var product = await Product(owner);
        var supplier = await Post<Supplier>(owner, "/api/suppliers", new { name = "Supplier" });
        var customer = await Post<Customer>(owner, "/api/customers", new { name = "Customer" });
        await Purchase(owner, supplier.Id, product.Id, 5);
        await Expect(owner, "/api/stock-counts", Input(product.Id, 4, 3, Day), HttpStatusCode.Conflict);
        await Expect(owner, "/api/stock-counts", Input(product.Id, 5, -1, Day), HttpStatusCode.BadRequest);
        await Expect(owner, "/api/stock-counts", Input(product.Id, 5, 4, "2045-12-31"), HttpStatusCode.Conflict);
        var stale = await Post<StockCountView>(owner, "/api/stock-counts", Input(product.Id, 5, 4, Day));
        await Purchase(owner, supplier.Id, product.Id, 1);
        await Expect(owner, $"/api/stock-counts/{stale.Id}/post", new { }, HttpStatusCode.Conflict);
        await Expect(owner, $"/api/stock-counts/{stale.Id}/cancel", null, HttpStatusCode.OK);
        var reserved = await Post<StockCountView>(owner, "/api/stock-counts", Input(product.Id, 6, 2, Day));
        var sale = await Draft(owner, "sale", customer.Id, new(product.Id, 3, null));
        await Action(owner, sale.Id, "reserve");
        await Expect(owner, $"/api/stock-counts/{reserved.Id}/post", new { }, HttpStatusCode.Conflict);
        await Action(owner, sale.Id, "cancel");
        var period = await Post<AccountingPeriod>(owner, "/api/accounting/periods", new { start = Day, end = Day });
        using (var close = await Send(owner, HttpMethod.Put, $"/api/accounting/periods/{period.Id}/state", new { closed = true }))
            Assert.Equal(HttpStatusCode.OK, close.StatusCode);
        await Expect(owner, $"/api/stock-counts/{reserved.Id}/post", new { }, HttpStatusCode.Conflict);
        Assert.Equal(6m, (await Read(owner, product.Id)).Stock);
        Assert.Equal(2100m, (await Read(owner, product.Id)).StockValue);
        Assert.Equal("draft", (await owner.GetFromJsonAsync<StockCountView>($"/api/stock-counts/{reserved.Id}"))!.Status);
        Assert.Equal(2, (await owner.GetFromJsonAsync<StockMovementView[]>($"/api/stock-movements?productId={product.Id}"))!.Length);
    }

    [IntegrationFact]
    public async Task Warehouse_counts_without_costs_and_only_finance_can_approve_within_its_business()
    {
        using var factory = new RoleFactory(fixture.Connection, fixture.BootstrapToken, true);
        using var owner = factory.NewClient();
        await Signup(owner);
        var product = await Product(owner);
        using var warehouse = await Staff(factory, owner, AppRoles.Warehouse);
        using var salesperson = await Staff(factory, owner, AppRoles.Salesperson);
        using var accountant = await Staff(factory, owner, AppRoles.Accountant);
        using var anon = factory.NewClient();
        using (var response = await anon.GetAsync("/api/stock-counts")) Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        using (var response = await salesperson.GetAsync("/api/stock-counts")) Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        await Expect(salesperson, "/api/stock-counts", Input(product.Id, 0, 1, Day), HttpStatusCode.Forbidden);
        var count = await Post<StockCountView>(warehouse, "/api/stock-counts", Input(product.Id, 0, 1, Day));
        await Expect(warehouse, $"/api/stock-counts/{count.Id}/post", new { unitCost = 30m }, HttpStatusCode.Forbidden);
        await Expect(warehouse, $"/api/stock-counts/{count.Id}/cancel", null, HttpStatusCode.Forbidden);
        await Expect(accountant, $"/api/stock-counts/{count.Id}/post", new { unitCost = 30m }, HttpStatusCode.OK);
        var data = await warehouse.GetFromJsonAsync<JsonElement>($"/api/stock-counts/{count.Id}");
        Assert.Equal("posted", data.GetProperty("status").GetString());
        Assert.False(data.TryGetProperty("valueDelta", out _));
        Assert.False(data.TryGetProperty("unitCost", out _));
        Assert.False(data.TryGetProperty("requiresUnitCost", out _));
        var movements = await warehouse.GetFromJsonAsync<JsonElement>($"/api/stock-movements?productId={product.Id}");
        var movement = Assert.Single(movements.EnumerateArray());
        Assert.False(movement.TryGetProperty("unitCost", out _));
        Assert.False(movement.TryGetProperty("value", out _));

        using var outsider = factory.NewClient();
        await Signup(outsider);
        Assert.Empty((await outsider.GetFromJsonAsync<StockCountView[]>("/api/stock-counts"))!);
        using (var response = await outsider.GetAsync($"/api/stock-counts/{count.Id}"))
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        await Expect(outsider, $"/api/stock-counts/{count.Id}/post", new { }, HttpStatusCode.NotFound);
    }

    [IntegrationFact]
    public async Task Concurrent_counts_cannot_apply_two_adjustments_to_the_same_snapshot()
    {
        using var factory = new RoleFactory(fixture.Connection, fixture.BootstrapToken, true);
        using var owner = factory.NewClient();
        await Signup(owner);
        var product = await Product(owner);
        var supplier = await Post<Supplier>(owner, "/api/suppliers", new { name = "Supplier" });
        await Purchase(owner, supplier.Id, product.Id, 5);
        var first = await Post<StockCountView>(owner, "/api/stock-counts", Input(product.Id, 5, 4, Day));
        var second = await Post<StockCountView>(owner, "/api/stock-counts", Input(product.Id, 5, 4, Day));
        var responses = await Task.WhenAll(
            Send(owner, HttpMethod.Post, $"/api/stock-counts/{first.Id}/post", new { }),
            Send(owner, HttpMethod.Post, $"/api/stock-counts/{second.Id}/post", new { }));
        using var one = responses[0];
        using var two = responses[1];
        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.OK);
        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Conflict);
        Assert.Equal(4m, (await Read(owner, product.Id)).Stock);
        Assert.Equal(1400m, (await Read(owner, product.Id)).StockValue);
        var moves = (await owner.GetFromJsonAsync<StockMovementView[]>($"/api/stock-movements?productId={product.Id}"))!;
        Assert.Single(moves.Where(m => m.StockCountId.HasValue));
    }

    private static decimal Balance(JsonElement trial, string code)
    {
        var account = trial.GetProperty("accounts").EnumerateArray().Single(a => a.GetProperty("code").GetString() == code);
        return account.GetProperty("debit").GetDecimal() - account.GetProperty("credit").GetDecimal();
    }
    private static async Task Journal(HttpClient owner, int id, string debit, string credit, decimal amount)
    {
        var entries = await owner.GetFromJsonAsync<JsonElement>("/api/accounting/journals");
        var entry = Assert.Single(entries.GetProperty("entries").EnumerateArray().Where(j => j.GetProperty("source").GetString() == $"stock-count:{id}"));
        Assert.Equal(amount, entry.GetProperty("debit").GetDecimal());
        Assert.Equal(amount, entry.GetProperty("credit").GetDecimal());
        var lines = (await owner.GetFromJsonAsync<JournalDetailRow[]>($"/api/accounting/journals/{entry.GetProperty("id").GetInt32()}"))!;
        Assert.Equal(2, lines.Length);
        Assert.Equal(amount, Assert.Single(lines.Where(l => l.Code == debit)).Debit);
        Assert.Equal(amount, Assert.Single(lines.Where(l => l.Code == credit)).Credit);
    }
    private Task<UserSummary> Signup(HttpClient client) => Post<UserSummary>(client, "/api/auth/register",
        new { userName = "count-" + Guid.NewGuid().ToString("N"), displayName = "Count QA", password = fixture.Password });
    private async Task<HttpClient> Staff(RoleFactory factory, HttpClient owner, string role)
    {
        var user = await Post<UserSummary>(owner, "/api/users", new
        {
            userName = "count-" + Guid.NewGuid().ToString("N"), displayName = "Staff QA", password = fixture.Password, role
        });
        var client = factory.NewClient();
        using var login = await Send(client, HttpMethod.Post, "/api/auth/login", new { user.UserName, password = fixture.Password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        return client;
    }
    private static object Input(int productId, decimal expectedStock, decimal countedStock, string date) =>
        new { requestId = Guid.NewGuid(), productId, expectedStock, countedStock, date, reason = "Physical count" };
    private static Task<ProductResponse> Product(HttpClient owner) => Post<ProductResponse>(owner, "/api/products",
        new { name = "Laptop QA", sku = "LAP", salePrice = 500m });
    private static async Task<ProductResponse> Read(HttpClient client, int id) =>
        (await client.GetFromJsonAsync<ProductResponse>($"/api/products/{id}"))!;
    private static Task<InventoryDocumentView> Draft(HttpClient client, string kind, int partyId, NewInventoryLine line) =>
        Post<InventoryDocumentView>(client, "/api/documents",
            new { kind, partyId, date = Day, dueDate = Day, reference = kind, requestId = Guid.NewGuid(), lines = new[] { line } });
    private static async Task Purchase(HttpClient client, int supplierId, int productId, decimal quantity)
    {
        var purchase = await Draft(client, "purchase", supplierId, new(productId, quantity, 350m));
        await Action(client, purchase.Id, "confirm");
        await Action(client, purchase.Id, "post");
    }
    private static Task Action(HttpClient client, int id, string action) =>
        Expect(client, $"/api/documents/{id}/actions/{action}", null, HttpStatusCode.OK);
    private static async Task Expect(HttpClient client, string path, object? input, HttpStatusCode status)
    {
        using var response = await Send(client, HttpMethod.Post, path, input);
        Assert.True(response.StatusCode == status, await response.Content.ReadAsStringAsync());
    }
    private static async Task<T> Post<T>(HttpClient client, string path, object input, HttpStatusCode status = HttpStatusCode.Created)
    {
        using var response = await Send(client, HttpMethod.Post, path, input);
        Assert.True(response.StatusCode == status, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<T>())!;
    }
}
