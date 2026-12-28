using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MiniERP.Security;
using Xunit;
using static MiniERP.Api.Tests.RoleFixture;

namespace MiniERP.Api.Tests;

[Collection("Roles")]
public sealed class BusinessTests(RoleFixture fixture)
{
    [IntegrationFact]
    public async Task Business_setup_persists_and_only_administrators_can_change_it()
    {
        using var anonymous = fixture.Factory.NewClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/business")).StatusCode);
        using var noCsrf = await Send(fixture.Admin, HttpMethod.Put, "/api/business", new { name = "Rejected" }, false);
        Assert.Equal(HttpStatusCode.BadRequest, noCsrf.StatusCode);
        using var invalid = await Send(fixture.Admin, HttpMethod.Put, "/api/business", new { name = "   " });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        using var invalidEmail = await Send(fixture.Admin, HttpMethod.Put, "/api/business", new { name = "Business", email = "invalid" });
        Assert.Equal(HttpStatusCode.BadRequest, invalidEmail.StatusCode);
        foreach (var email in new string?[] { "", "   ", null })
        {
            using var optional = await Send(fixture.Admin, HttpMethod.Put, "/api/business", new { name = "Business QA", email });
            Assert.Equal(HttpStatusCode.OK, optional.StatusCode);
            Assert.Equal(JsonValueKind.Null, (await optional.Content.ReadFromJsonAsync<JsonElement>())
                .GetProperty("profile").GetProperty("email").ValueKind);
        }

        using var saved = await Send(fixture.Admin, HttpMethod.Put, "/api/business", new
        {
            name = "  Business QA  ", registrationNumber = "12345", email = "office@example.com", phone = " ", address = "Mitrovicë"
        });
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var result = await saved.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("EUR", result.GetProperty("currency").GetString());
        Assert.Equal("Business QA", result.GetProperty("profile").GetProperty("name").GetString());
        Assert.Equal(JsonValueKind.Null, result.GetProperty("profile").GetProperty("phone").ValueKind);

        foreach (var role in new[] { AppRoles.Salesperson, AppRoles.Warehouse, AppRoles.Accountant })
        {
            var staff = await fixture.NewUser(role);
            using var client = await fixture.Login(staff.UserName);
            var profile = await client.GetFromJsonAsync<JsonElement>("/api/business");
            Assert.Equal("Business QA", profile.GetProperty("profile").GetProperty("name").GetString());
            using var forbidden = await Send(client, HttpMethod.Put, "/api/business", new { name = "Must not overwrite" });
            Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        }
        var persisted = await fixture.Admin.GetFromJsonAsync<JsonElement>("/api/business");
        Assert.Equal("Business QA", persisted.GetProperty("profile").GetProperty("name").GetString());
        using var updated = await Send(fixture.Admin, HttpMethod.Put, "/api/business", new { name = "Updated Business" });
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        Assert.Equal(1, (await updated.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("profile").GetProperty("id").GetInt32());
    }
}
