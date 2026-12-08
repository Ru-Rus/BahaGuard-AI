using BahaGuard.Application.DTOs;

namespace BahaGuard.Infrastructure.Options;

/// <summary>
/// Configuration entry for a credible Philippine agency or accredited news publisher.
/// </summary>
public class TrustedSourceEntry
{
    public string Name { get; set; } = string.Empty;
    public string Domain { get; set; } = string.Empty;
    public string Tier { get; set; } = "AccreditedNews";
    public string Category { get; set; } = "National News";
    public List<string> Aliases { get; set; } = [];
}

/// <summary>
/// Evaluates RSS/news items against the configured allowlist of credible Philippine government agencies
/// and accredited news outlets. Blocks unverified blogs, clickbait, and unknown domains before AI processing.
/// </summary>
public static class TrustedSourceRegistry
{
    public static List<TrustedSourceEntry> CreateDefaultSources() =>
    [
        // --- Tier 1: Official Philippine Government & Disaster Agencies ---
        new() { Name = "DOST-PAGASA", Domain = "pagasa.dost.gov.ph", Tier = "OfficialAgency", Category = "Weather & Flood", Aliases = ["pagasa", "dost-pagasa"] },
        new() { Name = "MMDA", Domain = "mmda.gov.ph", Tier = "OfficialAgency", Category = "Traffic & Flood", Aliases = ["mmda", "metropolitan manila development authority"] },
        new() { Name = "DOST-PHIVOLCS", Domain = "phivolcs.dost.gov.ph", Tier = "OfficialAgency", Category = "Earthquake & Volcano", Aliases = ["phivolcs", "dost-phivolcs"] },
        new() { Name = "NDRRMC", Domain = "ndrrmc.gov.ph", Tier = "OfficialAgency", Category = "Disaster Management", Aliases = ["ndrrmc", "ocd"] },
        new() { Name = "Bureau of Fire Protection (BFP)", Domain = "bfp.gov.ph", Tier = "OfficialAgency", Category = "Fire Response", Aliases = ["bfp", "bureau of fire protection"] },
        new() { Name = "Mines and Geosciences Bureau (MGB)", Domain = "mgb.gov.ph", Tier = "OfficialAgency", Category = "Landslide & Geohazard", Aliases = ["mgb", "mines and geosciences bureau"] },
        new() { Name = "DPWH", Domain = "dpwh.gov.ph", Tier = "OfficialAgency", Category = "Road & Bridge Advisories", Aliases = ["dpwh"] },
        new() { Name = "Department of Education (DepEd)", Domain = "deped.gov.ph", Tier = "OfficialAgency", Category = "Government Advisory", Aliases = ["deped"] },
        new() { Name = "Philippine Information Agency (PIA)", Domain = "pia.gov.ph", Tier = "OfficialAgency", Category = "Government Advisory", Aliases = ["pia", "philippine information agency"] },
        new() { Name = "Philippine News Agency (PNA)", Domain = "pna.gov.ph", Tier = "OfficialAgency", Category = "State Wire", Aliases = ["pna", "philippine news agency"] },
        new() { Name = "Official Gazette PH", Domain = "officialgazette.gov.ph", Tier = "OfficialAgency", Category = "Government Advisory", Aliases = ["official gazette"] },

        // --- Tier 2: Accredited Major Philippine News Outlets ---
        new() { Name = "GMA Integrated News", Domain = "gmanetwork.com", Tier = "AccreditedNews", Category = "National News", Aliases = ["gma news", "gma integrated news", "gma network", "gma disaster"] },
        new() { Name = "ABS-CBN News", Domain = "abs-cbn.com", Tier = "AccreditedNews", Category = "National News", Aliases = ["abs-cbn", "abs-cbn news"] },
        new() { Name = "Philippine Daily Inquirer", Domain = "inquirer.net", Tier = "AccreditedNews", Category = "National News", Aliases = ["inquirer", "philippine daily inquirer", "inquirer.net"] },
        new() { Name = "The Philippine Star", Domain = "philstar.com", Tier = "AccreditedNews", Category = "National News", Aliases = ["philstar", "philippine star", "interaksyon"] },
        new() { Name = "Rappler", Domain = "rappler.com", Tier = "AccreditedNews", Category = "National News", Aliases = ["rappler"] },
        new() { Name = "Manila Bulletin", Domain = "mb.com.ph", Tier = "AccreditedNews", Category = "National News", Aliases = ["manila bulletin"] },
        new() { Name = "SunStar Philippines", Domain = "sunstar.com.ph", Tier = "AccreditedNews", Category = "Regional & National News", Aliases = ["sunstar", "sunstar cebu", "sunstar davao", "sunstar baguio"] },
        new() { Name = "The Manila Times", Domain = "manilatimes.net", Tier = "AccreditedNews", Category = "National News", Aliases = ["manila times"] },
        new() { Name = "News5 / TV5", Domain = "tv5.com.ph", Tier = "AccreditedNews", Category = "National News", Aliases = ["news5", "tv5"] }
    ];

    /// <summary>
    /// Attempts to match a NewsAlertItem against the trusted sources registry by publisher domain first,
    /// then article link domain, and finally by exact/known source name alias.
    /// </summary>
    public static TrustedSourceEntry? Match(
        NewsAlertItem item,
        IReadOnlyList<TrustedSourceEntry> trustedSources)
    {
        var publisherDomain = ExtractNormalizedDomain(item.PublisherUrl);
        var linkDomain = ExtractNormalizedDomain(item.Link);

        // Ignore news.google.com as a publisher domain since Google News is only an aggregator redirect
        if (string.Equals(linkDomain, "news.google.com", StringComparison.OrdinalIgnoreCase))
        {
            linkDomain = null;
        }

        var candidateDomain = publisherDomain ?? linkDomain;

        // 1. Strict domain match (handles subdomains like newsinfo.inquirer.net -> inquirer.net)
        if (!string.IsNullOrWhiteSpace(candidateDomain))
        {
            foreach (var entry in trustedSources)
            {
                if (IsDomainMatch(candidateDomain, entry.Domain))
                {
                    return entry;
                }
            }

            // Any official .gov.ph domain is automatically trusted as OfficialAgency
            if (candidateDomain.EndsWith(".gov.ph", StringComparison.OrdinalIgnoreCase))
            {
                return new TrustedSourceEntry
                {
                    Name = string.IsNullOrWhiteSpace(item.Source) ? candidateDomain : item.Source.Trim(),
                    Domain = candidateDomain,
                    Tier = "OfficialAgency",
                    Category = "Philippine Government Agency"
                };
            }

            // If we have a concrete non-aggregator domain and it is NOT in our allowlist, reject immediately!
            return null;
        }

        // 2. Fallback to source name alias match ONLY when no publisher/article domain is present
        var sourceLower = item.Source?.Trim().ToLowerInvariant() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(sourceLower))
        {
            return null;
        }

        foreach (var entry in trustedSources)
        {
            if (sourceLower.Contains(entry.Name.ToLowerInvariant()) ||
                entry.Aliases.Any(a => sourceLower.Contains(a.ToLowerInvariant())))
            {
                return entry;
            }
        }

        return null;
    }

    public static string? ExtractNormalizedDomain(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return null;
        if (Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri) && !string.IsNullOrWhiteSpace(uri.Host))
        {
            var host = uri.Host.ToLowerInvariant();
            return host.StartsWith("www.") ? host[4..] : host;
        }
        return null;
    }

    public static bool IsDomainMatch(string candidateDomain, string allowedDomain)
    {
        if (string.IsNullOrWhiteSpace(candidateDomain) || string.IsNullOrWhiteSpace(allowedDomain))
            return false;

        var candidate = candidateDomain.ToLowerInvariant();
        var allowed = allowedDomain.ToLowerInvariant();

        return candidate == allowed || candidate.EndsWith($".{allowed}", StringComparison.Ordinal);
    }

    public static IReadOnlyList<TrustedSourceDto> ToDtos(IReadOnlyList<TrustedSourceEntry> sources) =>
        sources.Select(s => new TrustedSourceDto(s.Name, s.Domain, s.Tier, s.Category)).ToList();
}
