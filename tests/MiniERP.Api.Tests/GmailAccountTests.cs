using System.Net;
using System.Net.Http.Json;
using MiniERP.Controllers;
using MiniERP.Security;
using Xunit;
using static MiniERP.Api.Tests.RoleFixture;

namespace MiniERP.Api.Tests;

[Collection("Roles")]
public sealed class GmailAccountTests(RoleFixture fixture)
{
    [IntegrationFact]
    public async Task Gmail_aliases_cannot_create_another_business_or_staff_account()
    {
        using var factory = new RoleFactory(fixture.Connection, fixture.BootstrapToken, true);
        using var owner = factory.NewClient();
        var mailbox = "mail" + Guid.NewGuid().ToString("N")[..12];
        var username = mailbox + "@gmail.com";
        var dotted = mailbox[..4] + "." + mailbox[4..];
        var input = new { userName = username, displayName = "Owner", password = fixture.Password };
        using var created = await Send(owner, HttpMethod.Post, "/api/auth/register", input);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        foreach (var alias in new[] { username.ToUpperInvariant(), dotted + "@gmail.com", mailbox + "+tag@gmail.com",
                     dotted + "+tag@googlemail.com" })
        {
            using var outsider = factory.NewClient();
            using var duplicate = await Send(outsider, HttpMethod.Post, "/api/auth/register", input with { userName = alias });
            Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);
            using var duplicateStaff = await Send(fixture.Admin, HttpMethod.Post, "/api/users", new
            { userName = alias, displayName = "Staff", password = fixture.Password, role = AppRoles.Accountant });
            Assert.Equal(HttpStatusCode.BadRequest, duplicateStaff.StatusCode);
        }
        using var logout = await Send(owner, HttpMethod.Post, "/api/auth/logout");
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        using var login = await Send(owner, HttpMethod.Post, "/api/auth/login", new { userName = username, password = fixture.Password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        using var separate = factory.NewClient();
        using var independent = await Send(separate, HttpMethod.Post, "/api/auth/register",
            input with { userName = mailbox + "different@gmail.com" });
        Assert.Equal(HttpStatusCode.Created, independent.StatusCode);
        Assert.Single((await owner.GetFromJsonAsync<UserSummary[]>("/api/users"))!);
    }
}
