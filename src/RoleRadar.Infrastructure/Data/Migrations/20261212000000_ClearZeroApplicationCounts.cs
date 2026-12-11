using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RoleRadar.Infrastructure.Data.Migrations;

/// <summary>Counts of 0 stored before zero was treated as "not shared" are cleared, so no role shows "0 applications".</summary>
public partial class _20261212000000_ClearZeroApplicationCounts : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("UPDATE listings SET \"ApplicationCount\" = NULL WHERE \"ApplicationCount\" = 0;");

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) { }
}
