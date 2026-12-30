using BahaGuard.Application.Interfaces;
using BahaGuard.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace BahaGuard.Infrastructure.Data;

public class BahaGuardDbContext : DbContext, IBahaGuardDbContext
{
    public BahaGuardDbContext(DbContextOptions<BahaGuardDbContext> options)
        : base(options)
    {
    }

    public DbSet<FloodReport> FloodReports => Set<FloodReport>();
    public DbSet<IngestedArticle> IngestedArticles => Set<IngestedArticle>();
    public DbSet<HelpBoardEntry> HelpBoardEntries => Set<HelpBoardEntry>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<FloodReport>(entity =>
        {
            entity.ToTable("FloodReports");

            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id)
                .HasDefaultValueSql("NEWID()");

            entity.Property(e => e.ReporterAlias)
                .HasMaxLength(50);

            entity.Property(e => e.RawDescription)
                .HasMaxLength(500)
                .IsRequired();

            entity.Property(e => e.ExtractedLocationName)
                .HasMaxLength(200)
                .IsRequired();

            entity.Property(e => e.Barangay)
                .HasMaxLength(100);

            entity.Property(e => e.City)
                .HasMaxLength(100)
                .HasDefaultValue("Manila")
                .IsRequired();

            // SQL Server Spatial column (SRID 4326)
            entity.Property(e => e.Coordinates)
                .HasColumnType("geography")
                .IsRequired();

            entity.Property(e => e.EstimatedDepthInches)
                .IsRequired();

            entity.Property(e => e.DepthCategory)
                .HasMaxLength(30)
                .IsRequired();

            entity.Property(e => e.PassableMotorcycle)
                .IsRequired();

            entity.Property(e => e.PassableSedan)
                .IsRequired();

            entity.Property(e => e.PassableSuvJeepney)
                .IsRequired();

            entity.Property(e => e.AiConfidenceScore)
                .HasColumnType("decimal(3,2)")
                .IsRequired();

            entity.Property(e => e.ImageUrl)
                .HasMaxLength(500);

            entity.Property(e => e.Status)
                .HasMaxLength(20)
                .HasDefaultValue("Active")
                .IsRequired();

            entity.Property(e => e.CreatedAt)
                .HasDefaultValueSql("SYSDATETIMEOFFSET()")
                .IsRequired();

            entity.Property(e => e.ExpiresAt)
                .IsRequired();

            entity.Property(e => e.HazardType)
                .HasMaxLength(30)
                .HasDefaultValue("Flood")
                .IsRequired();

            entity.Property(e => e.SeverityLevel)
                .HasMaxLength(20)
                .HasDefaultValue("Moderate")
                .IsRequired();

            entity.Property(e => e.FireAlarmLevel)
                .HasMaxLength(50);

            entity.Property(e => e.Magnitude);

            entity.Property(e => e.IsRoadBlocked)
                .HasDefaultValue(false)
                .IsRequired();

            entity.Property(e => e.SourceTier)
                .HasMaxLength(30)
                .HasDefaultValue("CitizenReport")
                .IsRequired();

            entity.Property(e => e.SourceName)
                .HasMaxLength(150);

            entity.Property(e => e.SourceDomain)
                .HasMaxLength(150);

            entity.Property(e => e.SourceUrl)
                .HasMaxLength(500);

            entity.Property(e => e.CorroborationCount)
                .HasDefaultValue(1)
                .IsRequired();

            entity.Property(e => e.IsTrending)
                .HasDefaultValue(false)
                .IsRequired();

            entity.Property(e => e.TrendScore)
                .HasColumnType("decimal(5,2)")
                .HasDefaultValue(0m)
                .IsRequired();

            entity.Property(e => e.LastCorroboratedAt);

            // Indexes for multi-hazard filtering, trust tiers, and trending hotspot queries
            entity.HasIndex(e => new { e.HazardType, e.Status, e.ExpiresAt })
                .HasDatabaseName("IX_FloodReports_HazardType_Status_ExpiresAt");

            entity.HasIndex(e => new { e.SourceTier, e.Status })
                .HasDatabaseName("IX_FloodReports_SourceTier_Status");

            entity.HasIndex(e => new { e.IsTrending, e.TrendScore })
                .HasDatabaseName("IX_FloodReports_IsTrending_TrendScore");
        });

        modelBuilder.Entity<IngestedArticle>(entity =>
        {
            entity.ToTable("IngestedArticles");

            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id)
                .HasDefaultValueSql("NEWID()");

            entity.Property(e => e.ArticleHash)
                .HasMaxLength(64)
                .IsRequired();

            entity.Property(e => e.Title)
                .HasMaxLength(300)
                .IsRequired();

            entity.Property(e => e.SourceName)
                .HasMaxLength(150)
                .IsRequired();

            entity.Property(e => e.SourceDomain)
                .HasMaxLength(150);

            entity.Property(e => e.SourceTier)
                .HasMaxLength(30)
                .HasDefaultValue("AccreditedNews")
                .IsRequired();

            entity.Property(e => e.SourceUrl)
                .HasMaxLength(500);

            entity.Property(e => e.PublishedAt)
                .IsRequired();

            entity.Property(e => e.IngestedAt)
                .HasDefaultValueSql("SYSDATETIMEOFFSET()")
                .IsRequired();

            entity.Property(e => e.WasAccepted)
                .HasDefaultValue(false)
                .IsRequired();

            entity.Property(e => e.LinkedReportId);

            entity.HasIndex(e => e.ArticleHash)
                .IsUnique()
                .HasDatabaseName("UX_IngestedArticles_ArticleHash");

            entity.HasIndex(e => e.IngestedAt)
                .HasDatabaseName("IX_IngestedArticles_IngestedAt");
        });

        modelBuilder.Entity<HelpBoardEntry>(entity =>
        {
            entity.ToTable("HelpBoardEntries");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasDefaultValueSql("NEWID()");

            entity.Property(e => e.Category).HasMaxLength(40).IsRequired();
            entity.Property(e => e.Title).HasMaxLength(120).IsRequired();
            entity.Property(e => e.Details).HasMaxLength(500).IsRequired();
            entity.Property(e => e.City).HasMaxLength(80).IsRequired();
            entity.Property(e => e.ContactInfo).HasMaxLength(120);
            entity.Property(e => e.Urgency).HasMaxLength(20).HasDefaultValue("Normal").IsRequired();
            entity.Property(e => e.Status).HasMaxLength(20).HasDefaultValue("Active").IsRequired();
            entity.Property(e => e.CreatedAtUtc).HasDefaultValueSql("SYSDATETIMEOFFSET()").IsRequired();
            entity.Property(e => e.ExpiresAtUtc).IsRequired();

            entity.HasIndex(e => new { e.Status, e.ExpiresAtUtc })
                .HasDatabaseName("IX_HelpBoardEntries_Status_ExpiresAtUtc");
        });
    }
}
