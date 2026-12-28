using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MiniERP.Controllers;
using MiniERP.Models;
using MiniERP.Services;
using Xunit;
using static MiniERP.Api.Tests.RoleFixture;

namespace MiniERP.Api.Tests;

[Collection("Roles")]
public sealed class PostingChronologyTests(RoleFixture fixture)
{
    private const string D1 = "2045-03-10";
    private const string D2 = "2045-03-20";
    private const string D3 = "2045-03-21";
    private const string D4 = "2045-03-22";
    private const string D5 = "2045-03-23";
    private const string D6 = "2045-03-24";

    [IntegrationFact]
    public async Task Backdated_stock_posts_are_rejected_without_changing_stock_or_journals()
    {
        using var factory = new RoleFactory(fixture.Connection, fixture.BootstrapToken, true);
        using var client = factory.NewClient();
        await Signup(client);
        var product = await Post<Product>(client, "/api/products", new { name = "Laptop", sku = "LAP", salePrice = 20m });
        var other = await Post<Product>(client, "/api/products", new { name = "Mouse", sku = "MOUSE", salePrice = 10m });
        var supplier = await Post<Supplier>(client, "/api/suppliers", new { name = "Supplier" });
        var customer = await Post<Customer>(client, "/api/customers", new { name = "Customer" });

        var receipt = await Draft(client, "purchase", supplier.Id, D2, new(product.Id, 10, 6m));
        await PostDocument(client, receipt.Id);
        var earlySale = await Draft(client, "sale", customer.Id, D1, new(product.Id, 2, null));
        await Action(client, earlySale.Id, "reserve");
        await Action(client, earlySale.Id, "confirm");
        await Action(client, earlySale.Id, "post", HttpStatusCode.Conflict);
        var untouched = await ReadProduct(client, product.Id);
        Assert.Equal(10m, untouched.Stock);
        Assert.Equal(2m, untouched.Reserved);
        Assert.Equal(60m, untouched.StockValue);
        Assert.Equal("ready", (await client.GetFromJsonAsync<InventoryDocumentView>($"/api/documents/{earlySale.Id}"))!.Status);
        var history = (await client.GetFromJsonAsync<StockMovementView[]>($"/api/stock-movements?productId={product.Id}"))!;
        Assert.Single(history);
        Assert.Equal(receipt.Id, history[0].DocumentId);
        var beforeReceipt = await Report(client, D1);
        Assert.Equal(0m, Account(beforeReceipt, "1200"));
        Assert.Equal(0m, Number(beforeReceipt, "receivables", "total"));

        await Action(client, earlySale.Id, "cancel");
        Assert.Equal(0m, (await ReadProduct(client, product.Id)).Reserved);
        var earlyReceipt = await Draft(client, "purchase", supplier.Id, D1, new(product.Id, 1, 5m));
        await Action(client, earlyReceipt.Id, "confirm");
        await Action(client, earlyReceipt.Id, "post", HttpStatusCode.Conflict);
        Assert.Equal(10m, (await ReadProduct(client, product.Id)).Stock);
        var unrelated = await Draft(client, "purchase", supplier.Id, D1, new(other.Id, 1, 5m));
        await PostDocument(client, unrelated.Id);
        Assert.Equal(1m, (await ReadProduct(client, other.Id)).Stock);

        var sameDaySale = await Draft(client, "sale", customer.Id, D2, new(product.Id, 2, null));
        await Action(client, sameDaySale.Id, "reserve");
        await PostDocument(client, sameDaySale.Id);
        var final = await ReadProduct(client, product.Id);
        Assert.Equal(8m, final.Stock);
        Assert.Equal(0m, final.Reserved);
        Assert.Equal(48m, final.StockValue);
        var report = await Report(client, D2);
        Assert.Equal(53m, Account(report, "1200"));
        Assert.Equal(0m, Number(report, "balanceSheet", "difference"));
        Assert.Equal(40m, Number(report, "receivables", "total"));
        Assert.Equal(0m, Number(report, "receivables", "difference"));
    }

    [IntegrationFact]
    public async Task Returns_cannot_precede_later_stock_movements_or_settlement_events()
    {
        using var factory = new RoleFactory(fixture.Connection, fixture.BootstrapToken, true);
        using var client = factory.NewClient();
        await Signup(client);
        var product = await Post<Product>(client, "/api/products", new { name = "Laptop", sku = "LAP", salePrice = 20m });
        var supplier = await Post<Supplier>(client, "/api/suppliers", new { name = "Supplier" });
        var customer = await Post<Customer>(client, "/api/customers", new { name = "Customer" });
        var purchase = await Draft(client, "purchase", supplier.Id, D1, new(product.Id, 10, 5m));
        await PostDocument(client, purchase.Id);
        var sale = await Draft(client, "sale", customer.Id, D1, new(product.Id, 5, null));
        await Action(client, sale.Id, "reserve");
        await PostDocument(client, sale.Id);
        var laterReceipt = await Draft(client, "purchase", supplier.Id, D3, new(product.Id, 2, 5m));
        await PostDocument(client, laterReceipt.Id);
        var input = new { requestId = Guid.NewGuid(), date = D2, reference = "Return",
            lines = new[] { new ReturnItem(product.Id, 1) } };
        var path = $"/api/documents/{sale.Id}/returns";
        await Reject(client, path, input);
        await Post<Payment>(client, "/api/payments", Receipt(sale.Id, D5, 10m));
        // No refund would be required; the date check still applies to the note.
        await Reject(client, path, input with { date = D4 });
        Assert.Empty((await client.GetFromJsonAsync<ReturnView[]>(path))!);
        Assert.Equal(7m, (await ReadProduct(client, product.Id)).Stock);

        var note = await Post<ReturnView>(client, path, input with { date = D6 }, HttpStatusCode.OK);
        Assert.Equal(20m, note.Total);
        Assert.Equal(0m, note.Refund);
        Assert.Equal(8m, (await ReadProduct(client, product.Id)).Stock);
        Assert.Equal(40m, (await ReadProduct(client, product.Id)).StockValue);
        // Payment on the earlier date cannot be inserted before the already posted note.
        await Reject(client, "/api/payments", Receipt(sale.Id, D5, 5m));
        var report = await Report(client, D6);
        Assert.Equal(40m, Account(report, "1200"));
        Assert.Equal(70m, Number(report, "receivables", "total"));
        Assert.Equal(0m, Number(report, "receivables", "difference"));
        Assert.Equal(0m, Number(report, "balanceSheet", "difference"));
        Assert.Single((await client.GetFromJsonAsync<ReturnView[]>(path))!);
    }

    [IntegrationFact]
    public async Task Payment_and_reversal_dates_preserve_historical_balances_and_retries()
    {
        using var factory = new RoleFactory(fixture.Connection, fixture.BootstrapToken, true);
        using var client = factory.NewClient();
        await Signup(client);
        var product = await Post<Product>(client, "/api/products", new { name = "Laptop", sku = "LAP", salePrice = 20m });
        var supplier = await Post<Supplier>(client, "/api/suppliers", new { name = "Supplier" });
        var customer = await Post<Customer>(client, "/api/customers", new { name = "Customer" });
        var purchase = await Draft(client, "purchase", supplier.Id, D1, new(product.Id, 5, 10m));
        await PostDocument(client, purchase.Id);
        var sale = await Draft(client, "sale", customer.Id, D1, new(product.Id, 5, null));
        await Action(client, sale.Id, "reserve");
        await PostDocument(client, sale.Id);
        var first = Receipt(sale.Id, D2, 100m);
        var original = await Post<Payment>(client, "/api/payments", first);
        await Post<Payment>(client, $"/api/payments/{original.Id}/reverse", new { date = D4 }, HttpStatusCode.OK);
        await Reject(client, "/api/payments", Receipt(sale.Id, D3, 100m));

        var beforeReversal = await Report(client, D3);
        Assert.Equal(0m, Number(beforeReversal, "receivables", "total"));
        Assert.Equal(100m, Number(beforeReversal, "cashFlow", "closingCash"));
        var afterReversal = await Report(client, D4);
        Assert.Equal(100m, Number(afterReversal, "receivables", "total"));
        Assert.Equal(0m, Number(afterReversal, "cashFlow", "closingCash"));

        // Same-day posting remains valid. A reversal cannot jump behind a later payment.
        var forty = await Post<Payment>(client, "/api/payments", Receipt(sale.Id, D4, 40m));
        await Post<Payment>(client, "/api/payments", Receipt(sale.Id, D5, 60m));
        await Reject(client, $"/api/payments/{forty.Id}/reverse", new { date = D4 });
        Assert.Equal(0m, (await client.GetFromJsonAsync<PaymentDocument>($"/api/payments/documents/{sale.Id}"))!.Balance);
        Assert.Equal(original.Id, (await Post<Payment>(client, "/api/payments", first, HttpStatusCode.OK)).Id);
        await Post<Payment>(client, $"/api/payments/{forty.Id}/reverse", new { date = D5 }, HttpStatusCode.OK);
        var report = await Report(client, D5);
        Assert.Equal(60m, Number(report, "cashFlow", "closingCash"));
        Assert.Equal(40m, Number(report, "receivables", "total"));
        Assert.Equal(0m, Number(report, "receivables", "difference"));
        Assert.Equal(0m, Number(report, "balanceSheet", "difference"));
    }

    private Task<UserSummary> Signup(HttpClient client) => Post<UserSummary>(client, "/api/auth/register",
        new { userName = "chronology-" + Guid.NewGuid().ToString("N"), displayName = "Chronology QA", password = fixture.Password });

    private static object Receipt(int documentId, string date, decimal amount) =>
        new { requestId = Guid.NewGuid(), documentId, date, amount, method = "bank", reference = "Payment QA" };

    private static Task<InventoryDocumentView> Draft(HttpClient client, string kind, int partyId, string date, NewInventoryLine line) =>
        Post<InventoryDocumentView>(client, "/api/documents",
            new { kind, partyId, date, dueDate = date, reference = kind, requestId = Guid.NewGuid(), lines = new[] { line } });

    private static async Task PostDocument(HttpClient client, int id)
    {
        await Action(client, id, "confirm");
        await Action(client, id, "post");
    }

    private static async Task Action(HttpClient client, int id, string action, HttpStatusCode expected = HttpStatusCode.OK)
    {
        using var response = await Send(client, HttpMethod.Post, $"/api/documents/{id}/actions/{action}");
        Assert.True(response.StatusCode == expected, $"Expected {expected}, got {response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
    }

    private static async Task Reject(HttpClient client, string path, object input)
    {
        using var response = await Send(client, HttpMethod.Post, path, input);
        Assert.True(response.StatusCode == HttpStatusCode.Conflict, $"Expected 409, got {response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
    }

    private static async Task<T> Post<T>(HttpClient client, string path, object input, HttpStatusCode expected = HttpStatusCode.Created)
    {
        using var response = await Send(client, HttpMethod.Post, path, input);
        Assert.True(response.StatusCode == expected, $"Expected {expected}, got {response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<Product> ReadProduct(HttpClient client, int id) =>
        (await client.GetFromJsonAsync<Product>($"/api/products/{id}"))!;

    private static Task<JsonElement> Report(HttpClient client, string end) =>
        client.GetFromJsonAsync<JsonElement>($"/api/accounting/reports?from={D1}&to={end}");

    private static decimal Number(JsonElement report, string section, string field) =>
        report.GetProperty(section).GetProperty(field).GetDecimal();

    private static decimal Account(JsonElement report, string code) =>
        report.GetProperty("balanceSheet").GetProperty("accounts").EnumerateArray()
            .Single(a => a.GetProperty("code").GetString() == code).GetProperty("amount").GetDecimal();
}
