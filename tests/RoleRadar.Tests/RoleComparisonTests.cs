using RoleRadar.Core;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>F3.1 (#201): 2 to 4 roles side by side, built once in Core with the differences marked; the page only renders it.</summary>
public class RoleComparisonTests
{
    private static RoleView Paid(decimal min, decimal max, int score = 70, string[]? stack = null, string title = "Developer", string? salaryType = "per annum")
    {
        var l = Listing(title: title, min: min, max: max);
        l.SalaryType = salaryType;
        return Role(Cluster(l)) with { Signal = new RoleSignal(score, Verdict.LikelyReal, []), Stack = stack };
    }

    private static RoleComparison Compare(params RoleView?[] roles)
    {
        var byKey = roles.OfType<RoleView>().ToDictionary(r => r.Cluster.Key);
        var keys = roles.Select((r, i) => r?.Cluster.Key ?? $"reed-gone{i}").ToList();
        return RoleComparison.Of(keys, byKey.GetValueOrDefault);
    }

    [Fact]
    public void The_roles_param_is_read_as_up_to_four_distinct_keys()
    {
        Assert.Equal(["reed-1", "reed-2"], RoleComparison.Keys(" reed-1, reed-2 ,reed-1,,"));
        Assert.Equal(4, RoleComparison.Keys("a,b,c,d,e,f").Count);
        Assert.Empty(RoleComparison.Keys(null));
    }

    [Fact]
    public void A_gone_or_unknown_role_is_a_column_saying_so_not_an_error()
    {
        var comparison = Compare(Paid(50_000, 60_000), null);

        Assert.Equal(2, comparison.Columns.Count);
        Assert.True(comparison.Columns[1].Missing);
        Assert.Equal(1, comparison.Present);
    }

    [Fact]
    public void Two_keys_for_the_same_role_show_it_once()
    {
        var role = Paid(50_000, 60_000);
        Assert.Single(RoleComparison.Of([role.Cluster.Key, role.Cluster.Key], _ => role).Columns);
    }

    [Fact]
    public void The_highest_pay_is_marked_only_against_pay_of_the_same_kind()
    {
        var low = Paid(40_000, 50_000);
        var high = Paid(60_000, 70_000);
        var dayRate = Paid(600, 700, salaryType: "per day");   // a bigger-looking day rate isn't compared with salaries
        var estimated = Role(Listing(min: null, max: null)) with { EstimatedSalary = new SalaryEstimate(90_000, 95_000, 100_000, 12) };   // nor an estimate

        var comparison = Compare(low, high, dayRate, estimated);

        Assert.Equal([high.Cluster.Key], comparison.HighestPay);
    }

    [Fact]
    public void No_mark_when_everyone_is_equal_or_only_one_role_is_there()
    {
        Assert.Empty(Compare(Paid(50_000, 60_000, score: 80), Paid(50_000, 60_000, score: 80)).HighestPay);
        Assert.Empty(Compare(Paid(50_000, 60_000, score: 80), Paid(50_000, 60_000, score: 80)).HighestScore);
        Assert.Empty(Compare(Paid(50_000, 60_000), null).HighestScore);
    }

    [Fact]
    public void Skills_every_role_lists_are_shared_and_the_best_score_is_marked()
    {
        var a = Paid(50_000, 60_000, score: 85, stack: ["C#", "Azure", "SQL"]);
        var b = Paid(50_000, 60_000, score: 60, stack: ["C#", "SQL", "React"]);

        var comparison = Compare(a, b);

        Assert.Equal(["C#", "SQL"], comparison.SharedSkills.Order());
        Assert.Equal([a.Cluster.Key], comparison.HighestScore);
    }

    [Fact]
    public void The_rows_are_fixed_and_distance_appears_only_with_a_place()
    {
        var a = Paid(50_000, 60_000);
        Assert.DoesNotContain(CompareRow.Distance, Compare(a, Paid(1, 2)).Rows);

        var withPlace = RoleComparison.Of([a.Cluster.Key], _ => a, new Dictionary<string, RoleDistance> { [a.Cluster.Key] = new("Cambridge", 3) });
        Assert.Equal(CompareRow.Distance, withPlace.Rows.SkipWhile(r => r != CompareRow.Places).ElementAt(1));
        Assert.Equal(CompareRow.Salary, withPlace.Rows[0]);
    }
}
