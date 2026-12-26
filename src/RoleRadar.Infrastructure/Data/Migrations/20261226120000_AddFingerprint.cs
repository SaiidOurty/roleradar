using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RoleRadar.Infrastructure.Data.Migrations;

/// <summary>
/// A fingerprint of each advert's full text (#215), a MinHash signature that finds copies of one advert in other towns
/// or by other agencies; the text itself is still never stored. Nullable: adverts read before this stay null ("not
/// fingerprinted yet") and are re-read by the details service. Down drops only this column.
/// </summary>
public partial class _20261226120000_AddFingerprint : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.AddColumn<string>(name: "Fingerprint", table: "listings", type: "character varying(684)", maxLength: 684, nullable: true);

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropColumn(name: "Fingerprint", table: "listings");
}
