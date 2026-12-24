using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RoleRadar.Infrastructure.Data.Migrations;

/// <summary>
/// Skills each advert calls essential or nice to have (#162), read from the full advert text when its details are
/// fetched. Nullable: adverts read before this stay null ("not read for skills yet") and are re-read by the details
/// service. Down drops only this column.
/// </summary>
public partial class _20261224120000_AddSkillNeeds : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.AddColumn<string>(name: "SkillNeeds", table: "listings", type: "character varying(1000)", maxLength: 1000, nullable: true);

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropColumn(name: "SkillNeeds", table: "listings");
}
