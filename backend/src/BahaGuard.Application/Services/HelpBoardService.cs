using System.Collections.Concurrent;
using BahaGuard.Application.DTOs;
using BahaGuard.Application.Interfaces;

namespace BahaGuard.Application.Services;

public class HelpBoardService : IHelpBoardService
{
    private const int MaxEntries = 300;
    private readonly ConcurrentDictionary<Guid, HelpRequestDto> _store = new();

    private static readonly HashSet<string> ValidCategories = new(StringComparer.OrdinalIgnoreCase)
    {
        "Needs Rescue",
        "Needs Supplies",
        "Offering Shelter",
        "Relief Drive"
    };

    private static readonly HashSet<string> ValidUrgencies = new(StringComparer.OrdinalIgnoreCase)
    {
        "Critical",
        "High",
        "Normal"
    };

    public IReadOnlyList<HelpRequestDto> GetActiveRequests(string? category = null, string? city = null)
    {
        var now = DateTimeOffset.UtcNow;
        PruneExpired(now);

        IEnumerable<HelpRequestDto> query = _store.Values
            .Where(r => r.Status == "Active" && r.ExpiresAtUtc > now);

        if (!string.IsNullOrWhiteSpace(category) && !category.Equals("All", StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(r => r.Category.Equals(category.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(city))
        {
            var cityFilter = city.Trim();
            query = query.Where(r => r.City.Contains(cityFilter, StringComparison.OrdinalIgnoreCase));
        }

        return query
            .OrderByDescending(r => UrgencyRank(r.Urgency))
            .ThenByDescending(r => r.CreatedAtUtc)
            .Take(100)
            .ToList();
    }

    public HelpRequestDto CreateRequest(CreateHelpRequestDto request)
    {
        var now = DateTimeOffset.UtcNow;
        PruneExpired(now);

        var normalizedCategory = ValidCategories.FirstOrDefault(c =>
            c.Equals(request.Category.Trim(), StringComparison.OrdinalIgnoreCase)) ?? "Needs Supplies";

        var normalizedUrgency = ValidUrgencies.FirstOrDefault(u =>
            u.Equals(request.Urgency?.Trim() ?? "Normal", StringComparison.OrdinalIgnoreCase)) ?? "Normal";

        var dto = new HelpRequestDto(
            Id: Guid.NewGuid(),
            Category: normalizedCategory,
            Title: request.Title.Trim(),
            Details: request.Details.Trim(),
            City: request.City.Trim(),
            ContactInfo: string.IsNullOrWhiteSpace(request.ContactInfo) ? null : request.ContactInfo.Trim(),
            Urgency: normalizedUrgency,
            Status: "Active",
            CreatedAtUtc: now,
            ExpiresAtUtc: now.AddHours(24));

        _store[dto.Id] = dto;

        // Enforce memory cap by evicting oldest resolved or oldest entries
        if (_store.Count > MaxEntries)
        {
            var oldest = _store.Values.OrderBy(r => r.CreatedAtUtc).FirstOrDefault();
            if (oldest != null) _store.TryRemove(oldest.Id, out _);
        }

        return dto;
    }

    public HelpRequestDto? ResolveRequest(Guid id)
    {
        if (!_store.TryGetValue(id, out var existing))
        {
            return null;
        }

        var updated = existing with { Status = "Resolved" };
        _store[id] = updated;
        return updated;
    }

    public bool DeleteRequest(Guid id) => _store.TryRemove(id, out _);

    private void PruneExpired(DateTimeOffset now)
    {
        foreach (var kv in _store)
        {
            if (kv.Value.ExpiresAtUtc <= now)
            {
                _store.TryRemove(kv.Key, out _);
            }
        }
    }

    private static int UrgencyRank(string urgency) => urgency.ToLowerInvariant() switch
    {
        "critical" => 3,
        "high" => 2,
        _ => 1
    };
}
