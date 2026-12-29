using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MiniERP.Controllers;
using MiniERP.Models;
using MiniERP.Security;
using MiniERP.Services;
using Npgsql;
using Xunit;
using static MiniERP.Api.Tests.RoleFixture;

namespace MiniERP.Api.Tests;

[Collection("Roles")]
public sealed class ActivityTests(RoleFixture fixture)
{
    [IntegrationFact]
    public async Task Successful_actions_identify_original_actor_target_and_role_without_private_payloads()
    {
        using var factory = new RoleFactory(fixture.Connection, fixture.BootstrapToken, true);
        using var owner = factory.NewClient();
        var admin = await Signup(owner);
        var seller = await CreateStaff(owner, AppRoles.Salesperson);
        using var staff = factory.NewClient();
        using (var login = await Send(staff, HttpMethod.Post, "/api/auth/login", new { seller.UserName, password = fixture.Password }))
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        const string privateCustomerName = "Customer payload not for history";
        var customer = await Post<Customer>(staff, "/api/customers",
            new { name = privateCustomerName, email = "private-customer@example.test", phone = "123456789" });
        using (var edit = await Send(staff, HttpMethod.Put, $"/api/customers/{customer.Id}", new { name = "Changed customer" }))
            Assert.Equal(HttpStatusCode.OK, edit.StatusCode);
        using (var delete = await Send(staff, HttpMethod.Delete, $"/api/customers/{customer.Id}"))
            Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);

        using (var roleChange = await Send(owner, HttpMethod.Put, $"/api/users/{seller.Id}",
            new { displayName = "Renamed staff", role = AppRoles.Warehouse, isActive = true }))
            Assert.Equal(HttpStatusCode.OK, roleChange.StatusCode);

        var page = await Read(owner, $"/api/activity?module=customers&actorId={seller.Id}");
        Assert.Equal(3, page.Entries.Length);
        Assert.Equal(new[] { "delete", "update", "create" }, page.Entries.Select(e => e.Action).ToArray());
        Assert.All(page.Entries, e =>
        {
            Assert.Equal(customer.Id, e.TargetId);
            Assert.Equal(seller.Id, e.ActorId);
            Assert.Equal(seller.UserName, e.ActorName);
            Assert.Equal(AppRoles.Salesperson, e.ActorRole);
            Assert.Equal(DateTimeKind.Utc, e.OccurredAt.Kind);
        });
        Assert.Equal(new[] { 204, 200, 201 }, page.Entries.Select(e => e.StatusCode).ToArray());
        var management = await Read(owner, "/api/activity?module=users");
        Assert.Contains(management.Entries, e => e.Action == "create" && e.TargetId == seller.Id && e.ActorId == admin.Id);
        Assert.Contains(management.Entries, e => e.Action == "update" && e.TargetId == seller.Id && e.ActorRole == AppRoles.Administrator);

        var raw = await owner.GetStringAsync("/api/activity");
        Assert.DoesNotContain(privateCustomerName, raw);
        Assert.DoesNotContain("private-customer@example.test", raw);
        Assert.DoesNotContain("123456789", raw);
        Assert.DoesNotContain(fixture.Password, raw);
    }

    [IntegrationFact]
    public async Task Stock_workflows_log_successful_requests_not_failures_or_reads()
    {
        using var factory = new RoleFactory(fixture.Connection, fixture.BootstrapToken, true);
        using var owner = factory.NewClient();
        var admin = await Signup(owner);
        var product = await Post<ProductResponse>(owner, "/api/products",
            new { name = "Activity product", sku = "ACT-1", salePrice = 10m });
        var input = new { requestId = Guid.NewGuid(), productId = product.Id, date = "2047-01-10",
            expectedStock = 0m, countedStock = 1m, reason = "private warehouse note" };
        var count = await Post<StockCountView>(owner, "/api/stock-counts", input);
        using (var invalid = await Send(owner, HttpMethod.Post, $"/api/stock-counts/{count.Id}/post", new { }))
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        using (var ok = await Send(owner, HttpMethod.Post, $"/api/stock-counts/{count.Id}/post", new { unitCost = 5m }))
            Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        // A successful retry is a separate authenticated request, not another stock adjustment.
        using (var retry = await Send(owner, HttpMethod.Post, $"/api/stock-counts/{count.Id}/post", new { unitCost = 5m }))
            Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
        using (var read = await owner.GetAsync($"/api/stock-counts/{count.Id}"))
            Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        using (var failed = await Send(owner, HttpMethod.Post, "/api/stock-counts",
            new { requestId = Guid.NewGuid(), productId = product.Id, date = "2047-01-10", expectedStock = 0, countedStock = 1, reason = "stale" }))
            Assert.Equal(HttpStatusCode.Conflict, failed.StatusCode);
        var page = await Read(owner, "/api/activity?module=inventory");
        Assert.Equal(new[] { "post-count", "post-count", "create-count" }, page.Entries.Select(e => e.Action).ToArray());
        Assert.All(page.Entries, e => { Assert.Equal(count.Id, e.TargetId); Assert.Equal(admin.Id, e.ActorId); });
        Assert.DoesNotContain("private warehouse note", await owner.GetStringAsync("/api/activity"));
        var history = await owner.GetFromJsonAsync<JsonElement>($"/api/stock-movements?productId={product.Id}");
        Assert.Single(history.EnumerateArray());
    }

    [IntegrationFact]
    public async Task Only_administrators_can_read_their_own_business_history_and_historical_actors()
    {
        using var factory = new RoleFactory(fixture.Connection, fixture.BootstrapToken, true);
        using var first = factory.NewClient();
        using var second = factory.NewClient();
        var firstAdmin = await Signup(first);
        var secondAdmin = await Signup(second);
        await Post<ProductResponse>(first, "/api/products", new { name = "First", sku = "SAME", salePrice = 1m });
        await Post<ProductResponse>(second, "/api/products", new { name = "Second", sku = "SAME", salePrice = 2m });
        var firstProductLog = Assert.Single((await Read(first, "/api/activity?module=products")).Entries);
        var secondProductLog = Assert.Single((await Read(second, "/api/activity?module=products")).Entries);
        Assert.Equal(firstAdmin.Id, firstProductLog.ActorId);
        Assert.Equal(secondAdmin.Id, secondProductLog.ActorId);
        Assert.Empty((await Read(first, $"/api/activity?actorId={secondAdmin.Id}")).Entries);
        Assert.Empty((await Read(second, $"/api/activity?actorId={firstAdmin.Id}")).Entries);
        var actorList = (await first.GetFromJsonAsync<ActivityActorOption[]>("/api/activity/actors"))!;
        Assert.Contains(actorList, a => a.Id == firstAdmin.Id);
        Assert.DoesNotContain(actorList, a => a.Id == secondAdmin.Id);
        Assert.Empty((await Read(fixture.Admin, $"/api/activity?actorId={firstAdmin.Id}")).Entries);
        Assert.Empty((await Read(first, $"/api/activity?actorId={fixture.Administrator.Id}")).Entries);

        using var anon = factory.NewClient();
        foreach (var path in new[] { "/api/activity", "/api/activity/actors" })
        {
            using var response = await anon.GetAsync(path);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
        foreach (var role in new[] { AppRoles.Warehouse, AppRoles.Salesperson, AppRoles.Accountant })
        {
            var account = await CreateStaff(first, role);
            using var client = factory.NewClient();
            using (var login = await Send(client, HttpMethod.Post, "/api/auth/login", new { account.UserName, password = fixture.Password }))
                Assert.Equal(HttpStatusCode.OK, login.StatusCode);
            foreach (var path in new[] { "/api/activity", "/api/activity/actors" })
            {
                using var response = await client.GetAsync(path);
                Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            }
        }
    }

    [IntegrationFact]
    public async Task Authentication_history_records_verified_account_without_password_or_recovery_code()
    {
        using var factory = new RoleFactory(fixture.Connection, fixture.BootstrapToken, true);
        using var owner = factory.NewClient();
        var admin = await Signup(owner);
        using var loginClient = factory.NewClient();
        using (var failed = await Send(loginClient, HttpMethod.Post, "/api/auth/login", new { admin.UserName, password = "incorrect-password" }))
            Assert.Equal(HttpStatusCode.Unauthorized, failed.StatusCode);
        using (var login = await Send(loginClient, HttpMethod.Post, "/api/auth/login", new { admin.UserName, password = fixture.Password }))
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        using var issue = await Send(loginClient, HttpMethod.Post, "/api/auth/recovery-code", new { currentPassword = fixture.Password });
        Assert.Equal(HttpStatusCode.OK, issue.StatusCode);
        var code = (await issue.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString()!;
        using (var logout = await Send(loginClient, HttpMethod.Post, "/api/auth/logout"))
            Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        // Logout revokes all sessions. Reauthenticate to inspect the history.
        using (var login = await Send(owner, HttpMethod.Post, "/api/auth/login", new { admin.UserName, password = fixture.Password }))
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var security = await Read(owner, $"/api/activity?module=security&actorId={admin.Id}");
        Assert.Equal(new[] { "login", "logout", "issue-recovery", "login", "register" }, security.Entries.Select(e => e.Action).ToArray());
        Assert.All(security.Entries, e => Assert.Equal(admin.Id, e.TargetId));
        var raw = await owner.GetStringAsync("/api/activity");
        Assert.DoesNotContain(code, raw);
        Assert.DoesNotContain(fixture.Password, raw);
        Assert.DoesNotContain("incorrect-password", raw);
    }

    [IntegrationFact]
    public async Task Cursor_date_filters_and_append_only_protection_preserve_history()
    {
        using var factory = new RoleFactory(fixture.Connection, fixture.BootstrapToken, true);
        using var owner = factory.NewClient();
        var admin = await Signup(owner);
        await using var db = new NpgsqlConnection(fixture.Connection);
        await db.OpenAsync();
        // Seed only this test's isolated business with a deterministic UTC date and more than one page.
        await using (var seed = new NpgsqlCommand("""
            INSERT INTO auth.activity_events(workspace_id, actor_id, actor_name, actor_role, module, action, target_id, status_code, occurred_at)
            SELECT u."WorkspaceId", u."Id", u."UserName", 'Administrator', 'products', 'create', n, 201,
                '2049-04-02 12:00:00+00'::timestamptz
            FROM auth.users u CROSS JOIN generate_series(1,55) n WHERE u."Id" = @actor
            """, db))
        {
            seed.Parameters.AddWithValue("actor", admin.Id);
            Assert.Equal(55, await seed.ExecuteNonQueryAsync());
        }
        const string path = "/api/activity?module=products&from=2049-04-02&to=2049-04-02";
        var first = await Read(owner, path);
        Assert.Equal(50, first.Entries.Length);
        Assert.Equal(first.Entries[^1].Id, first.NextBeforeId);
        var second = await Read(owner, path + "&beforeId=" + first.NextBeforeId);
        Assert.Equal(5, second.Entries.Length);
        Assert.Null(second.NextBeforeId);
        Assert.True(second.Entries[0].Id < first.Entries[^1].Id);
        Assert.Equal(55, first.Entries.Concat(second.Entries).Select(e => e.Id).Distinct().Count());
        Assert.Empty((await Read(owner, "/api/activity?module=products&from=2049-04-03")).Entries);
        foreach (var invalid in new[] { "?module=unknown", "?actorId=0", "?beforeId=-1", "?from=2049-04-03&to=2049-04-02", "?to=9999-12-31" })
        {
            using var response = await owner.GetAsync("/api/activity" + invalid);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }
        foreach (var sql in new[]
        {
            "UPDATE auth.activity_events SET action = 'delete' WHERE id = @id",
            "DELETE FROM auth.activity_events WHERE id = @id",
            "TRUNCATE auth.activity_events"
        })
        {
            await using var tx = await db.BeginTransactionAsync();
            await using var command = new NpgsqlCommand(sql, db, tx);
            if (sql.Contains("@id")) command.Parameters.AddWithValue("id", first.Entries[0].Id);
            var failure = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());
            Assert.Equal("55000", failure.SqlState);
            await tx.RollbackAsync();
        }
        Assert.Equal(50, (await Read(owner, path)).Entries.Length);
    }

    private async Task<UserSummary> Signup(HttpClient client) =>
        await Post<UserSummary>(client, "/api/auth/register", new
        {
            userName = "audit-owner-" + Guid.NewGuid().ToString("N"), displayName = "Audit Owner", password = fixture.Password
        });
    private async Task<UserSummary> CreateStaff(HttpClient owner, string role) =>
        await Post<UserSummary>(owner, "/api/users", new
        {
            userName = "audit-staff-" + Guid.NewGuid().ToString("N"), displayName = "Audit Staff", password = fixture.Password, role
        });
    private static async Task<T> Post<T>(HttpClient client, string path, object data)
    {
        using var response = await Send(client, HttpMethod.Post, path, data);
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<T>())!;
    }
    private static async Task<ActivityPage> Read(HttpClient client, string path) =>
        (await client.GetFromJsonAsync<ActivityPage>(path))!;
    private sealed record ActivityPage(ActivityEntry[] Entries, long? NextBeforeId);
}
