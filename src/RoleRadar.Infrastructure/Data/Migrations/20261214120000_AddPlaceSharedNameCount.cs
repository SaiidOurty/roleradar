using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RoleRadar.Infrastructure.Data.Migrations;

/// <summary>
/// How many other places share a located town's name (#42), so those towns can be listed for review. One column with a
/// default of 0: existing rows keep working, and the next poll fills it in (the place rules version changed). Down drops
/// only that column.
/// </summary>
public partial class _20261214120000_AddPlaceSharedNameCount : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "SharesNameWith",
            table: "place_locations",
            type: "integer",
            nullable: false,
            defaultValue: 0);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "SharesNameWith", table: "place_locations");
    }
}
