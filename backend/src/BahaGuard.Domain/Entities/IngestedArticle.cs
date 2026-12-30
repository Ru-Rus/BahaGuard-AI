namespace BahaGuard.Domain.Entities;

/// <summary>
/// Tracks previously polled RSS/official articles by normalized hash so background workers
/// skip duplicate articles across polling cycles and conserve AI extraction quota.
/// </summary>
public class IngestedArticle
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>
    /// SHA-256 hex digest of normalized article URL (or normalized source+title when URL is absent).
    /// </summary>
    public string ArticleHash { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;
    public string SourceName { get; set; } = string.Empty;
    public string? SourceDomain { get; set; }
    public string SourceTier { get; set; } = "AccreditedNews";
    public string? SourceUrl { get; set; }

    public DateTimeOffset PublishedAt { get; set; }
    public DateTimeOffset IngestedAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>
    /// True if the article produced or corroborated an active incident report; false if skipped as non-incident.
    /// </summary>
    public bool WasAccepted { get; set; }

    /// <summary>
    /// Optional ID of the FloodReport created or corroborated by this article.
    /// </summary>
    public Guid? LinkedReportId { get; set; }
}
