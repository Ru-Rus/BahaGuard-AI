namespace BahaGuard.Domain.Enums;

/// <summary>
/// Credibility tier classifying the origin of an incident report.
/// </summary>
public enum SourceTier
{
    OfficialAgency = 0,
    AccreditedNews = 1,
    CitizenReport = 2
}
