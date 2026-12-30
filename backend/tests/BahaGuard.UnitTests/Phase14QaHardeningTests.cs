using System.Net;
using System.Text.Json;
using BahaGuard.Api.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace BahaGuard.UnitTests;

public class Phase14QaHardeningTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    [Fact]
    public async Task HealthEndpoint_ExposesAdminConsoleTelemetrySchema()
    {
        var client = factory.CreateClient();

        var response = await client.GetAsync("/api/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;

        Assert.Equal("Healthy", root.GetProperty("status").GetString());
        Assert.True(root.TryGetProperty("adminAuthConfigured", out _));
        Assert.True(root.GetProperty("database").TryGetProperty("activeReports", out _));
        Assert.True(root.GetProperty("gemini").TryGetProperty("configured", out _));
        Assert.True(root.GetProperty("gemini").TryGetProperty("model", out _));
    }

    [Theory]
    [InlineData("X-Admin-Api-Key")]
    [InlineData("X-Admin-Key")]
    public async Task AdminApiKeyAttribute_AcceptsCanonicalAndLegacyHeaderNames(string headerName)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ADMIN_API_KEY"] = "super-secret-qa-key" })
            .Build();

        var services = new ServiceCollection()
            .AddSingleton<IConfiguration>(config)
            .BuildServiceProvider();

        var httpContext = new DefaultHttpContext { RequestServices = services };
        httpContext.Request.Headers[headerName] = "super-secret-qa-key";

        var actionContext = new ActionContext(httpContext, new RouteData(), new ActionDescriptor());
        var executingContext = new ActionExecutingContext(actionContext, [], new Dictionary<string, object?>(), new object());

        var executed = false;
        var filter = new AdminApiKeyAttribute();
        await filter.OnActionExecutionAsync(executingContext, () =>
        {
            executed = true;
            return Task.FromResult(new ActionExecutedContext(actionContext, [], new object()));
        });

        Assert.True(executed);
        Assert.Null(executingContext.Result);
    }
}
