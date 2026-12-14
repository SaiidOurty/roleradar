using RoleRadar.Core;

namespace RoleRadar.Tests;

/// <summary>Reading what a visitor typed, before any lookup (#38): a full postcode keeps only its district.</summary>
public class VisitorPlaceInputTests
{
    [Theory]
    [InlineData("CB2 1TN", "CB2")]
    [InlineData("cb21tn", "CB2")]
    [InlineData("  CB2   1TN ", "CB2")]
    [InlineData("SW1A 1AA", "SW1A")]
    [InlineData("M1 1AE", "M1")]
    [InlineData("EC1A 1BB", "EC1A")]
    [InlineData("BT1 5GS", "BT1")]
    public void A_full_postcode_is_cut_to_its_district_and_the_rest_is_not_kept(string typed, string district)
    {
        var (input, problem) = VisitorPlaceInput.Parse(typed);

        Assert.Null(problem);
        Assert.Equal(district, input!.District);
        Assert.True(input.WasFullPostcode);
        var inward = typed.Replace(" ", "")[^3..].ToUpperInvariant();
        Assert.DoesNotContain(inward, input.ToString().ToUpperInvariant().Replace("WASFULLPOSTCODE", ""));
        Assert.Null(input.Name);
    }

    [Theory]
    [InlineData("CB2", "CB2")]
    [InlineData("ec1a", "EC1A")]
    [InlineData(" bt1 ", "BT1")]
    [InlineData("M1", "M1")]
    public void A_postcode_district_is_kept_as_it_is(string typed, string district)
    {
        var (input, _) = VisitorPlaceInput.Parse(typed);

        Assert.Equal((district, false), (input!.District, input.WasFullPostcode));
    }

    [Theory]
    [InlineData("Cambridge", "Cambridge", null)]
    [InlineData("  St.   Albans ", "St. Albans", null)]
    [InlineData("Newport, Isle of Wight", "Newport", "Isle of Wight")]
    [InlineData("Newport,", "Newport", null)]
    public void A_place_name_is_tidied_and_an_area_after_a_comma_is_kept(string typed, string name, string? area)
    {
        var (input, _) = VisitorPlaceInput.Parse(typed);

        Assert.Equal((name, area, (string?)null), (input!.Name, input.Area, input.District));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("12345")]
    [InlineData(",,,")]
    [InlineData(", Isle of Wight")]
    public void Nothing_usable_asks_for_a_place(string? typed)
    {
        var (input, problem) = VisitorPlaceInput.Parse(typed);

        Assert.Null(input);
        Assert.Equal((VisitorLookupStatus.Invalid, "Enter a UK town, city or postcode."), (problem!.Status, problem.Message));
    }

    [Fact]
    public void Input_longer_than_the_limit_is_refused_before_anything_else()
    {
        var (input, problem) = VisitorPlaceInput.Parse(new string('a', VisitorPlaceInput.MaxLength + 1));

        Assert.Null(input);
        Assert.Equal(VisitorLookupStatus.Invalid, problem!.Status);
        Assert.Contains("too long", problem.Message);
        Assert.NotNull(VisitorPlaceInput.Parse(new string('a', VisitorPlaceInput.MaxLength)).Input);
    }
}
