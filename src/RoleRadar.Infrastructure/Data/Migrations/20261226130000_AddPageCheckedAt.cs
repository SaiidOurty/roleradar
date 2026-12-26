using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RoleRadar.Infrastructure.Data.Migrations;

/// <summary>
/// When each advert's page on reed.co.uk was last checked (fix prompt round 2, PR 4): a page Reed has taken down closes
/// the advert. Nullable: every stored advert starts unchecked and is checked by the next polls. Down drops only this column.
/// </summary>
public partial class _20261226130000_AddPageCheckedAt : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.AddColumn<DateTimeOffset>(name: "PageCheckedAt", table: "listings", type: "timestamp with time zone", nullable: true);

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropColumn(name: "PageCheckedAt", table: "listings");
}
