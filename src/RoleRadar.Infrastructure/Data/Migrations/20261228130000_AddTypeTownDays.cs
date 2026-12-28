using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RoleRadar.Infrastructure.Data.Migrations;

/// <summary>
/// One row per job type per town per day with live roles, so a /jobs/{type}/in/{town} page is offered to search engines
/// only after 14 days at 10 or more roles (round 4, PR 07c). A new table: Down drops it.
/// </summary>
public partial class _20261228130000_AddTypeTownDays : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.CreateTable(
            name: "type_town_days",
            columns: table => new
            {
                Day = table.Column<DateOnly>(type: "date", nullable: false),
                Category = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                Town = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                LiveRoles = table.Column<int>(type: "integer", nullable: false),
                RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
            },
            constraints: table => table.PrimaryKey("PK_type_town_days", x => new { x.Day, x.Category, x.Town }));

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable(name: "type_town_days");
}
