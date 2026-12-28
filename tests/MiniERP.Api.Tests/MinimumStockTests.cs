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
public sealed class MinimumStockTests(RoleFixture fixture)
{
    private const string Date = "2045-04-01";

    [IntegrationFact]
    public async Task Minimum_stock_migration_preserves_existing_workspace_products()
    {
        // Execute the exact migration operation against an old-style table within a transaction
        // in the dedicated test database. Roll back the temporary schema and all DDL.
        await using var db = new NpgsqlConnection(fixture.Connection);
        await db.OpenAsync();
        await using var tx = await db.BeginTransactionAsync();
        var schema = $"workspace_{Guid.NewGuid():N}";
        await using (var create = new NpgsqlCommand($"""
            CREATE SCHEMA {schema};
            CREATE TABLE {schema}.products ("Id" int PRIMARY KEY, "Name" text NOT NULL);
            INSERT INTO {schema}.products VALUES (1, 'Existing product');
            """, db, tx))
            await create.ExecuteNonQueryAsync();
        var migration = Assert.Single(new AddMinimumStock().UpOperations.OfType<SqlOperation>());
        await using (var apply = new NpgsqlCommand(migration.Sql, db, tx))
            await apply.ExecuteNonQueryAsync();
        await using (var check = new NpgsqlCommand($"""
            SELECT "MinimumStock" FROM {schema}.products WHERE "Id" = 1 AND "Name" = 'Existing product'
            """, db, tx))
            Assert.Equal(0m, (decimal)(await check.ExecuteScalarAsync())!);
        await using (var update = new NpgsqlCommand($"""
            UPDATE {schema}.products SET "MinimumStock" = 2.5 WHERE "Id" = 1
            """, db, tx))
            Assert.Equal(1, await update.ExecuteNonQueryAsync());
        await using (var replay = new NpgsqlCommand(migration.Sql, db, tx))
            await replay.ExecuteNonQueryAsync();
        await using (var check = new NpgsqlCommand($"""
            SELECT "MinimumStock" FROM {schema}.products WHERE "Id" = 1
            """, db, tx))
            Assert.Equal(2.5m, (decimal)(await check.ExecuteScalarAsync())!);
        await tx.RollbackAsync();
    }

    [IntegrationFact]
    public async Task Admin_can_configure_threshold_legacy_edits_preserve_it_and_invalid_values_fail()
    {
        var sku = "minimum-" + Guid.NewGuid().ToString("N");
        var input = new { sku, name = "Threshold QA", salePrice = 10m, minimumStock = 2.125m, active = true };
        var product = await Post<ProductResponse>(fixture.Admin, "/api/products", input);
        Assert.Equal(2.125m, product.MinimumStock);
        Assert.True(product.NeedsRestock);
        var path = $"/api/products/{product.Id}";
        using (var oldClient = await Send(fixture.Admin, HttpMethod.Put, path, new { sku, name = "Updated QA", salePrice = 11m }))
            Assert.Equal(HttpStatusCode.OK, oldClient.StatusCode);
        var preserved = (await fixture.Admin.GetFromJsonAsync<ProductResponse>(path))!;
        Assert.Equal(2.125m, preserved.MinimumStock);
        Assert.True(preserved.NeedsRestock);
        foreach (var value in new[] { -1m, 0.00001m, 10000000000m })
        {
            using var invalid = await Send(fixture.Admin, HttpMethod.Put, path, input with { minimumStock = value });
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        }
        Assert.Equal(2.125m, (await fixture.Admin.GetFromJsonAsync<ProductResponse>(path))!.MinimumStock);
        using (var deactivated = await Send(fixture.Admin, HttpMethod.Put, path, input with { active = false }))
            Assert.Equal(HttpStatusCode.OK, deactivated.StatusCode);
        Assert.False((await fixture.Admin.GetFromJsonAsync<ProductResponse>(path))!.NeedsRestock);
        var legacyNew = await Post<ProductResponse>(fixture.Admin, "/api/products",
            new { sku = sku + "-0", name = "Default threshold", salePrice = 1m });
        Assert.Equal(0m, legacyNew.MinimumStock);
        Assert.True(legacyNew.NeedsRestock);
    }

    [IntegrationFact]
    public async Task Available_stock_including_reservations_drives_alerts_without_leaking_prices()
    {
        using var factory = new RoleFactory(fixture.Connection, fixture.BootstrapToken, true);
        using var owner = factory.NewClient();
        await Signup(owner);
        var product = await Post<ProductResponse>(owner, "/api/products", new { name = "Laptop", sku = "LAP", salePrice = 20m, minimumStock = 2m });
        Assert.True(product.NeedsRestock);
        var supplier = await Post<Supplier>(owner, "/api/suppliers", new { name = "Supplier" });
        var customer = await Post<Customer>(owner, "/api/customers", new { name = "Customer" });
        var purchase = await Draft(owner, "purchase", supplier.Id, new(product.Id, 5, 10m));
        await Action(owner, purchase.Id, "confirm");
        await Action(owner, purchase.Id, "post");
        Assert.False((await Read(owner, product.Id)).NeedsRestock);
        var sale = await Draft(owner, "sale", customer.Id, new(product.Id, 3, null));
        await Action(owner, sale.Id, "reserve");
        var reserved = await Read(owner, product.Id);
        Assert.Equal(5m, reserved.Stock);
        Assert.Equal(3m, reserved.Reserved);
        Assert.True(reserved.NeedsRestock); // Available 2 = threshold 2.

        var staff = await Post<UserSummary>(owner, "/api/users", new
        {
            userName = "warehouse-" + Guid.NewGuid().ToString("N"),
            displayName = "Warehouse QA", password = fixture.Password, role = AppRoles.Warehouse
        });
        using var warehouse = factory.NewClient();
        using (var login = await Send(warehouse, HttpMethod.Post, "/api/auth/login", new { staff.UserName, password = fixture.Password }))
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var visible = await warehouse.GetFromJsonAsync<JsonElement>($"/api/products/{product.Id}");
        Assert.True(visible.GetProperty("needsRestock").GetBoolean());
        Assert.Equal(2m, visible.GetProperty("minimumStock").GetDecimal());
        Assert.False(visible.TryGetProperty("salePrice", out _));
        Assert.False(visible.TryGetProperty("averageCost", out _));
        Assert.False(visible.TryGetProperty("stockValue", out _));
        using (var forbidden = await Send(warehouse, HttpMethod.Put, $"/api/products/{product.Id}",
            new { name = "Laptop", sku = "LAP", salePrice = 20m, minimumStock = 9m }))
            Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

        await Action(owner, sale.Id, "cancel");
        Assert.False((await Read(owner, product.Id)).NeedsRestock);
        var all = await Draft(owner, "sale", customer.Id, new(product.Id, 5, null));
        await Action(owner, all.Id, "reserve");
        await Action(owner, all.Id, "confirm");
        await Action(owner, all.Id, "post");
        var empty = await Read(owner, product.Id);
        Assert.Equal(0m, empty.Stock);
        Assert.Equal(0m, empty.Reserved);
        Assert.True(empty.NeedsRestock);

        using var outsider = factory.NewClient();
        await Signup(outsider);
        Assert.Empty((await outsider.GetFromJsonAsync<ProductResponse[]>("/api/products"))!);
        var separate = await Post<ProductResponse>(outsider, "/api/products",
            new { name = "Other laptop", sku = "LAP", salePrice = 30m, minimumStock = 7m });
        Assert.Equal(7m, separate.MinimumStock);
        Assert.Equal(2m, (await Read(owner, product.Id)).MinimumStock);
    }

    private Task<UserSummary> Signup(HttpClient client) => Post<UserSummary>(client, "/api/auth/register",
        new { userName = "stock-" + Guid.NewGuid().ToString("N"), displayName = "Stock QA", password = fixture.Password });

    private static Task<InventoryDocumentView> Draft(HttpClient client, string kind, int partyId, NewInventoryLine line) =>
        Post<InventoryDocumentView>(client, "/api/documents",
            new { kind, partyId, date = Date, dueDate = Date, reference = kind, requestId = Guid.NewGuid(), lines = new[] { line } });

    private static async Task Action(HttpClient client, int id, string action)
    {
        using var response = await Send(client, HttpMethod.Post, $"/api/documents/{id}/actions/{action}");
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
    }

    private static async Task<T> Post<T>(HttpClient client, string path, object input)
    {
        using var response = await Send(client, HttpMethod.Post, path, input);
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<ProductResponse> Read(HttpClient client, int id) =>
        (await client.GetFromJsonAsync<ProductResponse>($"/api/products/{id}"))!;
}
