using BahaGuard.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace BahaGuard.Application.Interfaces;

public interface IBahaGuardDbContext
{
    DbSet<FloodReport> FloodReports { get; }
    DbSet<IngestedArticle> IngestedArticles { get; }
    DbSet<HelpBoardEntry> HelpBoardEntries { get; }
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
