using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RoleRadar.Infrastructure.Data.Migrations;

/// <summary>
/// Where each place name in the adverts is (see PlaceLocationService). A new table only: nothing existing changes, and
/// Down drops it again with nothing else lost, since its rows are rebuilt from the adverts by the next poll.
/// </summary>
public partial class _20261213120000_AddPlaceLocations : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "place_locations",
            columns: table => new
            {
                Key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                Latitude = table.Column<double>(type: "double precision", nullable: true),
                Longitude = table.Column<double>(type: "double precision", nullable: true),
                Outcome = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                Version = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                CheckedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_place_locations", x => x.Key);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "place_locations");
    }
}
