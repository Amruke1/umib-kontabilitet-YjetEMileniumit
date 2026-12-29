using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using MiniERP.Security;
using Xunit;

namespace MiniERP.Api.Tests;

public sealed class ResponseHardeningTests
{
    [Fact]
    public async Task Unexpected_errors_return_generic_problem_details_with_security_headers()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
        builder.WebHost.UseTestServer();
        await using var app = builder.Build();
        app.UseResponseHardening();
        app.UseSafeExceptionHandling();
        app.MapGet("/api/failure", (HttpContext _) =>
            Task.FromException(new InvalidOperationException("PRIVATE DATABASE DETAILS")));
        await app.StartAsync();
        using var client = app.GetTestClient();
        using var response = await client.GetAsync("/api/failure");
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("PRIVATE DATABASE DETAILS", body);
        using var problem = JsonDocument.Parse(body);
        Assert.Equal(500, problem.RootElement.GetProperty("status").GetInt32());
        AssertProtected(response);
        Assert.True(response.Headers.CacheControl?.NoStore == true);
    }

    [Fact]
    public async Task Html_and_api_responses_are_not_stored_but_public_assets_keep_cache_policy()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
        builder.WebHost.UseTestServer();
        await using var app = builder.Build();
        app.UseResponseHardening();
        app.MapGet("/", () => Results.Content("<html>Mini ERP</html>", "text/html"));
        app.MapGet("/api/data", () => Results.Json(new { count = 1 }));
        app.MapGet("/assets/app.css", (HttpContext context) =>
        {
            context.Response.Headers.CacheControl = "public, max-age=3600";
            return Results.Text("body {}", "text/css");
        });
        await app.StartAsync();
        using var client = app.GetTestClient();
        foreach (var path in new[] { "/", "/api/data" })
        {
            using var response = await client.GetAsync(path);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            AssertProtected(response);
            Assert.True(response.Headers.CacheControl?.NoStore == true);
        }
        using var asset = await client.GetAsync("/assets/app.css");
        Assert.Equal(HttpStatusCode.OK, asset.StatusCode);
        AssertProtected(asset);
        Assert.True(asset.Headers.CacheControl?.Public == true);
        Assert.Equal(TimeSpan.FromHours(1), asset.Headers.CacheControl?.MaxAge);
        Assert.False(asset.Headers.CacheControl?.NoStore == true);
    }

    internal static void AssertProtected(HttpResponseMessage response)
    {
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal("DENY", Assert.Single(response.Headers.GetValues("X-Frame-Options")));
        Assert.Equal("no-referrer", Assert.Single(response.Headers.GetValues("Referrer-Policy")));
        Assert.Contains("frame-ancestors 'none'", Assert.Single(response.Headers.GetValues("Content-Security-Policy")));
    }
}

[Collection("Roles")]
public sealed class ProtectedApiTests(RoleFixture fixture)
{
    [IntegrationFact]
    public async Task Actual_api_responses_protect_business_data_and_error_responses()
    {
        using var administrator = await fixture.Login(fixture.Administrator.UserName);
        using var anonymous = fixture.Factory.NewClient();
        var employee = await fixture.NewUser(AppRoles.Warehouse);
        using var warehouse = await fixture.Login(employee.UserName);

        using var data = await administrator.GetAsync("/api/customers");
        using var health = await anonymous.GetAsync("/health");
        using var unauthenticated = await anonymous.GetAsync("/api/customers");
        using var forbidden = await warehouse.GetAsync("/api/users");
        using var missingCsrf = await RoleFixture.Send(administrator, HttpMethod.Put, "/api/auth/profile",
            new { displayName = "Must not save without CSRF" }, withCsrf: false);
        Assert.Equal(HttpStatusCode.OK, data.StatusCode);
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unauthenticated.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, missingCsrf.StatusCode);
        foreach (var response in new[] { data, health, unauthenticated, forbidden, missingCsrf })
        {
            ResponseHardeningTests.AssertProtected(response);
            Assert.True(response.Headers.CacheControl?.NoStore == true);
        }
    }
}
