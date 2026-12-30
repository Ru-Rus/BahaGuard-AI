namespace BahaGuard.Domain.Entities;

public class HelpBoardEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Category { get; set; } = "Needs Supplies";
    public string Title { get; set; } = string.Empty;
    public string Details { get; set; } = string.Empty;
    public string City { get; set; } = string.Empty;
    public string? ContactInfo { get; set; }
    public string Urgency { get; set; } = "Normal";
    public string Status { get; set; } = "Active";
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset ExpiresAtUtc { get; set; } = DateTimeOffset.UtcNow.AddHours(24);
}
