using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace EsportsTraining.Integration.Tests.Api;

public sealed class EyeCareDeveloperPreviewRouteTests
{
    [Fact]
    public async Task Route_is_absent_when_developer_preview_is_disabled()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        using var factory = new ApiTestFactory(database.ConnectionString, enabled: false, apiBindAddress: "127.0.0.1");
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        using var response = await client.PostAsync("/api/v1/dev/eye-care/rest-preview", content: null, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Route_is_registered_and_requires_authentication_when_enabled_on_loopback()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        using var factory = new ApiTestFactory(database.ConnectionString, enabled: true, apiBindAddress: "127.0.0.1");
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        using var response = await client.PostAsync("/api/v1/dev/eye-care/rest-preview", content: null, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Enabled_developer_preview_rejects_non_development_environment()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        using var factory = new ApiTestFactory(database.ConnectionString, enabled: true,
            apiBindAddress: "127.0.0.1", environment: "Production");

        var exception = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        Assert.Contains("only available in Development", exception.ToString());
    }

    [Fact]
    public async Task Shorten_route_is_absent_when_developer_preview_is_disabled()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        using var factory = new ApiTestFactory(database.ConnectionString, enabled: false, apiBindAddress: "127.0.0.1");
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        using var response = await client.PostAsync("/api/v1/dev/eye-care/rest-preview/shorten", content: null, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Shorten_route_requires_authentication_when_enabled_on_loopback()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        using var factory = new ApiTestFactory(database.ConnectionString, enabled: true, apiBindAddress: "127.0.0.1");
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        using var response = await client.PostAsync("/api/v1/dev/eye-care/rest-preview/shorten", content: null, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Enabled_developer_preview_rejects_non_loopback_binding()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        using var factory = new ApiTestFactory(database.ConnectionString, enabled: true, apiBindAddress: "0.0.0.0");

        var exception = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        Assert.Contains("requires API_BIND_ADDRESS=127.0.0.1", exception.ToString());
    }

    private sealed class ApiTestFactory(
        string connectionString,
        bool enabled,
        string apiBindAddress,
        string environment = "Development") : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(environment);
            builder.UseSetting("ConnectionStrings:PostgreSQL", connectionString);
            builder.UseSetting("Authentication:Authority", "https://identity.example.invalid");
            builder.UseSetting("Authentication:Audience", "esports-training-api");
            builder.UseSetting("EyeCareTesting:Enabled", enabled.ToString());
            builder.UseSetting("EyeCareTesting:ApiBindAddress", apiBindAddress);
        }
    }
}
