using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace RoleRadar.Infrastructure.Data.Migrations;

/// <inheritdoc />
public partial class _20261210212245_InitialCreate : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ingestion_runs",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                StartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                FinishedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                Fetched = table.Column<int>(type: "integer", nullable: false),
                Added = table.Column<int>(type: "integer", nullable: false),
                Updated = table.Column<int>(type: "integer", nullable: false),
                Sources = table.Column<string>(type: "text", nullable: false),
                Error = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ingestion_runs", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "listings",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                Source = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                ExternalId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                Title = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                Company = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                PosterType = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                Location = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                SalaryMin = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                SalaryMax = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                SalaryIsPredicted = table.Column<bool>(type: "boolean", nullable: false),
                Description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                Url = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                PostedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                FirstSeenAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                LastSeenAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                TimesSeen = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_listings", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "role_insights",
            columns: table => new
            {
                ClusterKey = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                LikelyEndClient = table.Column<string>(type: "text", nullable: false),
                Sector = table.Column<string>(type: "text", nullable: false),
                TechStack = table.Column<string>(type: "text", nullable: false),
                Seniority = table.Column<string>(type: "text", nullable: false),
                Summary = table.Column<string>(type: "text", nullable: false),
                Concerns = table.Column<string>(type: "text", nullable: false),
                Model = table.Column<string>(type: "text", nullable: false),
                GeneratedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_role_insights", x => x.ClusterKey);
            });

        migrationBuilder.CreateIndex(
            name: "IX_listings_Source_ExternalId",
            table: "listings",
            columns: new[] { "Source", "ExternalId" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ingestion_runs");

        migrationBuilder.DropTable(
            name: "listings");

        migrationBuilder.DropTable(
            name: "role_insights");
    }
}
