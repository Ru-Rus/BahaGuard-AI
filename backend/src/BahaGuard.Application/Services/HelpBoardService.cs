using BahaGuard.Application.DTOs;
using BahaGuard.Application.Interfaces;
using BahaGuard.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace BahaGuard.Application.Services;

public class HelpBoardService(IBahaGuardDbContext dbContext) : IHelpBoardService
{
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

    public async Task<IReadOnlyList<HelpRequestDto>> GetActiveRequestsAsync(
        string? category = null,
        string? city = null,
        CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;

        var query = dbContext.HelpBoardEntries
            .AsNoTracking()
            .Where(r => r.Status == "Active" && r.ExpiresAtUtc > now);

        if (!string.IsNullOrWhiteSpace(category) && !category.Equals("All", StringComparison.OrdinalIgnoreCase))
        {
            var cat = category.Trim().ToLowerInvariant();
            query = query.Where(r => r.Category.ToLower() == cat);
        }

        if (!string.IsNullOrWhiteSpace(city))
        {
            var cityFilter = city.Trim().ToLowerInvariant();
            query = query.Where(r => r.City.ToLower().Contains(cityFilter));
        }

        var entries = await query.ToListAsync(cancellationToken);

        return entries
            .OrderByDescending(r => UrgencyRank(r.Urgency))
            .ThenByDescending(r => r.CreatedAtUtc)
            .Take(100)
            .Select(MapToDto)
            .ToList();
    }

    public async Task<HelpRequestDto> CreateRequestAsync(
        CreateHelpRequestDto request,
        CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;

        var normalizedCategory = ValidCategories.FirstOrDefault(c =>
            c.Equals(request.Category.Trim(), StringComparison.OrdinalIgnoreCase)) ?? "Needs Supplies";

        var normalizedUrgency = ValidUrgencies.FirstOrDefault(u =>
            u.Equals(request.Urgency?.Trim() ?? "Normal", StringComparison.OrdinalIgnoreCase)) ?? "Normal";

        var entity = new HelpBoardEntry
        {
            Id = Guid.NewGuid(),
            Category = normalizedCategory,
            Title = request.Title.Trim(),
            Details = request.Details.Trim(),
            City = request.City.Trim(),
            ContactInfo = string.IsNullOrWhiteSpace(request.ContactInfo) ? null : request.ContactInfo.Trim(),
            Urgency = normalizedUrgency,
            Status = "Active",
            CreatedAtUtc = now,
            ExpiresAtUtc = now.AddHours(24)
        };

        dbContext.HelpBoardEntries.Add(entity);
        await dbContext.SaveChangesAsync(cancellationToken);

        return MapToDto(entity);
    }

    public async Task<HelpRequestDto?> ResolveRequestAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var entity = await dbContext.HelpBoardEntries
            .FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

        if (entity == null)
        {
            return null;
        }

        entity.Status = "Resolved";
        await dbContext.SaveChangesAsync(cancellationToken);
        return MapToDto(entity);
    }

    public async Task<bool> DeleteRequestAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var entity = await dbContext.HelpBoardEntries
            .FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

        if (entity == null)
        {
            return false;
        }

        dbContext.HelpBoardEntries.Remove(entity);
        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    private static HelpRequestDto MapToDto(HelpBoardEntry e) => new(
        Id: e.Id,
        Category: e.Category,
        Title: e.Title,
        Details: e.Details,
        City: e.City,
        ContactInfo: e.ContactInfo,
        Urgency: e.Urgency,
        Status: e.Status,
        CreatedAtUtc: e.CreatedAtUtc,
        ExpiresAtUtc: e.ExpiresAtUtc);

    private static int UrgencyRank(string urgency) => urgency.ToLowerInvariant() switch
    {
        "critical" => 3,
        "high" => 2,
        _ => 1
    };
}
