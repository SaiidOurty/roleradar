using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RoleRadar.Infrastructure.Data.Migrations;

/// <inheritdoc />
public partial class _20261211030032_AddVisaSponsors : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "visa_sponsor_reads",
            columns: table => new
            {
                ListedOn = table.Column<DateOnly>(type: "date", nullable: false),
                Organisations = table.Column<int>(type: "integer", nullable: false),
                Matched = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_visa_sponsor_reads", x => x.ListedOn);
            });

        migrationBuilder.CreateTable(
            name: "visa_sponsors",
            columns: table => new
            {
                Key = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                Name = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                Town = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                SkilledWorker = table.Column<bool>(type: "boolean", nullable: false),
                ARated = table.Column<bool>(type: "boolean", nullable: false),
                ListedOn = table.Column<DateOnly>(type: "date", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_visa_sponsors", x => x.Key);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "visa_sponsor_reads");

        migrationBuilder.DropTable(
            name: "visa_sponsors");
    }
}
