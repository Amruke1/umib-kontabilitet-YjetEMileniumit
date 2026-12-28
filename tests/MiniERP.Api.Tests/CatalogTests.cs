
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MiniERP.Models;
using MiniERP.Security;
using Npgsql;
using Xunit;
using static MiniERP.Api.Tests.RoleFixture;

namespace MiniERP.Api.Tests;

[Collection("Roles")]
public sealed class CatalogTests(RoleFixture fixture)
{
    [IntegrationFact]
    public async Task Admin_can_create_edit_and_deactivate_catalog_entries()
    {
        var sku = $"qa-{Guid.NewGuid():N}";

        using var addProduct = await Send(
            fixture.Admin,
            HttpMethod.Post,
            "/api/products",
            new
            {
                sku = $" {sku} ",
                name = "  Produkt prove  ",
                salePrice = 9.1234m
            });

        Assert.Equal(HttpStatusCode.Created, addProduct.StatusCode);

        var productPath = addProduct.Headers.Location!.OriginalString;
        var product = await fixture.Admin.GetFromJsonAsync<Product>(productPath);

        Assert.Equal(sku.ToUpperInvariant(), product!.Sku);
        Assert.Equal("Produkt prove", product.Name);
        Assert.Equal(9.1234m, product.SalePrice);
        Assert.Equal(0, product.Stock);

        using var editProduct = await Send(
            fixture.Admin,
            HttpMethod.Put,
            productPath,
            new
            {
                sku,
                name = "Produkt i ndryshuar",
                salePrice = 12.5m,
                active = false,
                stock = 300
            });

        Assert.Equal(HttpStatusCode.OK, editProduct.StatusCode);

        product = await fixture.Admin.GetFromJsonAsync<Product>(productPath);

        Assert.Equal(0, product!.Stock);
        Assert.Equal("Produkt i ndryshuar", product.Name);
        Assert.False(product.Active);

        using var addSupplier = await Send(
            fixture.Admin,
            HttpMethod.Post,
            "/api/suppliers",
            new
            {
                name = "  Furnitor prove  ",
                email = "  qa@example.test  ",
                phone = " "
            });

        Assert.Equal(HttpStatusCode.Created, addSupplier.StatusCode);

        var supplierPath = addSupplier.Headers.Location!.OriginalString;
        var supplier = await fixture.Admin.GetFromJsonAsync<Supplier>(supplierPath);

        Assert.Equal("Furnitor prove", supplier!.Name);
        Assert.Equal("qa@example.test", supplier.Email);
        Assert.Null(supplier.Phone);

        using var editSupplier = await Send(
            fixture.Admin,
            HttpMethod.Put,
            supplierPath,
            new
            {
                name = "Furnitor i ndryshuar",
                phone = "+383 00 000 000",
                active = false
            });

        Assert.Equal(HttpStatusCode.OK, editSupplier.StatusCode);

        supplier = await fixture.Admin.GetFromJsonAsync<Supplier>(supplierPath);

        Assert.Equal("Furnitor i ndryshuar", supplier!.Name);
        Assert.False(supplier.Active);
        Assert.Null(supplier.Email);
    }

    [IntegrationFact]
    public async Task Invalid_fields_and_duplicate_normalized_skus_are_rejected()
    {
        var sku = $"qa-{Guid.NewGuid():N}";

        using var created = await Send(
            fixture.Admin,
            HttpMethod.Post,
            "/api/products",
            new
            {
                name = "Produkt prove",
                sku,
                salePrice = 10
            });

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        using var duplicate = await Send(
            fixture.Admin,
            HttpMethod.Post,
            "/api/products",
            new
            {
                name = "Produkt tjetër",
                sku = sku.ToUpperInvariant(),
                salePrice = 11
            });

        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);

        using var invalid = await Send(
            fixture.Admin,
            HttpMethod.Post,
            "/api/products",
            new
            {
                name = "Produkt tjetër",
                sku = "bad sku",
                salePrice = 0.00015m
            });

        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        using var invalidSupplier = await Send(
            fixture.Admin,
            HttpMethod.Post,
            "/api/suppliers",
            new
            {
                name = "Furnitor prove",
                email = "gabim"
            });

        Assert.Equal(HttpStatusCode.BadRequest, invalidSupplier.StatusCode);
    }

    [IntegrationTheory]
    [InlineData(AppRoles.Salesperson, false, true, false)]
    [InlineData(AppRoles.Warehouse, false, false, false)]
    [InlineData(AppRoles.Accountant, true, true, true)]
    public async Task Catalog_read_permissions_and_financial_fields_are_scoped_by_role(
        string role,
        bool shouldSeeSuppliers,
        bool shouldSeePrice,
        bool shouldSeeCost)
    {
        var sku = $"role-{Guid.NewGuid():N}";

        using var created = await Send(
            fixture.Admin,
            HttpMethod.Post,
            "/api/products",
            new
            {
                name = "Produkt prove",
                sku,
                salePrice = 145.25m
            });

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var path = created.Headers.Location!.OriginalString;
        var account = await fixture.NewUser(role);

        using var client = await fixture.Login(account.UserName);

        var detail = await client.GetFromJsonAsync<JsonElement>(path);
        var list = await client.GetFromJsonAsync<JsonElement>("/api/products");

        var listed = list.EnumerateArray().Single(
            item => item.GetProperty("sku").GetString() == sku.ToUpperInvariant());

        foreach (var product in new[] { detail, listed })
        {
            Assert.True(product.TryGetProperty("stock", out _));

            Assert.Equal(
                shouldSeePrice,
                product.TryGetProperty("salePrice", out _));

            Assert.Equal(
                shouldSeeCost,
                product.TryGetProperty("averageCost", out _));

            Assert.Equal(
                shouldSeeCost,
                product.TryGetProperty("stockValue", out _));
        }

        using var suppliers = await client.GetAsync("/api/suppliers");

        Assert.Equal(
            shouldSeeSuppliers
                ? HttpStatusCode.OK
                : HttpStatusCode.Forbidden,
            suppliers.StatusCode);

        using var deniedProduct = await Send(
            client,
            HttpMethod.Put,
            path,
            new
            {
                name = "I ndaluar",
                sku,
                salePrice = 12
            });

        using var deniedSupplier = await Send(
            client,
            HttpMethod.Post,
            "/api/suppliers",
            new
            {
                name = "I ndaluar"
            });

        Assert.Equal(HttpStatusCode.Forbidden, deniedProduct.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, deniedSupplier.StatusCode);
    }

    [IntegrationFact]
    public async Task Anonymous_catalog_requests_require_login()
    {
        using var client = fixture.Factory.NewClient();

        using var products = await client.GetAsync("/api/products");
        using var suppliers = await client.GetAsync("/api/suppliers");

        Assert.Equal(HttpStatusCode.Unauthorized, products.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, suppliers.StatusCode);
    }

    [IntegrationFact]
    public async Task Schema_preserves_existing_authentication_and_has_the_accounting_baseline()
    {
        await using var db = new NpgsqlConnection(fixture.Connection);
        await db.OpenAsync();

        await using var command = new NpgsqlCommand("""
            SELECT to_regclass('public.customers') IS NOT NULL,
                   to_regclass('auth.users') IS NOT NULL,
                   to_regclass('erp.users') IS NULL,
                   (SELECT count(*)
                    FROM information_schema.tables
                    WHERE table_schema = 'erp'),
                   (SELECT count(*) FROM erp.accounts),
                   to_regclass('erp.document_returns') IS NOT NULL,
                   to_regclass('erp.return_lines') IS NOT NULL
            """, db);

        await using var row = await command.ExecuteReaderAsync();

        Assert.True(await row.ReadAsync());

        Assert.True(row.GetBoolean(0));
        Assert.True(row.GetBoolean(1));
        Assert.True(row.GetBoolean(2));

        // Credit notes and physical inventory counts extend the original ten tables.
        Assert.Equal(13L, row.GetInt64(3));

        // The chart includes the dedicated inventory adjustment account.
        Assert.Equal(15L, row.GetInt64(4));
        Assert.True(row.GetBoolean(5));
        Assert.True(row.GetBoolean(6));

        using var ready = await fixture.Admin.GetAsync("/health/ready");

        Assert.Equal(HttpStatusCode.OK, ready.StatusCode);
    }

    [IntegrationFact]
    public async Task Schema_rejects_overlapping_periods_and_edits_to_posted_journals()
    {
        await using var db = new NpgsqlConnection(fixture.Connection);
        await db.OpenAsync();

        await using var transaction = await db.BeginTransactionAsync();

        await Execute(db, transaction, """
            INSERT INTO erp.periods ("Start", "End")
            VALUES ('2026-01-01', '2026-03-31');

            INSERT INTO erp.periods ("Start", "End")
            VALUES ('2026-04-01', '2026-06-30');
            """);

        await transaction.SaveAsync("periods");

        var overlap = await Assert.ThrowsAsync<PostgresException>(
            () => Execute(db, transaction, """
                INSERT INTO erp.periods ("Start", "End")
                VALUES ('2026-03-31', '2026-04-01')
                """));

        Assert.Equal(
            PostgresErrorCodes.ExclusionViolation,
            overlap.SqlState);

        await transaction.RollbackAsync("periods");

        await Execute(db, transaction, """
            INSERT INTO erp.journals
                ("Date", "Description", "Source", "CreatedBy", "CreatedAt")
            VALUES
                ('2026-01-01', 'Test', 'journal-test', 'test', now());
            """);

        await transaction.SaveAsync("balance");

        var unbalanced = await Assert.ThrowsAsync<PostgresException>(
            () => Execute(
                db,
                transaction,
                "SET CONSTRAINTS ALL IMMEDIATE"));

        Assert.Equal(
            PostgresErrorCodes.CheckViolation,
            unbalanced.SqlState);

        await transaction.RollbackAsync("balance");

        await Execute(db, transaction, """
            INSERT INTO erp.journal_lines
                ("JournalEntryId", "AccountId", "Debit", "Credit")
            SELECT journal."Id",
                   account."Id",
                   CASE
                       WHEN account."Code" = '1000' THEN 5.00
                       ELSE 0
                   END,
                   CASE
                       WHEN account."Code" = '3000' THEN 5.00
                       ELSE 0
                   END
            FROM erp.journals AS journal
            CROSS JOIN erp.accounts AS account
            WHERE journal."Source" = 'journal-test'
              AND account."Code" IN ('1000', '3000');
            """);

        await transaction.CommitAsync();

        await using var later = await db.BeginTransactionAsync();

        var lateLine = await Assert.ThrowsAsync<PostgresException>(
            () => Execute(db, later, """
                INSERT INTO erp.journal_lines
                    ("JournalEntryId", "AccountId", "Debit", "Credit")
                SELECT journal."Id",
                       account."Id",
                       1.00,
                       0
                FROM erp.journals AS journal
                CROSS JOIN erp.accounts AS account
                WHERE journal."Source" = 'journal-test'
                  AND account."Code" = '1000';
                """));

        Assert.Equal(
            PostgresErrorCodes.CheckViolation,
            lateLine.SqlState);
    }

    private static async Task Execute(
        NpgsqlConnection db,
        NpgsqlTransaction transaction,
        string sql)
    {
        await using var command = new NpgsqlCommand(
            sql,
            db,
            transaction);

        await command.ExecuteNonQueryAsync();
    }
}
