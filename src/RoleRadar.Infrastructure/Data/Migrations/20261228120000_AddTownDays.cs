using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RoleRadar.Infrastructure.Data.Migrations;

/// <summary>
/// One row per town per day with live roles, so a /jobs/in page is offered to search engines only after 14 days at 10 or
/// more roles (round 4, PR 07b). A new table: Down drops it.
/// </summary>
public partial class _20261228120000_AddTownDays : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.CreateTable(
            name: "town_days",
            columns: table => new
            {
                Day = table.Column<DateOnly>(type: "date", nullable: false),
                Town = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                LiveRoles = table.Column<int>(type: "integer", nullable: false),
                RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
            },
            constraints: table => table.PrimaryKey("PK_town_days", x => new { x.Day, x.Town }));

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable(name: "town_days");
}
