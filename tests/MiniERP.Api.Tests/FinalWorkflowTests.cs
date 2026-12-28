using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MiniERP.Controllers;
using MiniERP.Models;
using MiniERP.Security;
using MiniERP.Services;
using Xunit;
using static MiniERP.Api.Tests.RoleFixture;

namespace MiniERP.Api.Tests;

[Collection("Roles")]
public sealed class FinalWorkflowTests(RoleFixture fixture)
{
    private const string Date = "2041-01-15";

    [IntegrationFact]
    public async Task Draft_edits_and_retries_keep_a_single_document_and_reject_stale_changes()
    {
        using var factory = new RoleFactory(fixture.Connection, fixture.BootstrapToken, true);
        using var client = factory.NewClient();
        await Signup(client);
        var product = await Post<Product>(client, "/api/products", new { name = "Product", sku = "QA", salePrice = 20m });
        var supplier = await Post<Supplier>(client, "/api/suppliers", new { name = "Supplier" });
        var input = new { kind = "purchase", requestId = Guid.NewGuid(), partyId = supplier.Id,
            date = Date, dueDate = Date, reference = "Original", draftVersion = 0,
            lines = new[] { new NewInventoryLine(product.Id, 2, 10m) } };
        var original = await Post<InventoryDocumentView>(client, "/api/documents", input);
        var retry = await Post<InventoryDocumentView>(client, "/api/documents", input, HttpStatusCode.OK);
        Assert.Equal(original.Id, retry.Id);
        using var changedRetry = await Send(client, HttpMethod.Post, "/api/documents", input with { reference = "Changed" });
        Assert.Equal(HttpStatusCode.Conflict, changedRetry.StatusCode);
        using var edit = await Send(client, HttpMethod.Put, $"/api/documents/{original.Id}",
            input with { reference = "Updated", lines = new[] { new NewInventoryLine(product.Id, 3, 11m) } });
        Assert.Equal(HttpStatusCode.OK, edit.StatusCode);
        var updated = (await edit.Content.ReadFromJsonAsync<InventoryDocumentView>())!;
        Assert.Equal(33m, updated.Total);
        Assert.Equal(1, updated.DraftVersion);
        using var stale = await Send(client, HttpMethod.Put, $"/api/documents/{original.Id}", input);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Equal(original.Id, (await Post<InventoryDocumentView>(client, "/api/documents", input, HttpStatusCode.OK)).Id);
        await Act(client, original.Id, "confirm");
        using var confirmed = await Send(client, HttpMethod.Put, $"/api/documents/{original.Id}", input with { draftVersion = 1 });
        Assert.Equal(HttpStatusCode.Conflict, confirmed.StatusCode);
        Assert.Single((await client.GetFromJsonAsync<InventoryDocumentView[]>("/api/documents?kind=purchase"))!);
        Assert.Equal(0m, (await client.GetFromJsonAsync<Product>($"/api/products/{product.Id}"))!.Stock);
    }

    [IntegrationFact]
    public async Task Partial_and_full_returns_preserve_invoice_reconcile_vat_and_refund_paid_amounts()
    {
        using var factory = new RoleFactory(fixture.Connection, fixture.BootstrapToken, true);
        using var client = factory.NewClient();
        await Signup(client);
        using var profile = await Send(client, HttpMethod.Put, "/api/business", new { name = "Returns QA", vatNumber = "123456" });
        Assert.Equal(HttpStatusCode.OK, profile.StatusCode);
        var product = await Post<Product>(client, "/api/products", new { name = "Product", sku = "QA", salePrice = 20m });
        var supplier = await Post<Supplier>(client, "/api/suppliers", new { name = "Supplier" });
        var customer = await Post<Customer>(client, "/api/customers", new { name = "Customer" });
        var purchase = await Post<InventoryDocumentView>(client, "/api/documents", Document("purchase", supplier.Id, new(product.Id, 10, 10m, 18)));
        await Act(client, purchase.Id, "confirm"); await Act(client, purchase.Id, "post");
        var sale = await Post<InventoryDocumentView>(client, "/api/documents", Document("sale", customer.Id, new(product.Id, 4, null, 18)));
        await Act(client, sale.Id, "reserve"); await Act(client, sale.Id, "confirm"); await Act(client, sale.Id, "post");
        await Post<Payment>(client, "/api/payments", new { requestId = Guid.NewGuid(), documentId = sale.Id,
            date = Date, amount = 94.4m, method = "bank", reference = "Payment" });
        var partial = new { requestId = Guid.NewGuid(), date = Date, reference = "Partial",
            refundMethod = "bank", lines = new[] { new ReturnItem(product.Id, 1) } };
        var note = await Post<ReturnView>(client, $"/api/documents/{sale.Id}/returns", partial, HttpStatusCode.OK);
        Assert.Equal(23.6m, note.Total);
        Assert.Equal(3.6m, note.Vat);
        Assert.Equal(23.6m, note.Refund);
        Assert.Equal(note.Id, (await Post<ReturnView>(client, $"/api/documents/{sale.Id}/returns", partial, HttpStatusCode.OK)).Id);
        using var changed = await Send(client, HttpMethod.Post, $"/api/documents/{sale.Id}/returns", partial with { reference = "Changed" });
        Assert.Equal(HttpStatusCode.Conflict, changed.StatusCode);
        var settled = (await client.GetFromJsonAsync<PaymentDocument>($"/api/payments/documents/{sale.Id}"))!;
        Assert.Equal(94.4m, settled.Total); Assert.Equal(23.6m, settled.Credited);
        Assert.Equal(70.8m, settled.Paid); Assert.Equal(0m, settled.Balance);
        var stock = (await client.GetFromJsonAsync<Product>($"/api/products/{product.Id}"))!;
        Assert.Equal(7m, stock.Stock); Assert.Equal(70m, stock.StockValue);
        var report = await client.GetFromJsonAsync<JsonElement>($"/api/accounting/reports?from={Date}&to={Date}");
        Assert.Equal(10.8m, report.GetProperty("vat").GetProperty("outputVat").GetDecimal());
        Assert.Equal(18m, report.GetProperty("vat").GetProperty("inputVat").GetDecimal());
        Assert.Equal(0m, report.GetProperty("vat").GetProperty("difference").GetDecimal());
        Assert.Equal(0m, report.GetProperty("receivables").GetProperty("difference").GetDecimal());
        Assert.Equal(0m, report.GetProperty("payables").GetProperty("difference").GetDecimal());
        using var tooMany = await Send(client, HttpMethod.Post, $"/api/documents/{sale.Id}/returns", partial with
        { requestId = Guid.NewGuid(), lines = new[] { new ReturnItem(product.Id, 4) } });
        Assert.Equal(HttpStatusCode.Conflict, tooMany.StatusCode);
        var final = await Post<ReturnView>(client, $"/api/documents/{sale.Id}/returns", partial with
        { requestId = Guid.NewGuid(), reference = "Remaining", lines = new[] { new ReturnItem(product.Id, 3) } }, HttpStatusCode.OK);
        Assert.Equal(70.8m, final.Refund);
        await Post<ReturnView>(client, $"/api/documents/{purchase.Id}/returns", partial with
        { requestId = Guid.NewGuid(), reference = "Supplier partial", lines = new[] { new ReturnItem(product.Id, 2) } }, HttpStatusCode.OK);
        await Post<ReturnView>(client, $"/api/documents/{purchase.Id}/returns", partial with
        { requestId = Guid.NewGuid(), reference = "Supplier full", lines = new[] { new ReturnItem(product.Id, 8) } }, HttpStatusCode.OK);
        var after = (await client.GetFromJsonAsync<InventoryDocumentView>($"/api/documents/{sale.Id}"))!;
        Assert.Equal(94.4m, after.Total); Assert.Equal(94.4m, after.Credited); Assert.Equal(0m, after.Paid); Assert.Equal(0m, after.Balance);
        stock = (await client.GetFromJsonAsync<Product>($"/api/products/{product.Id}"))!;
        Assert.Equal(0m, stock.Stock); Assert.Equal(0m, stock.StockValue);
        report = await client.GetFromJsonAsync<JsonElement>($"/api/accounting/reports?from={Date}&to={Date}");
        Assert.Equal(0m, report.GetProperty("vat").GetProperty("outputVat").GetDecimal());
        Assert.Equal(0m, report.GetProperty("vat").GetProperty("inputVat").GetDecimal());
        Assert.Equal(0m, report.GetProperty("balanceSheet").GetProperty("difference").GetDecimal());
        Assert.Equal(0m, report.GetProperty("receivables").GetProperty("total").GetDecimal());
        Assert.Equal(0m, report.GetProperty("payables").GetProperty("total").GetDecimal());
        Assert.Equal(2, (await client.GetFromJsonAsync<ReturnView[]>($"/api/documents/{sale.Id}/returns"))!.Length);
        using var outsider = factory.NewClient();
        await Signup(outsider);
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync($"/api/documents/{sale.Id}/returns")).StatusCode);
    }

    [IntegrationFact]
    public async Task Recovery_code_survives_logout_and_can_only_be_used_once()
    {
        using var factory = new RoleFactory(fixture.Connection, fixture.BootstrapToken, true);
        using var owner = factory.NewClient();
        var account = await Signup(owner);
        var issue = await Post<JsonElement>(owner, "/api/auth/recovery-code", new { currentPassword = fixture.Password }, HttpStatusCode.OK);
        var code = issue.GetProperty("code").GetString()!;
        Assert.Equal(48, code.Length);
        using var logout = await Send(owner, HttpMethod.Post, "/api/auth/logout");
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        var next = Guid.NewGuid().ToString("N");
        var input = new { account.UserName, code, newPassword = next };
        using var wrong = await Send(owner, HttpMethod.Post, "/api/auth/recover", input with { code = new string('0', 48) });
        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        using var reset = await Send(owner, HttpMethod.Post, "/api/auth/recover", input);
        Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);
        using var reuse = await Send(owner, HttpMethod.Post, "/api/auth/recover", input);
        Assert.Equal(HttpStatusCode.BadRequest, reuse.StatusCode);
        using var logged = await Send(owner, HttpMethod.Post, "/api/auth/login", new { account.UserName, password = next });
        Assert.Equal(HttpStatusCode.OK, logged.StatusCode);
        var staff = await Post<UserSummary>(owner, "/api/users", new { userName = Guid.NewGuid().ToString("N"),
            displayName = "Staff", password = fixture.Password, role = AppRoles.Salesperson });
        using var crossWorkspace = await Send(fixture.Admin, HttpMethod.Post, $"/api/users/{staff.Id}/recovery-code", new { currentPassword = fixture.Password });
        Assert.Equal(HttpStatusCode.NotFound, crossWorkspace.StatusCode);
        var staffCode = await Post<JsonElement>(owner, $"/api/users/{staff.Id}/recovery-code", new { currentPassword = next }, HttpStatusCode.OK);
        using var staffClient = factory.NewClient();
        using var staffReset = await Send(staffClient, HttpMethod.Post, "/api/auth/recover", new
        { staff.UserName, code = staffCode.GetProperty("code").GetString(), newPassword = next });
        Assert.Equal(HttpStatusCode.NoContent, staffReset.StatusCode);
    }

    private async Task<UserSummary> Signup(HttpClient client) => await Post<UserSummary>(client, "/api/auth/register",
        new { userName = "qa-" + Guid.NewGuid().ToString("N"), displayName = "QA owner", password = fixture.Password });

    private static object Document(string kind, int partyId, NewInventoryLine line) =>
        new { kind, partyId, date = Date, dueDate = Date, reference = kind, requestId = Guid.NewGuid(), lines = new[] { line } };

    private static async Task<T> Post<T>(HttpClient client, string path, object input, HttpStatusCode expected = HttpStatusCode.Created)
    {
        using var response = await Send(client, HttpMethod.Post, path, input);
        Assert.True(response.StatusCode == expected, $"Expected {expected}, got {response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task Act(HttpClient client, int id, string action)
    {
        using var response = await Send(client, HttpMethod.Post, $"/api/documents/{id}/actions/{action}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
