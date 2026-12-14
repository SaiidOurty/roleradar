using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using RoleRadar.Infrastructure;

namespace RoleRadar.Tests;

/// <summary>A wrong setting stops the app at startup, naming the setting, before the database is touched.</summary>
public sealed class OptionsValidationTests : IDisposable
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"roleradar-settings-{Guid.NewGuid():N}.db");

    [Fact]
    public async Task The_shipped_settings_files_are_valid()
    {
        var web = Path.Combine(RepoRoot(), "src", "RoleRadar.Web");
        var config = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(web, "appsettings.json"))
            .AddJsonFile(Path.Combine(web, "appsettings.Development.json"))
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:RoleRadar"] = $"Data Source={_file}" })
            .Build();

        Assert.Empty(await ProblemsInAsync(config));
    }

    [Fact]
    public async Task Production_shaped_settings_are_valid()
    {
        // What Coolify sets today: keys, the public address, and IngestEveryHours from the compose default. Values are made up.
        Assert.Empty(await ProblemsAsync(new()
        {
            ["Reed:ApiKey"] = "key", ["CompaniesHouse:ApiKey"] = "key", ["Claude:ApiKey"] = "key", ["Adzuna:AppId"] = "", ["Adzuna:AppKey"] = "",
            ["RoleRadar:IngestEveryHours"] = "6", ["RoleRadar:PublicUrl"] = "https://roleradar.example",
        }));
    }

    [Fact]
    public async Task Valid_settings_let_the_app_start()
    {
        await using var app = Build(new() { ["RoleRadar:HistoryDays"] = "90", ["Reed:MaxDetailsPerRun"] = "0" });

        await app.InitialiseRoleRadarAsync();

        Assert.True(File.Exists(_file));
    }

    [Fact]
    public async Task A_history_of_zero_days_is_refused_before_the_database_is_touched()
    {
        await using var app = Build(new() { ["RoleRadar:HistoryDays"] = "0" });

        var thrown = await Assert.ThrowsAnyAsync<Exception>(() => app.InitialiseRoleRadarAsync());

        var message = Assert.Single(Messages(thrown));
        Assert.StartsWith("RoleRadar:HistoryDays is 0, but it must be between 30 and 730 days.", message);
        Assert.Contains("RoleRadar__HistoryDays environment variable", message);
        Assert.False(File.Exists(_file));
    }

    [Theory]
    [InlineData("RoleRadar:HistoryDays", "-120")]
    [InlineData("RoleRadar:HistoryDays", "5000")]
    [InlineData("RoleRadar:LiveWindowDays", "0")]
    [InlineData("RoleRadar:LiveWindowDays", "-3")]
    [InlineData("RoleRadar:IngestEveryHours", "0")]
    [InlineData("RoleRadar:IngestEveryHours", "-6")]
    [InlineData("RoleRadar:IngestEveryHours", "0.1")]
    [InlineData("RoleRadar:IngestEveryHours", "NaN")]
    [InlineData("RoleRadar:PublicUrl", "http://roleradar.example")]
    [InlineData("RoleRadar:VisitorLookupsPerMinute", "0")]
    [InlineData("RoleRadar:VisitorLookupsPerMinute", "100000")]
    [InlineData("RoleRadar:PublicUrl", "roleradar.example")]
    [InlineData("Reed:MaxResultsPerQuery", "0")]
    [InlineData("Reed:MaxResultsPerQuery", "-100")]
    [InlineData("Reed:MaxDetailsPerRun", "-1")]
    [InlineData("Reed:MaxDetailsPerRun", "100000")]
    [InlineData("Reed:RefreshDetailsAfterDays", "0")]
    [InlineData("Adzuna:MaxPagesPerQuery", "0")]
    [InlineData("CompaniesHouse:MaxChecksPerRun", "-1")]
    [InlineData("CompaniesHouse:RecheckAfterDays", "0")]
    [InlineData("Claude:DailyLimit", "-1")]
    [InlineData("Claude:HourlyLimit", "-1")]
    [InlineData("Claude:Model", "")]
    public async Task An_out_of_range_setting_is_refused_by_name(string setting, string value)
    {
        var message = Assert.Single(await ProblemsAsync(new() { [setting] = value }));

        Assert.StartsWith(setting + " is ", message);
    }

    [Fact]
    public async Task Fetching_less_often_than_the_live_window_is_refused()
    {
        var message = Assert.Single(await ProblemsAsync(new() { ["RoleRadar:IngestEveryHours"] = "80", ["RoleRadar:LiveWindowDays"] = "3" }));

        Assert.StartsWith("RoleRadar:IngestEveryHours is 80 hours, which isn't shorter than RoleRadar:LiveWindowDays (3 days)", message);
        Assert.Empty(await ProblemsAsync(new() { ["RoleRadar:IngestEveryHours"] = "80", ["RoleRadar:LiveWindowDays"] = "4" }));
    }

    [Theory]
    [InlineData("Reed:MaxDetailsPerRun", "0")]
    [InlineData("CompaniesHouse:MaxChecksPerRun", "0")]
    [InlineData("Claude:DailyLimit", "0")]
    [InlineData("RoleRadar:IngestEveryHours", "0.25")]
    [InlineData("RoleRadar:HistoryDays", "30")]
    [InlineData("RoleRadar:PublicUrl", "")]
    public async Task Edge_values_that_switch_a_feature_off_or_sit_on_a_limit_are_allowed(string setting, string value) =>
        Assert.Empty(await ProblemsAsync(new() { [setting] = value }));

    [Fact]
    public async Task Every_problem_is_reported_together()
    {
        var problems = await ProblemsAsync(new() { ["RoleRadar:HistoryDays"] = "0", ["RoleRadar:LiveWindowDays"] = "0", ["Reed:MaxResultsPerQuery"] = "0" });

        Assert.Equal(3, problems.Count);
        Assert.Contains(problems, p => p.StartsWith("RoleRadar:HistoryDays"));
        Assert.Contains(problems, p => p.StartsWith("RoleRadar:LiveWindowDays"));
        Assert.Contains(problems, p => p.StartsWith("Reed:MaxResultsPerQuery"));
    }

    [Fact]
    public async Task A_value_that_is_not_a_number_is_refused_by_name()
    {
        await using var app = Build(new() { ["RoleRadar:HistoryDays"] = "ninety" });

        var thrown = await Assert.ThrowsAnyAsync<Exception>(() => app.InitialiseRoleRadarAsync());

        Assert.Contains("RoleRadar:HistoryDays", Messages(thrown).Single());
    }

    private ServiceProvider Build(Dictionary<string, string?> settings)
    {
        settings["ConnectionStrings:RoleRadar"] = $"Data Source={_file}";
        return BuildFrom(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
    }

    private static ServiceProvider BuildFrom(IConfiguration config)
    {
        var services = new ServiceCollection().AddLogging();
        services.AddRoleRadar(config, runIngestionWorker: false);
        return services.BuildServiceProvider();
    }

    private async Task<List<string>> ProblemsAsync(Dictionary<string, string?> settings)
    {
        settings["ConnectionStrings:RoleRadar"] = $"Data Source={_file}";
        return await ProblemsInAsync(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
    }

    private static async Task<List<string>> ProblemsInAsync(IConfiguration config)
    {
        await using var app = BuildFrom(config);
        try
        {
            await app.GetRequiredService<IAsyncStartupValidator>().ValidateAsync(CancellationToken.None);
            return [];
        }
        catch (Exception ex) when (ex is OptionsValidationException or AggregateException)
        {
            return Messages(ex);
        }
    }

    /// <summary>The failures inside one validation exception, or several (one per settings section).</summary>
    private static List<string> Messages(Exception ex) => ex switch
    {
        AggregateException all => all.InnerExceptions.SelectMany(Messages).ToList(),
        OptionsValidationException options => options.Failures.ToList(),
        _ => [ex.Message],
    };

    private static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "RoleRadar.slnx"))) return dir.FullName;
        throw new InvalidOperationException("RoleRadar.slnx not found above the test output");
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        File.Delete(_file);
    }
}
