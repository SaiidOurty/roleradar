using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RoleRadar.Infrastructure.Data.Migrations;

/// <inheritdoc />
public partial class _20261211012521_DropLooseGoSearch : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // The first categorised run searched Reed for "Go developer", which matches the word "go" anywhere.
        // Adverts it found whose title doesn't name Go were unrelated jobs filed under Go: remove them.
        migrationBuilder.Sql("""DELETE FROM listings WHERE "SearchCategory" = 'go' AND "Title" !~* '(golang|\mgo\M)';""");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Deleted adverts can't be restored; they were off-topic.
    }
}
