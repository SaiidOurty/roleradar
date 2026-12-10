using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace RoleRadar.Infrastructure.Data;

/// <summary>
/// Used only by <c>dotnet ef</c>. Migrations target PostgreSQL (production); SQLite, used
/// for local runs and tests, is created straight from the model instead.
/// No database connection is opened when adding a migration.
/// </summary>
public sealed class DesignTimeFactory : IDesignTimeDbContextFactory<RoleRadarDbContext>
{
    public RoleRadarDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<RoleRadarDbContext>()
            .UseNpgsql("Host=localhost;Database=roleradar_design;Username=design;Password=design")
            .Options);
}
