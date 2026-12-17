using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RoleRadar.Infrastructure.Data.Migrations;

/// <summary>
/// Pay history (#35, F5 PR 6): each day's role count and quartiles for annual pay and for day rates. Nullable columns
/// only: rows recorded before this stay null ("not measured"), and nothing is rebuilt. Down drops only these columns.
/// </summary>
public partial class _20261217120000_AddPayHistory : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(name: "SalaryRoles", table: "market_days", type: "integer", nullable: true);
        migrationBuilder.AddColumn<decimal>(name: "SalaryP25", table: "market_days", type: "numeric(12,2)", precision: 12, scale: 2, nullable: true);
        migrationBuilder.AddColumn<decimal>(name: "SalaryP75", table: "market_days", type: "numeric(12,2)", precision: 12, scale: 2, nullable: true);
        migrationBuilder.AddColumn<int>(name: "DayRateRoles", table: "market_days", type: "integer", nullable: true);
        migrationBuilder.AddColumn<decimal>(name: "DayRateP25", table: "market_days", type: "numeric(12,2)", precision: 12, scale: 2, nullable: true);
        migrationBuilder.AddColumn<decimal>(name: "DayRateMedian", table: "market_days", type: "numeric(12,2)", precision: 12, scale: 2, nullable: true);
        migrationBuilder.AddColumn<decimal>(name: "DayRateP75", table: "market_days", type: "numeric(12,2)", precision: 12, scale: 2, nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "SalaryRoles", table: "market_days");
        migrationBuilder.DropColumn(name: "SalaryP25", table: "market_days");
        migrationBuilder.DropColumn(name: "SalaryP75", table: "market_days");
        migrationBuilder.DropColumn(name: "DayRateRoles", table: "market_days");
        migrationBuilder.DropColumn(name: "DayRateP25", table: "market_days");
        migrationBuilder.DropColumn(name: "DayRateMedian", table: "market_days");
        migrationBuilder.DropColumn(name: "DayRateP75", table: "market_days");
    }
}
