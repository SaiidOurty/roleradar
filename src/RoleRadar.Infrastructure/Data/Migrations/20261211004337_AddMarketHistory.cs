using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RoleRadar.Infrastructure.Data.Migrations;

/// <inheritdoc />
public partial class _20261211004337_AddMarketHistory : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "market_days",
            columns: table => new
            {
                Day = table.Column<DateOnly>(type: "date", nullable: false),
                Category = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                Backfilled = table.Column<bool>(type: "boolean", nullable: false),
                LiveAdverts = table.Column<int>(type: "integer", nullable: false),
                LiveRoles = table.Column<int>(type: "integer", nullable: false),
                NewRoles = table.Column<int>(type: "integer", nullable: false),
                RepostedRoles = table.Column<int>(type: "integer", nullable: false),
                MultiAgencyRoles = table.Column<int>(type: "integer", nullable: false),
                DuplicateShare = table.Column<double>(type: "double precision", nullable: false),
                AgencyShare = table.Column<double>(type: "double precision", nullable: false),
                HiddenSalaryShare = table.Column<double>(type: "double precision", nullable: false),
                MedianSalary = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                Skills = table.Column<string>(type: "text", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_market_days", x => new { x.Day, x.Category });
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "market_days");
    }
}
