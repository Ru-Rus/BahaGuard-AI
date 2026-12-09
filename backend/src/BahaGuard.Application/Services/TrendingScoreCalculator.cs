using BahaGuard.Domain.Entities;

namespace BahaGuard.Application.Services;

/// <summary>
/// Computes a dynamic 0–100 trend velocity score and IsTrending flag for active hazard incidents
/// based on corroboration count, source credibility tier, severity, and recency decay.
/// </summary>
public static class TrendingScoreCalculator
{
    public const decimal TrendingScoreThreshold = 60m;

    /// <summary>
    /// Evaluates an incident and returns its computed (TrendScore, IsTrending).
    /// </summary>
    public static (decimal TrendScore, bool IsTrending) Evaluate(FloodReport report, DateTimeOffset? referenceTime = null)
    {
        if (!string.Equals(report.Status, "Active", StringComparison.OrdinalIgnoreCase))
        {
            return (0m, false);
        }

        var now = referenceTime ?? DateTimeOffset.UtcNow;
        var lastActivity = report.LastCorroboratedAt ?? report.CreatedAt;
        var ageMinutes = Math.Max(0, (now - lastActivity).TotalMinutes);

        // 1. Corroboration velocity score (each distinct source or citizen confirmation adds weight)
        int corroborations = Math.Max(1, report.CorroborationCount);
        decimal corroborationPoints = Math.Min(60m, corroborations * 20m);

        // 2. Source credibility tier weight
        decimal sourceTierBonus = (report.SourceTier?.Trim().ToLowerInvariant()) switch
        {
            "officialagency" => 20m,
            "accreditednews" => 12m,
            _ => 0m
        };

        // 3. Severity & impact bonus
        decimal severityBonus = (report.SeverityLevel?.Trim().ToLowerInvariant()) switch
        {
            "critical" => 25m,
            "high" => 15m,
            "moderate" => 5m,
            _ => 0m
        };

        decimal impactBonus = 0m;
        if (report.IsRoadBlocked)
        {
            impactBonus += 8m;
        }
        if (!string.IsNullOrWhiteSpace(report.FireAlarmLevel) &&
            (report.FireAlarmLevel.Contains("3rd", StringComparison.OrdinalIgnoreCase) ||
             report.FireAlarmLevel.Contains("4th", StringComparison.OrdinalIgnoreCase) ||
             report.FireAlarmLevel.Contains("5th", StringComparison.OrdinalIgnoreCase) ||
             report.FireAlarmLevel.Contains("Task Force", StringComparison.OrdinalIgnoreCase) ||
             report.FireAlarmLevel.Contains("General", StringComparison.OrdinalIgnoreCase)))
        {
            impactBonus += 10m;
        }
        if (report.Magnitude >= 5.5)
        {
            impactBonus += 10m;
        }

        // 4. Freshness decay multiplier (older reports cool down automatically)
        decimal decay = ageMinutes switch
        {
            <= 30 => 1.00m,
            <= 60 => 0.90m,
            <= 180 => 0.75m,
            <= 360 => 0.55m,
            _ => 0.35m
        };

        decimal rawScore = (corroborationPoints + sourceTierBonus + severityBonus + impactBonus) * decay;
        decimal clampedScore = Math.Round(Math.Clamp(rawScore, 0m, 100m), 2);

        bool isCredibleSource = report.SourceTier is "OfficialAgency" or "AccreditedNews";
        bool isTrending =
            (isCredibleSource && corroborations >= 2 && ageMinutes <= 180) ||
            (corroborations >= 3 && ageMinutes <= 180) ||
            (clampedScore >= TrendingScoreThreshold && ageMinutes <= 120);

        return (clampedScore, isTrending);
    }

    /// <summary>
    /// Applies the computed TrendScore and IsTrending flag directly to the entity.
    /// Returns true if the report is now trending and was either newly promoted or newly corroborated.
    /// </summary>
    public static bool Apply(FloodReport report, DateTimeOffset? referenceTime = null)
    {
        bool wasTrending = report.IsTrending;
        var (score, isTrending) = Evaluate(report, referenceTime);
        report.TrendScore = score;
        report.IsTrending = isTrending;
        return isTrending && !wasTrending;
    }
}
