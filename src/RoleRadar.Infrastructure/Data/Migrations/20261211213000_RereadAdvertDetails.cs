using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RoleRadar.Infrastructure.Data.Migrations;

/// <summary>
/// The first details reads checked only the first 500 characters of each advert. Marking them unread has the
/// next polls read them again in full; nothing else is lost, as the other detail fields are simply rewritten.
/// </summary>
public partial class _20261211213000_RereadAdvertDetails : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("UPDATE listings SET \"DetailsReadAt\" = NULL, \"TextSignals\" = NULL;");

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) { }
}
