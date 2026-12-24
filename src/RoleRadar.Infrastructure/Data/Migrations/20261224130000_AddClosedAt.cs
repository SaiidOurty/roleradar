using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RoleRadar.Infrastructure.Data.Migrations;

/// <summary>
/// When Reed's details call first had no job for an advert (#165): it's closed even if Reed's search still returns it.
/// Nullable: every stored advert starts open. Down drops only this column.
/// </summary>
public partial class _20261224130000_AddClosedAt : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.AddColumn<DateTimeOffset>(name: "ClosedAt", table: "listings", type: "timestamp with time zone", nullable: true);

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropColumn(name: "ClosedAt", table: "listings");
}
