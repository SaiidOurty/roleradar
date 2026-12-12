using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RoleRadar.Infrastructure.Data.Migrations;

/// <summary>
/// Each fetch records how many searches succeeded and failed, the retries they took, and its outcome. Earlier runs had no
/// partial state: one with an error was a failure, any other complete.
/// </summary>
public partial class _20261212120000_AddIngestionRunOutcome : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "Outcome", table: "ingestion_runs", type: "character varying(16)", maxLength: 16, nullable: false, defaultValue: "Complete");
        migrationBuilder.AddColumn<int>(name: "Retries", table: "ingestion_runs", type: "integer", nullable: false, defaultValue: 0);
        migrationBuilder.AddColumn<int>(name: "SearchesFailed", table: "ingestion_runs", type: "integer", nullable: false, defaultValue: 0);
        migrationBuilder.AddColumn<int>(name: "SearchesSucceeded", table: "ingestion_runs", type: "integer", nullable: false, defaultValue: 0);
        migrationBuilder.Sql("UPDATE ingestion_runs SET \"Outcome\" = 'Failed' WHERE \"Error\" IS NOT NULL;");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "Outcome", table: "ingestion_runs");
        migrationBuilder.DropColumn(name: "Retries", table: "ingestion_runs");
        migrationBuilder.DropColumn(name: "SearchesFailed", table: "ingestion_runs");
        migrationBuilder.DropColumn(name: "SearchesSucceeded", table: "ingestion_runs");
    }
}
