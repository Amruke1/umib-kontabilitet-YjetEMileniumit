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

    [IntegrationFact]
    public async Task Relational_lines_preserve_order_and_historical_prices_after_catalog_changes()
    {
        var first = await NewProduct(15m);
        var second = await NewProduct(3m);
        var customer = await NewCustomer();
        var order = await Create(fixture.Admin, Request("sale", customer.Id, TestDate,
            new NewInventoryLine(second.Id, 2, null), new NewInventoryLine(first.Id, 1, null)));
        using var update = await Send(fixture.Admin, HttpMethod.Put, $"/api/products/{second.Id}",
            new { name = "Emër i ri", sku = second.Sku, salePrice = 99m, active = true });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        var loaded = (await fixture.Admin.GetFromJsonAsync<InventoryDocumentView>($"/api/documents/{order.Id}"))!;
        Assert.Equal(new[] { second.Id, first.Id }, loaded.Lines.Select(line => line.ProductId));
        Assert.Equal(second.Name, loaded.Lines[0].Name);
        Assert.Equal(3m, loaded.Lines[0].UnitPrice);
        Assert.Equal(21m, loaded.Total);
        await using var connection = new NpgsqlConnection(fixture.Connection);
        await connection.OpenAsync();
        await using var check = new NpgsqlCommand("""
            SELECT count(*) FROM erp.document_lines WHERE "DocumentId" = @id
            """, connection);
        check.Parameters.AddWithValue("id", order.Id);
        Assert.Equal(2L, await check.ExecuteScalarAsync());
    }

    [IntegrationFact]
    public async Task Payments_settle_documents_and_reverse_without_editing_posted_journals()
    {
        var product = await NewProduct(150m);
        var supplier = await NewSupplier();
        var customer = await NewCustomer();
        var purchase = await Create(fixture.Admin, Request("purchase", supplier.Id, TestDate, new NewInventoryLine(product.Id, 1, 100)));
        await ConfirmAndPost(fixture.Admin, fixture.Admin, purchase.Id);
        var sale = await Create(fixture.Admin, Request("sale", customer.Id, TestDate, new NewInventoryLine(product.Id, 1, null)));
        using var reserve = await Act(fixture.Admin, sale.Id, "reserve");
        Assert.Equal(HttpStatusCode.OK, reserve.StatusCode);
        await ConfirmAndPost(fixture.Admin, fixture.Admin, sale.Id);

        var receipt = new { requestId = Guid.NewGuid(), documentId = sale.Id, date = TestDate, amount = 40m, method = "bank", reference = "Receipt" };
        using var received = await Send(fixture.Admin, HttpMethod.Post, "/api/payments", receipt);
        Assert.Equal(HttpStatusCode.Created, received.StatusCode);
        var receiptPayment = (await received.Content.ReadFromJsonAsync<Payment>())!;
        using var replay = await Send(fixture.Admin, HttpMethod.Post, "/api/payments", receipt);
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        Assert.Equal(receiptPayment.Id, (await replay.Content.ReadFromJsonAsync<Payment>())!.Id);
        using var changed = await Send(fixture.Admin, HttpMethod.Post, "/api/payments", receipt with { amount = 41m });
        Assert.Equal(HttpStatusCode.Conflict, changed.StatusCode);
        using var supplierPayment = await Send(fixture.Admin, HttpMethod.Post, "/api/payments", receipt with
        { requestId = Guid.NewGuid(), documentId = purchase.Id, amount = 30m, reference = "Supplier payment" });
        Assert.Equal(HttpStatusCode.Created, supplierPayment.StatusCode);
        var paid = (await supplierPayment.Content.ReadFromJsonAsync<Payment>())!;
        using var excessive = await Send(fixture.Admin, HttpMethod.Post, "/api/payments", receipt with { requestId = Guid.NewGuid(), amount = 111m });
        Assert.Equal(HttpStatusCode.Conflict, excessive.StatusCode);
        using var fraction = await Send(fixture.Admin, HttpMethod.Post, "/api/payments", receipt with { requestId = Guid.NewGuid(), amount = 1.001m });
        Assert.Equal(HttpStatusCode.BadRequest, fraction.StatusCode);

        var sales = (await fixture.Admin.GetFromJsonAsync<PaymentDocument[]>("/api/payments/documents?kind=sale"))!;
        Assert.Equal(110m, sales.Single(d => d.Id == sale.Id).Balance);
        var purchases = (await fixture.Admin.GetFromJsonAsync<PaymentDocument[]>("/api/payments/documents?kind=purchase"))!;
        Assert.Equal(70m, purchases.Single(d => d.Id == purchase.Id).Balance);
        Assert.Equal(0m, (await ReadProduct(product.Id)).StockValue);
        await using var db = new NpgsqlConnection(fixture.Connection);
        await db.OpenAsync();
        await using (var command = new NpgsqlCommand("""
            SELECT a."Code", sum(l."Debit" - l."Credit")
            FROM erp.journal_lines l JOIN erp.accounts a ON a."Id" = l."AccountId"
            JOIN erp.journals j ON j."Id" = l."JournalEntryId"
            WHERE j."Source" = ANY(@sources) GROUP BY a."Code"
            """, db))
        {
            command.Parameters.AddWithValue("sources", new[] { $"document:{purchase.Id}", $"document:{sale.Id}", $"payment:{receiptPayment.Id}", $"payment:{paid.Id}" });
            await using var reader = await command.ExecuteReaderAsync();
            var totals = new Dictionary<string, decimal>();
            while (await reader.ReadAsync()) totals.Add(reader.GetString(0), reader.GetDecimal(1));
            Assert.Equal(10m, totals["1010"]);
            Assert.Equal(110m, totals["1100"]);
            Assert.Equal(-70m, totals["2000"]);
            Assert.Equal(0m, totals["1200"]);
            Assert.Equal(-150m, totals["4000"]);
            Assert.Equal(100m, totals["5000"]);
        }
        var warehouseAccount = await fixture.NewUser(AppRoles.Warehouse);
        using var warehouse = await fixture.Login(warehouseAccount.UserName);
        using var forbidden = await warehouse.GetAsync("/api/payments/documents?kind=sale");
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        using var denied = await Send(warehouse, HttpMethod.Post, "/api/payments", receipt with { requestId = Guid.NewGuid() });
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        using var reversed = await Send(fixture.Admin, HttpMethod.Post, $"/api/payments/{receiptPayment.Id}/reverse", new { date = TestDate });
        Assert.Equal(HttpStatusCode.OK, reversed.StatusCode);
        Assert.True((await reversed.Content.ReadFromJsonAsync<Payment>())!.Reversed);
        using var reversedAgain = await Send(fixture.Admin, HttpMethod.Post, $"/api/payments/{receiptPayment.Id}/reverse", new { date = TestDate });
        Assert.Equal(HttpStatusCode.OK, reversedAgain.StatusCode);
        var after = (await fixture.Admin.GetFromJsonAsync<PaymentDocument[]>("/api/payments/documents?kind=sale"))!;
        Assert.Equal(150m, after.Single(d => d.Id == sale.Id).Balance);
        await using var reversalCheck = new NpgsqlCommand("""
            SELECT count(*) FROM erp.journals WHERE "Source" = @source AND "Sealed"
            """, db);
        reversalCheck.Parameters.AddWithValue("source", $"payment-reversal:{receiptPayment.Id}");
        Assert.Equal(1L, await reversalCheck.ExecuteScalarAsync());
        using var finalPayment = await Send(fixture.Admin, HttpMethod.Post, "/api/payments", receipt with { requestId = Guid.NewGuid(), amount = 150m });
        Assert.Equal(HttpStatusCode.Created, finalPayment.StatusCode);
        var settled = (await fixture.Admin.GetFromJsonAsync<PaymentDocument[]>("/api/payments/documents?kind=sale"))!;
        Assert.Equal(0m, settled.Single(d => d.Id == sale.Id).Balance);
        var draft = await Create(fixture.Admin, Request("sale", customer.Id, TestDate, new NewInventoryLine(product.Id, 1, null)));
        using var invalidDocument = await Send(fixture.Admin, HttpMethod.Post, "/api/payments", receipt with { requestId = Guid.NewGuid(), documentId = draft.Id });
        Assert.Equal(HttpStatusCode.Conflict, invalidDocument.StatusCode);
    }

    [IntegrationFact]
    public async Task Concurrent_payments_cannot_exceed_document_balance()
    {
        var product = await NewProduct(10m);
        var supplier = await NewSupplier();
        var purchase = await Create(fixture.Admin, Request("purchase", supplier.Id, TestDate, new NewInventoryLine(product.Id, 1, 100)));
        await ConfirmAndPost(fixture.Admin, fixture.Admin, purchase.Id);
        var payment = new { requestId = Guid.NewGuid(), documentId = purchase.Id, date = TestDate, amount = 60m, method = "cash", reference = "Concurrent" };
        var results = await Task.WhenAll(
            Send(fixture.Admin, HttpMethod.Post, "/api/payments", payment),
            Send(fixture.Admin, HttpMethod.Post, "/api/payments", payment with { requestId = Guid.NewGuid() }));
        using var first = results[0];
        using var second = results[1];
        Assert.Single(results, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Single(results, r => r.StatusCode == HttpStatusCode.Conflict);
        var history = (await fixture.Admin.GetFromJsonAsync<Payment[]>($"/api/payments/document/{purchase.Id}"))!;
        Assert.Single(history);
        Assert.Equal(60m, history[0].Amount);
    }

    [IntegrationFact]
    public async Task Mixed_vat_posts_net_inventory_and_revenue_and_gross_debts()
    {
        var a = await NewProduct(150m);
        var b = await NewProduct(50m);
        var supplier = await NewSupplier();
        var customer = await NewCustomer();
        var client = fixture.Admin;
        var old = await client.GetFromJsonAsync<JsonElement>("/api/business");
        using var configured = await Send(client, HttpMethod.Put, "/api/business",
            new { name = "TVSH test", vatNumber = "123456789", registrationNumber = "1234", address = "Original address", email = "original@example.com" });
        Assert.Equal(HttpStatusCode.OK, configured.StatusCode);
        try
        {
            using var invalid = await Send(client, HttpMethod.Post, "/api/documents",
                Request("sale", customer.Id, TestDate, new NewInventoryLine(a.Id, 1, null, 17)));
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
            var purchase = await Create(client, Request("purchase", supplier.Id, TestDate,
                new NewInventoryLine(a.Id, 1, 100m, 18), new NewInventoryLine(b.Id, 1, 25m, 8)));
            Assert.Equal(145m, purchase.Total);
            Assert.Equal(20m, purchase.Vat);
            await ConfirmAndPost(client, client, purchase.Id);
            Assert.Equal(100m, (await ReadProduct(a.Id)).StockValue);
            var sale = await Create(client, Request("sale", customer.Id, TestDate,
                new NewInventoryLine(a.Id, 1, null, 18), new NewInventoryLine(b.Id, 1, null, 8)));
            Assert.Equal(200m, sale.Net);
            Assert.Equal(31m, sale.Vat);
            Assert.Equal(231m, sale.Total);
            using var reserve = await Act(client, sale.Id, "reserve");
            Assert.Equal(HttpStatusCode.OK, reserve.StatusCode);
            await ConfirmAndPost(client, client, sale.Id);
            var posted = await client.GetFromJsonAsync<InventoryDocumentView>($"/api/documents/{sale.Id}");
            Assert.Equal(27m, posted!.Lines[0].VatAmount);
            Assert.Equal(4m, posted.Lines[1].VatAmount);
            var seller = Assert.IsType<InvoiceSeller>(posted.Seller);
            Assert.Equal("TVSH test", seller.Name);
            Assert.Equal("Original address", seller.Address);
            Assert.Equal("original@example.com", seller.Email);
            Assert.False(seller.Reconstructed);
            Assert.Equal(0m, posted.Paid);
            Assert.Equal(231m, posted.Balance);
            using var edited = await Send(client, HttpMethod.Put, "/api/business",
                new { name = "Updated TVSH test", vatNumber = "123456789", registrationNumber = "5678", address = "Updated address", email = "" });
            Assert.Equal(HttpStatusCode.OK, edited.StatusCode);
            await using var db = new NpgsqlConnection(fixture.Connection);
            await db.OpenAsync();
            await using var command = new NpgsqlCommand("""
                SELECT a."Code", sum(l."Debit" - l."Credit")
                FROM erp.journal_lines l JOIN erp.accounts a ON a."Id" = l."AccountId"
                JOIN erp.journals j ON j."Id" = l."JournalEntryId"
                WHERE j."Source" = ANY(@sources) GROUP BY a."Code"
                """, db);
            command.Parameters.AddWithValue("sources", new[] { $"document:{purchase.Id}", $"document:{sale.Id}" });
            await using var reader = await command.ExecuteReaderAsync();
            var sums = new Dictionary<string, decimal>();
            while (await reader.ReadAsync()) sums.Add(reader.GetString(0), reader.GetDecimal(1));
            Assert.Equal(20m, sums["1300"]);
            Assert.Equal(-31m, sums["2100"]);
            Assert.Equal(231m, sums["1100"]);
            Assert.Equal(-145m, sums["2000"]);
            Assert.Equal(-200m, sums["4000"]);
            Assert.Equal(125m, sums["5000"]);
            Assert.Equal(0m, sums.Values.Sum());
            using var payment = await Send(client, HttpMethod.Post, "/api/payments",
                new { requestId = Guid.NewGuid(), documentId = sale.Id, date = TestDate,
                    amount = 40m, method = "bank", reference = "VAT receipt" });
            Assert.Equal(HttpStatusCode.Created, payment.StatusCode);
            var partial = (await client.GetFromJsonAsync<InventoryDocumentView>($"/api/documents/{sale.Id}"))!;
            Assert.Equal(seller, partial.Seller);
            Assert.Equal(40m, partial.Paid);
            Assert.Equal(191m, partial.Balance);
            var list = (await client.GetFromJsonAsync<InventoryDocumentView[]>("/api/documents?kind=sale"))!;
            var listed = Assert.Single(list, document => document.Id == sale.Id);
            Assert.Equal(40m, listed.Paid);
            Assert.Equal(191m, listed.Balance);
            var salespersonAccount = await fixture.NewUser(AppRoles.Salesperson);
            using var salesperson = await fixture.Login(salespersonAccount.UserName);
            Assert.Equal(40m, (await salesperson.GetFromJsonAsync<InventoryDocumentView>($"/api/documents/{sale.Id}"))!.Paid);
            var warehouseAccount = await fixture.NewUser(AppRoles.Warehouse);
            using var warehouse = await fixture.Login(warehouseAccount.UserName);
            var hidden = await warehouse.GetFromJsonAsync<JsonElement>($"/api/documents/{sale.Id}");
            Assert.False(hidden.TryGetProperty("seller", out _));
            Assert.False(hidden.TryGetProperty("paid", out _));
            Assert.False(hidden.TryGetProperty("balance", out _));
            using var final = await Send(client, HttpMethod.Post, "/api/payments",
                new { requestId = Guid.NewGuid(), documentId = sale.Id, date = TestDate,
                    amount = 191m, method = "bank", reference = "VAT final receipt" });
            Assert.Equal(HttpStatusCode.Created, final.StatusCode);
            var settled = (await client.GetFromJsonAsync<InventoryDocumentView>($"/api/documents/{sale.Id}"))!;
            Assert.Equal(231m, settled.Paid);
            Assert.Equal(0m, settled.Balance);
        }
        finally
        {
            var profile = old.GetProperty("profile");
            if (profile.ValueKind == JsonValueKind.Null)
            {
                await using var db = new NpgsqlConnection(fixture.Connection);
                await db.OpenAsync();
                await using var cleanup = new NpgsqlCommand(
                    """DELETE FROM auth.business_profile WHERE "Name" IN ('TVSH test','Updated TVSH test') AND "VatNumber" = '123456789' AND "WorkspaceId" = '00000000-0000-0000-0000-000000000000'""", db);
                Assert.Equal(1, await cleanup.ExecuteNonQueryAsync());
            }
            else
            {
                using var reset = await Send(client, HttpMethod.Put, "/api/business", profile);
                Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
            }
        }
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
