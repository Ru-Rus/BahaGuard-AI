namespace BahaGuard.Infrastructure.Options;

public class NewsFeedOptions
{
    public const string SectionName = "NewsFeeds";

    public int PollIntervalMinutes { get; set; } = 60;
    public bool AutoIngestionEnabled { get; set; } = false;
    public double DeduplicationRadiusMeters { get; set; } = 250.0;
    public bool IncludeMockFeedsInDevelopment { get; set; } = true;

    /// <summary>
    /// When true, only articles from Official Philippine Agencies or Accredited News Outlets
    /// in TrustedSources are ingested; unverified blogs and unknown domains are discarded.
    /// </summary>
    public bool EnforceTrustedSourcesOnly { get; set; } = true;

    /// <summary>
    /// Nationwide Philippine multi-hazard RSS feeds (Flood, Fire, Landslide, Earthquake, Roadblock).
    /// </summary>
    public List<string> FeedUrls { get; set; } =
    [
        "https://news.google.com/rss/search?q=flood+OR+baha+Philippines&hl=en-PH&gl=PH&ceid=PH:en",
        "https://news.google.com/rss/search?q=sunog+OR+%22fire+alarm%22+OR+%22task+force+alpha%22+OR+BFP+Philippines&hl=en-PH&gl=PH&ceid=PH:en",
        "https://news.google.com/rss/search?q=landslide+OR+%22pagguho+ng+lupa%22+OR+rockslide+Philippines&hl=en-PH&gl=PH&ceid=PH:en",
        "https://news.google.com/rss/search?q=earthquake+OR+lindol+OR+PHIVOLCS+Philippines&hl=en-PH&gl=PH&ceid=PH:en",
        "https://news.google.com/rss/search?q=%22fallen+tree%22+OR+%22natumbang+puno%22+OR+%22road+closure%22+Philippines&hl=en-PH&gl=PH&ceid=PH:en"
    ];

    /// <summary>
    /// Allowlist of credible Philippine government agencies and accredited news outlets.
    /// </summary>
    public List<TrustedSourceEntry> TrustedSources { get; set; } = TrustedSourceRegistry.CreateDefaultSources();
}
