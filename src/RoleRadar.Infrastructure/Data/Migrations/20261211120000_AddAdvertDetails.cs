using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RoleRadar.Infrastructure.Data.Migrations;

/// <inheritdoc />
public partial class _20261211120000_AddAdvertDetails : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "ApplyUrl",
            table: "listings",
            type: "character varying(1000)",
            maxLength: 1000,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "ContractType",
            table: "listings",
            type: "character varying(32)",
            maxLength: 32,
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "DetailsReadAt",
            table: "listings",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "SalaryType",
            table: "listings",
            type: "character varying(32)",
            maxLength: 32,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "TextSignals",
            table: "listings",
            type: "character varying(300)",
            maxLength: 300,
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "ApplyUrl",
            table: "listings");

        migrationBuilder.DropColumn(
            name: "ContractType",
            table: "listings");

        migrationBuilder.DropColumn(
            name: "DetailsReadAt",
            table: "listings");

        migrationBuilder.DropColumn(
            name: "SalaryType",
            table: "listings");

        migrationBuilder.DropColumn(
            name: "TextSignals",
            table: "listings");
    }
}
