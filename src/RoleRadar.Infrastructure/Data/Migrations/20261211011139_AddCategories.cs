using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RoleRadar.Infrastructure.Data.Migrations;

/// <inheritdoc />
public partial class _20261211011139_AddCategories : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "SearchCategory",
            table: "listings",
            type: "character varying(32)",
            maxLength: 32,
            nullable: true);

        // History recorded before categories measured .NET roles only: keep it as .NET's history.
        migrationBuilder.Sql("""UPDATE market_days SET "Category" = 'dotnet' WHERE "Category" = 'all';""");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""DELETE FROM market_days WHERE "Category" <> 'dotnet';""");
        migrationBuilder.Sql("""UPDATE market_days SET "Category" = 'all' WHERE "Category" = 'dotnet';""");

        migrationBuilder.DropColumn(
            name: "SearchCategory",
            table: "listings");
    }
}
