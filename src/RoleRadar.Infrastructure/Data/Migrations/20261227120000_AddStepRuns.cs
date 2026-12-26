using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace RoleRadar.Infrastructure.Data.Migrations;

/// <summary>
/// One row per run of a batch step over adverts (reading details, checking pages), so /status shows how far each has got
/// and why a run stopped (round 3, PR 01). A new table: Down drops it.
/// </summary>
public partial class _20261227120000_AddStepRuns : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "step_runs",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                Step = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                StartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                FinishedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                Due = table.Column<int>(type: "integer", nullable: false),
                Done = table.Column<int>(type: "integer", nullable: false),
                Closed = table.Column<int>(type: "integer", nullable: false),
                Failed = table.Column<int>(type: "integer", nullable: false),
                Stopped = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
            },
            constraints: table => table.PrimaryKey("PK_step_runs", x => x.Id));

        migrationBuilder.CreateIndex(name: "IX_step_runs_Step_Id", table: "step_runs", columns: ["Step", "Id"]);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable(name: "step_runs");
}
