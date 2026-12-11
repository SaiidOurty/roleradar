using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RoleRadar.Infrastructure.Data.Migrations;

/// <inheritdoc />
public partial class _20261211020425_AddCompanyChecks : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "company_checks",
            columns: table => new
            {
                PosterKey = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                CheckedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                Found = table.Column<bool>(type: "boolean", nullable: false),
                Number = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                Name = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                Status = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                IncorporatedOn = table.Column<DateOnly>(type: "date", nullable: true),
                CeasedOn = table.Column<DateOnly>(type: "date", nullable: true),
                Locality = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                SicCodes = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_company_checks", x => x.PosterKey);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "company_checks");
    }
}
