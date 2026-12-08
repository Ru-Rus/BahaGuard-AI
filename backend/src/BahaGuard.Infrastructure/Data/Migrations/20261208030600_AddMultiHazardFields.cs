using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BahaGuard.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddMultiHazardFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "HazardType",
                table: "FloodReports",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "Flood");

            migrationBuilder.AddColumn<string>(
                name: "SeverityLevel",
                table: "FloodReports",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Moderate");

            migrationBuilder.AddColumn<string>(
                name: "FireAlarmLevel",
                table: "FloodReports",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "Magnitude",
                table: "FloodReports",
                type: "float",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsRoadBlocked",
                table: "FloodReports",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "SourceTier",
                table: "FloodReports",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "CitizenReport");

            migrationBuilder.AddColumn<string>(
                name: "SourceName",
                table: "FloodReports",
                type: "nvarchar(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SourceDomain",
                table: "FloodReports",
                type: "nvarchar(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SourceUrl",
                table: "FloodReports",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "CorroborationCount",
                table: "FloodReports",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<bool>(
                name: "IsTrending",
                table: "FloodReports",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "TrendScore",
                table: "FloodReports",
                type: "decimal(5,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "LastCorroboratedAt",
                table: "FloodReports",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_FloodReports_HazardType_Status_ExpiresAt",
                table: "FloodReports",
                columns: new[] { "HazardType", "Status", "ExpiresAt" });

            migrationBuilder.CreateIndex(
                name: "IX_FloodReports_SourceTier_Status",
                table: "FloodReports",
                columns: new[] { "SourceTier", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_FloodReports_IsTrending_TrendScore",
                table: "FloodReports",
                columns: new[] { "IsTrending", "TrendScore" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_FloodReports_HazardType_Status_ExpiresAt",
                table: "FloodReports");

            migrationBuilder.DropIndex(
                name: "IX_FloodReports_SourceTier_Status",
                table: "FloodReports");

            migrationBuilder.DropIndex(
                name: "IX_FloodReports_IsTrending_TrendScore",
                table: "FloodReports");

            migrationBuilder.DropColumn(name: "HazardType", table: "FloodReports");
            migrationBuilder.DropColumn(name: "SeverityLevel", table: "FloodReports");
            migrationBuilder.DropColumn(name: "FireAlarmLevel", table: "FloodReports");
            migrationBuilder.DropColumn(name: "Magnitude", table: "FloodReports");
            migrationBuilder.DropColumn(name: "IsRoadBlocked", table: "FloodReports");
            migrationBuilder.DropColumn(name: "SourceTier", table: "FloodReports");
            migrationBuilder.DropColumn(name: "SourceName", table: "FloodReports");
            migrationBuilder.DropColumn(name: "SourceDomain", table: "FloodReports");
            migrationBuilder.DropColumn(name: "SourceUrl", table: "FloodReports");
            migrationBuilder.DropColumn(name: "CorroborationCount", table: "FloodReports");
            migrationBuilder.DropColumn(name: "IsTrending", table: "FloodReports");
            migrationBuilder.DropColumn(name: "TrendScore", table: "FloodReports");
            migrationBuilder.DropColumn(name: "LastCorroboratedAt", table: "FloodReports");
        }
    }
}
