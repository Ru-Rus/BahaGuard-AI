using System.Text;
using BahaGuard.Api.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BahaGuard.UnitTests;

public class SecurityHardeningTests
{
    [Fact]
    public void ImageUploadValidator_ShouldAcceptValidJpegPngAndWebpSignatures()
    {
        using var jpeg = new MemoryStream([0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10]);
        Assert.True(ImageUploadValidator.HasValidImageSignature(jpeg));
        Assert.Equal(0, jpeg.Position);

        using var png = new MemoryStream([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00]);
        Assert.True(ImageUploadValidator.HasValidImageSignature(png));
        Assert.Equal(0, png.Position);

        using var webp = new MemoryStream([0x52, 0x49, 0x46, 0x46, 0x24, 0x00, 0x00, 0x00, 0x57, 0x45, 0x42, 0x50]);
        Assert.True(ImageUploadValidator.HasValidImageSignature(webp));
        Assert.Equal(0, webp.Position);
    }

    [Fact]
    public void ImageUploadValidator_ShouldRejectSpoofedTextOrScriptPayloads()
    {
        using var html = new MemoryStream(Encoding.UTF8.GetBytes("<script>alert(1)</script>"));
        Assert.False(ImageUploadValidator.HasValidImageSignature(html));

        using var empty = new MemoryStream();
        Assert.False(ImageUploadValidator.HasValidImageSignature(empty));
    }

    [Fact]
    public async Task AdminApiKeyAttribute_WhenConfigured_ShouldEnforceConstantTimeHeaderCheck()
    {
        var filter = new AdminApiKeyAttribute();
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Admin:ApiKey"] = "super-secret-prod-key" })
            .Build();

        // 1. Missing header -> 401
        var missingCtx = BuildContext(config, headerValue: null);
        bool nextCalled = false;
        await filter.OnActionExecutionAsync(missingCtx, () =>
        {
            nextCalled = true;
            return Task.FromResult(new ActionExecutedContext(missingCtx, [], new object()));
        });
        Assert.False(nextCalled);
        var missingResult = Assert.IsType<ObjectResult>(missingCtx.Result);
        Assert.Equal(StatusCodes.Status401Unauthorized, missingResult.StatusCode);

        // 2. Wrong header -> 401
        var wrongCtx = BuildContext(config, headerValue: "wrong-key");
        await filter.OnActionExecutionAsync(wrongCtx, () =>
        {
            nextCalled = true;
            return Task.FromResult(new ActionExecutedContext(wrongCtx, [], new object()));
        });
        Assert.False(nextCalled);
        var wrongResult = Assert.IsType<ObjectResult>(wrongCtx.Result);
        Assert.Equal(StatusCodes.Status401Unauthorized, wrongResult.StatusCode);

        // 3. Correct header -> allowed
        var validCtx = BuildContext(config, headerValue: "super-secret-prod-key");
        await filter.OnActionExecutionAsync(validCtx, () =>
        {
            nextCalled = true;
            return Task.FromResult(new ActionExecutedContext(validCtx, [], new object()));
        });
        Assert.True(nextCalled);
        Assert.Null(validCtx.Result);
    }

    [Fact]
    public async Task AdminApiKeyAttribute_WhenUnconfigured_ShouldAllowDevRequests()
    {
        var filter = new AdminApiKeyAttribute();
        var emptyConfig = new ConfigurationBuilder().Build();
        var ctx = BuildContext(emptyConfig, headerValue: null);

        bool nextCalled = false;
        await filter.OnActionExecutionAsync(ctx, () =>
        {
            nextCalled = true;
            return Task.FromResult(new ActionExecutedContext(ctx, [], new object()));
        });

        Assert.True(nextCalled);
        Assert.Null(ctx.Result);
    }

    private static ActionExecutingContext BuildContext(IConfiguration config, string? headerValue)
    {
        var services = new ServiceCollection()
            .AddSingleton<IConfiguration>(config)
            .BuildServiceProvider();

        var httpContext = new DefaultHttpContext { RequestServices = services };
        if (headerValue != null)
        {
            httpContext.Request.Headers[AdminApiKeyAttribute.HeaderName] = headerValue;
        }

        var actionContext = new ActionContext(httpContext, new RouteData(), new ActionDescriptor());
        return new ActionExecutingContext(actionContext, [], new Dictionary<string, object?>(), new object());
    }
}
