using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace BahaGuard.Api.Security;

/// <summary>
/// Protects administrative and manual ingestion endpoints using an API key header (X-Admin-Api-Key)
/// compared in constant time. When no Admin API key is configured (e.g., local Development/Tests),
/// requests are permitted so developer ergonomics remain unaffected.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class AdminApiKeyAttribute : Attribute, IAsyncActionFilter
{
    public const string HeaderName = "X-Admin-Api-Key";
    public const string LegacyHeaderName = "X-Admin-Key";

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var configuration = context.HttpContext.RequestServices.GetRequiredService<IConfiguration>();
        var configuredKey = configuration["Admin:ApiKey"]
            ?? configuration["ADMIN_API_KEY"]
            ?? configuration["Security:AdminApiKey"];

        // If no key is configured, allow request (local development / automated tests)
        if (string.IsNullOrWhiteSpace(configuredKey))
        {
            await next();
            return;
        }

        if (!context.HttpContext.Request.Headers.TryGetValue(HeaderName, out var providedValues) &&
            !context.HttpContext.Request.Headers.TryGetValue(LegacyHeaderName, out providedValues))
        {
            context.Result = BuildUnauthorizedResult("Missing administrative API key header.");
            return;
        }

        var providedKey = providedValues.ToString();
        if (!FixedTimeEqualsUtf8(configuredKey, providedKey))
        {
            context.Result = BuildUnauthorizedResult("Invalid administrative API key.");
            return;
        }

        await next();
    }

    public static bool FixedTimeEqualsUtf8(string expected, string provided)
    {
        var expectedBytes = Encoding.UTF8.GetBytes(expected);
        var providedBytes = Encoding.UTF8.GetBytes(provided);
        return expectedBytes.Length == providedBytes.Length &&
               CryptographicOperations.FixedTimeEquals(expectedBytes, providedBytes);
    }

    private static ObjectResult BuildUnauthorizedResult(string detail)
    {
        var problem = new ProblemDetails
        {
            Type = "https://tools.ietf.org/html/rfc9110#section-15.5.2",
            Title = "Unauthorized",
            Status = StatusCodes.Status401Unauthorized,
            Detail = detail
        };

        return new ObjectResult(problem)
        {
            StatusCode = StatusCodes.Status401Unauthorized,
            ContentTypes = { "application/problem+json" }
        };
    }
}
