using System.Collections.Concurrent;
using System.Net.Http.Json;
using BahaGuard.Application.DTOs;
using BahaGuard.Application.Interfaces;
using BahaGuard.Infrastructure.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BahaGuard.Infrastructure.Services;

public class AlertWebhookService(
    HttpClient httpClient,
    IOptions<AlertWebhookOptions> options,
    ILogger<AlertWebhookService> logger) : IAlertWebhookService
{
    private readonly ConcurrentDictionary<Guid, DateTimeOffset> _lastDispatchedUtc = new();

    public async Task NotifyIncidentAsync(
        FloodReportResponseDto report,
        string triggerReason,
        CancellationToken cancellationToken = default)
    {
        var cfg = options.Value;
        if (!cfg.Enabled)
        {
            return;
        }

        var hasDiscord = !string.IsNullOrWhiteSpace(cfg.DiscordWebhookUrl);
        var hasTelegram = !string.IsNullOrWhiteSpace(cfg.TelegramBotToken) && !string.IsNullOrWhiteSpace(cfg.TelegramChatId);
        if (!hasDiscord && !hasTelegram)
        {
            return;
        }

        var now = DateTimeOffset.UtcNow;
        var cooldown = TimeSpan.FromMinutes(Math.Clamp(cfg.CooldownMinutes, 1, 180));

        if (_lastDispatchedUtc.TryGetValue(report.Id, out var previous) && (now - previous) < cooldown)
        {
            return;
        }

        _lastDispatchedUtc[report.Id] = now;
        PruneExpiredCooldowns(now, cooldown);

        var message = BuildAlertText(report, triggerReason, cfg.PublicAppUrl);

        if (hasDiscord)
        {
            await SendDiscordAsync(cfg.DiscordWebhookUrl!, message, cancellationToken);
        }

        if (hasTelegram)
        {
            await SendTelegramAsync(cfg.TelegramBotToken!, cfg.TelegramChatId!, message, cancellationToken);
        }
    }

    internal static string BuildAlertText(FloodReportResponseDto report, string triggerReason, string publicAppUrl)
    {
        var hazard = string.IsNullOrWhiteSpace(report.HazardType) ? "Flood" : report.HazardType;
        var emoji = hazard switch
        {
            "Fire" => "🔥",
            "Landslide" => "⛰️",
            "Earthquake" => "🌋",
            "Roadblock" => "🚧",
            _ => "🌊"
        };

        var location = string.IsNullOrWhiteSpace(report.ExtractedLocationName)
            ? report.City
            : $"{report.ExtractedLocationName}, {report.City}";

        var baseUrl = string.IsNullOrWhiteSpace(publicAppUrl) ? "https://bahaguard.app" : publicAppUrl.TrimEnd('/');
        var deepLink = $"{baseUrl}/?incident={report.Id}";

        var detail = hazard == "Fire" && !string.IsNullOrWhiteSpace(report.FireAlarmLevel)
            ? $"Alarm: {report.FireAlarmLevel}"
            : hazard == "Earthquake" && report.Magnitude.HasValue
                ? $"Magnitude: M{report.Magnitude.Value:0.0}"
                : $"Severity: {report.SeverityLevel} ({report.DepthCategory})";

        return $"{emoji} **BahaGuard AI — {triggerReason}**\n" +
               $"**Hazard:** {hazard} | {detail}\n" +
               $"**Location:** {location}\n" +
               $"**Source:** {report.SourceName ?? report.ReporterAlias ?? "Verified Feed"} ({report.SourceTier})\n" +
               $"**Details:** {report.RawDescription}\n" +
               $"**Live Map:** {deepLink}";
    }

    private async Task SendDiscordAsync(string webhookUrl, string message, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await httpClient.PostAsJsonAsync(
                webhookUrl,
                new { content = message },
                cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Discord alert webhook returned HTTP {StatusCode}.", (int)response.StatusCode);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Failed to dispatch Discord disaster alert webhook.");
        }
    }

    private async Task SendTelegramAsync(string botToken, string chatId, string message, CancellationToken cancellationToken)
    {
        try
        {
            var endpoint = $"https://api.telegram.org/bot{botToken}/sendMessage";
            using var response = await httpClient.PostAsJsonAsync(
                endpoint,
                new
                {
                    chat_id = chatId,
                    text = message.Replace("**", "*"),
                    parse_mode = "Markdown",
                    disable_web_page_preview = false
                },
                cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Telegram alert webhook returned HTTP {StatusCode}.", (int)response.StatusCode);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Failed to dispatch Telegram disaster alert webhook.");
        }
    }

    private void PruneExpiredCooldowns(DateTimeOffset now, TimeSpan cooldown)
    {
        if (_lastDispatchedUtc.Count < 250) return;
        foreach (var kv in _lastDispatchedUtc)
        {
            if ((now - kv.Value) >= cooldown)
            {
                _lastDispatchedUtc.TryRemove(kv.Key, out _);
            }
        }
    }
}
