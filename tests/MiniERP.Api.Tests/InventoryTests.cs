using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MiniERP.Models;
using MiniERP.Security;
using MiniERP.Services;
using Npgsql;
using Xunit;
using static MiniERP.Api.Tests.RoleFixture;

namespace MiniERP.Api.Tests;

[Collection("Roles")]
public sealed class InventoryTests(RoleFixture fixture)
{
    private const string TestDate = "2031-04-10";
    private const string ClosedDate = "2032-07-10";

    [IntegrationFact]
    public async Task Purchase_and_order_postings_update_inventory_and_balanced_journals_once()
    {
        var product = await NewProduct(15m);
        var accessory = await NewProduct(3m);
        var supplier = await NewSupplier();
        var customer = await NewCustomer();
        var accountantAccount = await fixture.NewUser(AppRoles.Accountant);
        var warehouseAccount = await fixture.NewUser(AppRoles.Warehouse);
        var salesAccount = await fixture.NewUser(AppRoles.Salesperson);
        using var accountant = await fixture.Login(accountantAccount.UserName);
        using var warehouse = await fixture.Login(warehouseAccount.UserName);
        using var salesperson = await fixture.Login(salesAccount.UserName);

        var input = Request("purchase", supplier.Id, TestDate, new(product.Id, 10, 6), new(accessory.Id, 2, 2));
        var purchase = await Create(accountant, input);
        var replay = await Create(accountant, input, HttpStatusCode.OK);
        Assert.Equal(purchase.Id, replay.Id);
        Assert.Equal(64m, purchase.Total);
        Assert.Equal(0m, (await ReadProduct(product.Id)).Stock);
        using var badPost = await Act(accountant, purchase.Id, "post");
        Assert.Equal(HttpStatusCode.Conflict, badPost.StatusCode);
        using var wrongUser = await Act(salesperson, purchase.Id, "confirm");
        Assert.Equal(HttpStatusCode.NotFound, wrongUser.StatusCode);
        using var forbiddenPurchases = await salesperson.GetAsync("/api/documents?kind=purchase");
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenPurchases.StatusCode);
        using var forbiddenCreation = await Send(warehouse, HttpMethod.Post, "/api/documents", input);
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenCreation.StatusCode);

        using var confirmation = await Act(warehouse, purchase.Id, "confirm");
        Assert.Equal(HttpStatusCode.OK, confirmation.StatusCode);
        Assert.Equal(0m, (await ReadProduct(product.Id)).Stock);
        var hidden = await warehouse.GetFromJsonAsync<JsonElement>($"/api/documents/{purchase.Id}");
        Assert.False(hidden.TryGetProperty("partyName", out _));
        Assert.False(hidden.TryGetProperty("total", out _));
        Assert.False(hidden.GetProperty("lines")[0].TryGetProperty("unitPrice", out _));
        Assert.False(hidden.GetProperty("lines")[0].TryGetProperty("amount", out _));
        using var warehousePost = await Act(warehouse, purchase.Id, "post");
        Assert.Equal(HttpStatusCode.Forbidden, warehousePost.StatusCode);
        using var post = await Act(accountant, purchase.Id, "post");
        Assert.Equal(HttpStatusCode.OK, post.StatusCode);
        using var postAgain = await Act(accountant, purchase.Id, "post");
        Assert.Equal(HttpStatusCode.OK, postAgain.StatusCode);
        var received = await ReadProduct(product.Id);
        Assert.Equal(10, received.Stock);
        Assert.Equal(60, received.StockValue);
        Assert.Equal(6, received.AverageCost);
        Assert.Equal(2, (await ReadProduct(accessory.Id)).Stock);

        var secondPurchase = await Create(accountant, Request("purchase", supplier.Id, TestDate, new NewInventoryLine(product.Id, 2, 12)));
        await ConfirmAndPost(warehouse, accountant, secondPurchase.Id);
        var averaged = await ReadProduct(product.Id);
        Assert.Equal(12, averaged.Stock);
        Assert.Equal(84, averaged.StockValue);
        Assert.Equal(7, averaged.AverageCost);

        // A sale takes its price from the product snapshot even if a client submits a different number.
        var order = await Create(salesperson, Request("sale", customer.Id, TestDate, new NewInventoryLine(product.Id, 6, 0.01m)));
        Assert.Equal(90m, order.Total);
        using var reserve = await Act(salesperson, order.Id, "reserve");
        Assert.Equal(HttpStatusCode.OK, reserve.StatusCode);
        var held = await ReadProduct(product.Id);
        Assert.Equal(12, held.Stock);
        Assert.Equal(6, held.Reserved);
        await ConfirmAndPost(warehouse, accountant, order.Id);
        var remaining = await ReadProduct(product.Id);
        Assert.Equal(6, remaining.Stock);
        Assert.Equal(0, remaining.Reserved);
        Assert.Equal(42, remaining.StockValue);
        using var postedCancel = await Act(salesperson, order.Id, "cancel");
        Assert.Equal(HttpStatusCode.Conflict, postedCancel.StatusCode);

        var history = (await accountant.GetFromJsonAsync<StockMovementView[]>($"/api/stock-movements?productId={product.Id}"))!;
        Assert.Equal(new[] { -6m, 2m, 10m }, history.Select(row => row.Quantity));
        Assert.Equal(new decimal?[] { -42m, 24m, 60m }, history.Select(row => row.Value));
        var warehouseHistory = await warehouse.GetFromJsonAsync<JsonElement>($"/api/stock-movements?productId={product.Id}");
        Assert.All(warehouseHistory.EnumerateArray(), row =>
        {
            Assert.False(row.TryGetProperty("unitCost", out _));
            Assert.False(row.TryGetProperty("value", out _));
        });

        await using var db = new NpgsqlConnection(fixture.Connection);
        await db.OpenAsync();
        await using var command = new NpgsqlCommand("""
            SELECT journal."Source", count(*), sum(line."Debit"), sum(line."Credit"), journal."Sealed"
            FROM erp.journals AS journal
            JOIN erp.journal_lines AS line ON line."JournalEntryId" = journal."Id"
            WHERE journal."Source" = ANY(@sources)
            GROUP BY journal."Id"
            """, db);
        command.Parameters.AddWithValue("sources", new[] { $"document:{purchase.Id}", $"document:{order.Id}" });
        await using var reader = await command.ExecuteReaderAsync();
        var results = new Dictionary<string, (long Lines, decimal Debit, decimal Credit, bool Sealed)>();
        while (await reader.ReadAsync())
            results.Add(reader.GetString(0), (reader.GetInt64(1), reader.GetDecimal(2), reader.GetDecimal(3), reader.GetBoolean(4)));
        Assert.Equal((2L, 64m, 64m, true), results[$"document:{purchase.Id}"]);
        Assert.Equal((4L, 132m, 132m, true), results[$"document:{order.Id}"]);
    }

    [IntegrationFact]
    public async Task Concurrent_reservations_cannot_oversell_and_cancellation_releases_once()
    {
        var product = await NewProduct(12);
        var supplier = await NewSupplier();
        var customer = await NewCustomer();
        var purchase = await Create(fixture.Admin, Request("purchase", supplier.Id, TestDate, new NewInventoryLine(product.Id, 5, 3)));
        await ConfirmAndPost(fixture.Admin, fixture.Admin, purchase.Id);
        var first = await Create(fixture.Admin, Request("sale", customer.Id, TestDate, new NewInventoryLine(product.Id, 4, null)));
        var second = await Create(fixture.Admin, Request("sale", customer.Id, TestDate, new NewInventoryLine(product.Id, 4, null)));

        var results = await Task.WhenAll(Act(fixture.Admin, first.Id, "reserve"), Act(fixture.Admin, second.Id, "reserve"));
        using var firstResponse = results[0];
        using var secondResponse = results[1];
        Assert.Single(results, response => response.StatusCode == HttpStatusCode.OK);
        Assert.Single(results, response => response.StatusCode == HttpStatusCode.Conflict);
        var winner = firstResponse.StatusCode == HttpStatusCode.OK ? first : second;
        var loser = firstResponse.StatusCode == HttpStatusCode.OK ? second : first;
        Assert.Equal(4, (await ReadProduct(product.Id)).Reserved);
        using var cancel = await Act(fixture.Admin, winner.Id, "cancel");
        Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);
        using var duplicate = await Act(fixture.Admin, winner.Id, "cancel");
        Assert.Equal(HttpStatusCode.OK, duplicate.StatusCode);
        Assert.Equal(0, (await ReadProduct(product.Id)).Reserved);
        using var nowEnough = await Act(fixture.Admin, loser.Id, "reserve");
        Assert.Equal(HttpStatusCode.OK, nowEnough.StatusCode);
        Assert.Equal(5, (await ReadProduct(product.Id)).Stock);
    }

    [IntegrationFact]
    public async Task Closed_period_rejects_posting_without_stock_or_journal_changes()
    {
        var product = await NewProduct(4m);
        var supplier = await NewSupplier();
        await using var db = new NpgsqlConnection(fixture.Connection);
        await db.OpenAsync();
        await using (var period = new NpgsqlCommand("""
            INSERT INTO erp.periods ("Start", "End", "Closed") VALUES ('2032-07-01', '2032-07-31', true)
            """, db))
        {
            await period.ExecuteNonQueryAsync();
        }
        var purchase = await Create(fixture.Admin, Request("purchase", supplier.Id, ClosedDate, new NewInventoryLine(product.Id, 1, 2)));
        using var confirmation = await Act(fixture.Admin, purchase.Id, "confirm");
        Assert.Equal(HttpStatusCode.OK, confirmation.StatusCode);
        using var rejected = await Act(fixture.Admin, purchase.Id, "post");
        Assert.Equal(HttpStatusCode.Conflict, rejected.StatusCode);
        Assert.Equal(0, (await ReadProduct(product.Id)).Stock);
        var current = await fixture.Admin.GetFromJsonAsync<InventoryDocumentView>($"/api/documents/{purchase.Id}");
        Assert.Equal("ready", current!.Status);
        await using var journal = new NpgsqlCommand("""SELECT count(*) FROM erp.journals WHERE "Source" = @source""", db);
        journal.Parameters.AddWithValue("source", $"document:{purchase.Id}");
        Assert.Equal(0L, await journal.ExecuteScalarAsync());
    }

    [IntegrationFact]
    public async Task Duplicate_product_lines_are_rejected_and_inventory_requires_login()
    {
        var product = await NewProduct(4m);
        var supplier = await NewSupplier();
        using var invalid = await Send(fixture.Admin, HttpMethod.Post, "/api/documents",
            Request("purchase", supplier.Id, TestDate, new(product.Id, 1, 2), new(product.Id, 1, 3)));
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        using var anonymous = fixture.Factory.NewClient();
        using var documents = await anonymous.GetAsync("/api/documents?kind=sale");
        using var stock = await anonymous.GetAsync("/api/stock-movements");
        Assert.Equal(HttpStatusCode.Unauthorized, documents.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, stock.StatusCode);
    }

    private static object Request(string kind, int partyId, string date, params NewInventoryLine[] lines) =>
        new { kind, partyId, date, dueDate = date, reference = $"Test {Guid.NewGuid():N}", requestId = Guid.NewGuid(), lines };

    private static async Task<InventoryDocumentView> Create(HttpClient client, object input, HttpStatusCode expected = HttpStatusCode.Created)
    {
        using var result = await Send(client, HttpMethod.Post, "/api/documents", input);
        Assert.Equal(expected, result.StatusCode);
        return (await result.Content.ReadFromJsonAsync<InventoryDocumentView>())!;
    }

    private static Task<HttpResponseMessage> Act(HttpClient client, int id, string action) =>
        Send(client, HttpMethod.Post, $"/api/documents/{id}/actions/{action}");

    private static async Task ConfirmAndPost(HttpClient warehouse, HttpClient accountant, int id)
    {
        using var confirmed = await Act(warehouse, id, "confirm");
        Assert.Equal(HttpStatusCode.OK, confirmed.StatusCode);
        using var posted = await Act(accountant, id, "post");
        Assert.Equal(HttpStatusCode.OK, posted.StatusCode);
    }

    private async Task<Product> NewProduct(decimal price)
    {
        using var result = await Send(fixture.Admin, HttpMethod.Post, "/api/products",
            new { name = "Produkt prove", sku = $"inv-{Guid.NewGuid():N}", salePrice = price });
        Assert.Equal(HttpStatusCode.Created, result.StatusCode);
        return (await result.Content.ReadFromJsonAsync<Product>())!;
    }

    private async Task<Supplier> NewSupplier()
    {
        using var result = await Send(fixture.Admin, HttpMethod.Post, "/api/suppliers", new { name = "Furnitor prove" });
        Assert.Equal(HttpStatusCode.Created, result.StatusCode);
        return (await result.Content.ReadFromJsonAsync<Supplier>())!;
    }

    private async Task<Customer> NewCustomer()
    {
        using var result = await Send(fixture.Admin, HttpMethod.Post, "/api/customers", new { name = "Klient prove" });
        Assert.Equal(HttpStatusCode.Created, result.StatusCode);
        return (await result.Content.ReadFromJsonAsync<Customer>())!;
    }

    private async Task<Product> ReadProduct(int id) => (await fixture.Admin.GetFromJsonAsync<Product>($"/api/products/{id}"))!;
}
