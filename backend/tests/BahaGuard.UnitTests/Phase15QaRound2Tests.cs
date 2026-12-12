using BahaGuard.Infrastructure.Options;
using Microsoft.Extensions.Configuration;

namespace BahaGuard.UnitTests;

public class Phase15QaRound2Tests
{
    [Fact]
    public void AppSettingsJson_BindsAllFiveNationwideMultiHazardFeeds_AndQuietEfSqlLogging()
    {
        var apiProjectDir = Path.GetFullPath(
            Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "BahaGuard.Api"));
        var appSettingsPath = Path.Combine(apiProjectDir, "appsettings.json");

        Assert.True(File.Exists(appSettingsPath), $"Expected appsettings.json at {appSettingsPath}");

        var config = new ConfigurationBuilder()
            .AddJsonFile(appSettingsPath, optional: false)
            .Build();

        var options = new NewsFeedOptions();
        config.GetSection(NewsFeedOptions.SectionName).Bind(options);

        Assert.True(options.EnforceTrustedSourcesOnly);
        Assert.Equal(5, options.FeedUrls.Count);
        Assert.Contains(options.FeedUrls, u => u.Contains("baha+Philippines", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(options.FeedUrls, u => u.Contains("sunog", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(options.FeedUrls, u => u.Contains("landslide", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(options.FeedUrls, u => u.Contains("PHIVOLCS", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(options.FeedUrls, u => u.Contains("natumbang+puno", StringComparison.OrdinalIgnoreCase));

        var efLogLevel = config["Logging:LogLevel:Microsoft.EntityFrameworkCore.Database.Command"];
        Assert.Equal("Warning", efLogLevel);
    }
}
