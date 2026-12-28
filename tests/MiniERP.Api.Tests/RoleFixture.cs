using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using MiniERP.Controllers;
using Npgsql;
using Xunit;

namespace MiniERP.Api.Tests;

public sealed class IntegrationFactAttribute : FactAttribute
{
    public IntegrationFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(RoleFixture.ConnectionVariable)))
            Skip = "Set MINIERP_TEST_DATABASE_CONNECTION to the dedicated local mini_erp_tests database.";
    }
}

public sealed class IntegrationTheoryAttribute : TheoryAttribute
{
    public IntegrationTheoryAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(RoleFixture.ConnectionVariable)))
            Skip = "Set MINIERP_TEST_DATABASE_CONNECTION to the dedicated local mini_erp_tests database.";
    }
}

public sealed class RoleFactory(string connection, string bootstrapToken, bool allowTesterRegistration = false) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnection"] = connection,
            ["Database:InitializeSchema"] = "true",
            ["Auth:BootstrapToken"] = bootstrapToken,
            ["Auth:AllowTesterRegistration"] = allowTesterRegistration.ToString(),
            ["Logging:LogLevel:Default"] = "Warning"
        }));
    }

    public HttpClient NewClient() => CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = true
    });
}

public sealed class RoleFixture : IAsyncLifetime
{
    public const string ConnectionVariable = "MINIERP_TEST_DATABASE_CONNECTION";
    public string Connection { get; private set; } = string.Empty;
    public string BootstrapToken { get; } = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");
    public string Password { get; } = Guid.NewGuid().ToString("N") + " Aa7!";
    public RoleFactory Factory { get; private set; } = null!;
    public HttpClient Admin { get; private set; } = null!;
    public UserSummary Administrator { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        Connection = Environment.GetEnvironmentVariable(ConnectionVariable) ?? string.Empty;
        if (string.IsNullOrWhiteSpace(Connection)) return;
        var target = new NpgsqlConnectionStringBuilder(Connection);
        if (target.Database != "mini_erp_tests" || target.Host is not ("localhost" or "127.0.0.1"))
            throw new InvalidOperationException("Integration tests reset only the dedicated local database mini_erp_tests.");
        await using (var db = new NpgsqlConnection(Connection))
        {
            await db.OpenAsync();
            await using var reset = new NpgsqlCommand(
                "DROP SCHEMA IF EXISTS erp CASCADE; DROP SCHEMA IF EXISTS auth CASCADE; " +
                "DROP TABLE IF EXISTS public.customers CASCADE;", db);
            await reset.ExecuteNonQueryAsync();
        }
        Factory = new RoleFactory(Connection, BootstrapToken);
        Admin = Factory.NewClient();
        await using (var db = new NpgsqlConnection(Connection))
        {
            await db.OpenAsync();
            foreach (var file in new[] { "erp.sql", "erp-stock-workflow.sql" })
            {
                var schema = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Database", file));
                await using var applySchema = new NpgsqlCommand(schema, db);
                await applySchema.ExecuteNonQueryAsync();
            }
            // Exercise the migration against a populated legacy database, not just an empty schema.
            await using (var seed = new NpgsqlCommand("""
                WITH customer AS (
                    INSERT INTO public.customers(name) VALUES ('Migration test') RETURNING id
                ), product AS (
                    INSERT INTO erp.products ("Sku", "Name", "SalePrice")
                    VALUES ('MIGRATION-TEST', 'Current name', 99) RETURNING "Id"
                )
                INSERT INTO erp.documents ("Kind", "Status", "CustomerId", "PartyName", "Date", "DueDate",
                    "Reference", "LinesJson", "Net", "Vat", "Total")
                SELECT 'sale', 'draft', customer.id, 'Migration test', '2031-01-01', '2031-01-02',
                    'Migration test', jsonb_build_array(jsonb_build_object('ProductId', product."Id",
                    'Sku', 'OLD-SKU', 'Name', 'Historical name', 'Quantity', 2.5, 'UnitPrice', 4.125,
                    'Amount', 10.31))::text, 10.31, 0, 10.31 FROM customer CROSS JOIN product
                """, db))
                await seed.ExecuteNonQueryAsync();
            var migration = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Database", "erp-document-lines.sql"));
            await using (var applyMigration = new NpgsqlCommand(migration, db))
                await applyMigration.ExecuteNonQueryAsync();
            await using (var finalSchema = new NpgsqlCommand(await File.ReadAllTextAsync(
                Path.Combine(AppContext.BaseDirectory, "Database", "erp-final-workflow.sql")), db))
                await finalSchema.ExecuteNonQueryAsync();
            await using (var stockCountSchema = new NpgsqlCommand(await File.ReadAllTextAsync(
                Path.Combine(AppContext.BaseDirectory, "Database", "erp-stock-counts.sql")), db))
                await stockCountSchema.ExecuteNonQueryAsync();
            await using (var verify = new NpgsqlCommand("""
                SELECT count(*) FROM erp.document_lines l JOIN erp.documents d ON d."Id" = l."DocumentId"
                JOIN erp.products p ON p."Id" = l."ProductId"
                WHERE d."Reference" = 'Migration test' AND d."Total" = 10.31 AND l."LineNumber" = 1
                  AND l."Sku" = 'OLD-SKU' AND l."Name" = 'Historical name' AND l."Quantity" = 2.5
                  AND l."UnitPrice" = 4.125 AND l."Amount" = 10.31 AND p."SalePrice" = 99
                """, db))
                Assert.Equal(1L, await verify.ExecuteScalarAsync());
            await using (var clean = new NpgsqlCommand("""
                DELETE FROM erp.document_lines WHERE "DocumentId" IN (SELECT "Id" FROM erp.documents WHERE "Reference" = 'Migration test');
                DELETE FROM erp.documents WHERE "Reference" = 'Migration test';
                DELETE FROM erp.products WHERE "Sku" = 'MIGRATION-TEST';
                DELETE FROM public.customers WHERE name = 'Migration test';
                """, db))
                await clean.ExecuteNonQueryAsync();
        }
        using var setup = await Send(Admin, HttpMethod.Post, "/api/auth/setup", new
        {
            userName = "admin-tests", displayName = "Administrator test", password = Password, setupToken = BootstrapToken
        });
        Assert.Equal(HttpStatusCode.OK, setup.StatusCode);
        Administrator = (await setup.Content.ReadFromJsonAsync<UserSummary>())!;
    }

    public async Task<HttpClient> Login(string userName, string? password = null)
    {
        var client = Factory.NewClient();
        using var response = await Send(client, HttpMethod.Post, "/api/auth/login", new { userName, password = password ?? Password });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return client;
    }

    public async Task<UserSummary> NewUser(string role)
    {
        using var response = await Send(Admin, HttpMethod.Post, "/api/users", new
        {
            userName = "test-" + Guid.NewGuid().ToString("N"), displayName = "Përdorues test", password = Password, role
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<UserSummary>())!;
    }

    public static async Task<HttpResponseMessage> Send(HttpClient client, HttpMethod method, string path,
        object? body = null, bool withCsrf = true)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null) request.Content = JsonContent.Create(body);
        if (withCsrf)
        {
            var csrf = await client.GetFromJsonAsync<CsrfResponse>("/api/auth/csrf");
            request.Headers.Add("X-CSRF-TOKEN", csrf!.Token);
        }
        return await client.SendAsync(request);
    }

    public async Task DisposeAsync()
    {
        Admin?.Dispose();
        if (Factory is not null) await Factory.DisposeAsync();
    }

    private sealed record CsrfResponse(string Token);
}

[CollectionDefinition("Roles", DisableParallelization = true)]
public sealed class RoleCollection : ICollectionFixture<RoleFixture>;
