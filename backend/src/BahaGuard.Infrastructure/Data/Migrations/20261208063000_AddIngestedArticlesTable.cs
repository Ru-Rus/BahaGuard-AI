using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BahaGuard.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddIngestedArticlesTable : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "IngestedArticles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWID()"),
                    ArticleHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Title = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    SourceName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    SourceDomain = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    SourceTier = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false, defaultValue: "AccreditedNews"),
                    SourceUrl = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    PublishedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    IngestedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false, defaultValueSql: "SYSDATETIMEOFFSET()"),
                    WasAccepted = table.Column<bool>(type: "bit", nullable: false, defaultValue: false),
                    LinkedReportId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IngestedArticles", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "UX_IngestedArticles_ArticleHash",
                table: "IngestedArticles",
                column: "ArticleHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_IngestedArticles_IngestedAt",
                table: "IngestedArticles",
                column: "IngestedAt");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "IngestedArticles");
        }
    }
}
