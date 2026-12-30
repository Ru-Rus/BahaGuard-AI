namespace BahaGuard.Infrastructure.Options;

public class AlertWebhookOptions
{
    public const string SectionName = "Alerts";

    public bool Enabled { get; set; } = true;
    public string? DiscordWebhookUrl { get; set; }
    public string? TelegramBotToken { get; set; }
    public string? TelegramChatId { get; set; }
    public int CooldownMinutes { get; set; } = 15;
    public string PublicAppUrl { get; set; } = "https://bahaguard.app";
}
