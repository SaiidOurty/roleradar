using System.Text.Json;
using System.Xml.Linq;
using RoleRadar.Core;
using RoleRadar.Web.Api.Contracts;
using RoleRadar.Web.Components.Shared;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>
/// F5 PR 3 (#35): every pay figure says where it came from. Advertised: the advert states the figure and its period.
/// Inferred: the advert states the figure, the period is worked out from its size. Estimated: no advert states pay.
/// </summary>
public class PayBasisTests
{
    private static readonly SalaryEstimate Estimate = new(43_000, 50_000, 61_000, 12);

    private static RoleView Paid(decimal min, decimal max, string? period)
    {
        var listing = Listing(min: min, max: max);
        listing.SalaryType = period;
        return Role(listing);
    }

    private static RoleView Unpaid(SalaryEstimate? estimate) => Role(Listing(min: null, max: null)) with { EstimatedSalary = estimate };

    [Fact]
    public void Each_figure_carries_its_basis_and_period()
    {
        Assert.Equal(new SalaryFigure(50_000, 60_000, PayPeriod.Year, PayBasis.Advertised), SalaryFigure.Of(Paid(50_000, 60_000, "per annum")));
        Assert.Equal(new SalaryFigure(450, 550, PayPeriod.Day, PayBasis.Inferred), SalaryFigure.Of(Paid(450, 550, null)));
        Assert.Equal(new SalaryFigure(60_000, 70_000, PayPeriod.Year, PayBasis.Inferred), SalaryFigure.Of(Paid(60_000, 70_000, null)));
        Assert.Equal(new SalaryFigure(43_000, 61_000, PayPeriod.Year, PayBasis.Estimated), SalaryFigure.Of(Unpaid(Estimate)));   // estimates are annual
        Assert.Null(SalaryFigure.Of(Unpaid(null)));
    }

    [Theory]
    [InlineData("per annum", 50_000, 60_000, "£50k–£60k/year")]
    [InlineData("per day", 400, 450, "£400–£450/day")]
    [InlineData("per hour", 30, 35, "£30–£35/hour")]
    [InlineData(null, 450, 550, "£450–£550/day (inferred)")]
    [InlineData(null, 60_000, 70_000, "£60k–£70k/year (inferred)")]
    [InlineData(null, 25, 30, "£25–£30/hour (inferred)")]
    [InlineData("per week", 900, 1_000, "£900–£1k/day (inferred)")]   // a period we don't use: read by size, and said so
    public void Cards_and_the_role_page_label_advertised_and_inferred_pay(string? period, int min, int max, string shown) =>
        Assert.Equal(shown, UiFormat.SalaryWithBasis(Paid(min, max, period)));

    [Fact]
    public void Estimated_and_missing_pay_read_as_before()
    {
        Assert.Equal("~£43k–£61k (estimated)", UiFormat.SalaryWithBasis(Unpaid(Estimate)));
        Assert.Equal("Not stated", UiFormat.SalaryWithBasis(Unpaid(null)));
    }

    [Theory]
    [InlineData("per annum", 50_000, 60_000, "£50,000–£60,000/year")]
    [InlineData(null, 450, 550, "£450–£550/day (inferred)")]
    public void The_feed_uses_the_same_words(string? period, int min, int max, string shown) =>
        Assert.Contains($" · {shown} · ", FeedText(Paid(min, max, period)));

    [Fact]
    public void The_feed_keeps_its_wording_for_estimates()
    {
        Assert.Contains(" · around £43,000–£61,000 (estimated) · ", FeedText(Unpaid(Estimate)));
        Assert.Contains(" · salary not stated · ", FeedText(Unpaid(null)));
    }

    [Fact]
    public void The_api_adds_basis_and_period_and_keeps_estimated()
    {
        Assert.Equal(new SalaryBand(50_000, 60_000, false, "advertised", "year"), RoleSummary.From(Paid(50_000, 60_000, "per annum")).Salary);
        Assert.Equal(new SalaryBand(450, 550, false, "inferred", "day"), RoleSummary.From(Paid(450, 550, null)).Salary);
        Assert.Equal(new SalaryBand(43_000, 61_000, true, "estimated", "year"), RoleSummary.From(Unpaid(Estimate)).Salary);
        Assert.Null(RoleSummary.From(Unpaid(null)).Salary);
    }

    [Fact]
    public void The_salary_band_keeps_its_old_fields_and_adds_the_new_ones_after_them()
    {
        var json = JsonSerializer.SerializeToElement(RoleSummary.From(Paid(450, 550, null)).Salary, new JsonSerializerOptions(JsonSerializerDefaults.Web));

        Assert.Equal("min,max,estimated,basis,period", string.Join(',', json.EnumerateObject().Select(p => p.Name)));
    }

    private static string FeedText(RoleView role) =>
        RssFeed.Build([role], new Uri("https://roleradar.example/"), new RoleQuery(), Now)
            .Descendants("item").Single().Element("description")!.Value;
}
