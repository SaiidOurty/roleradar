using RoleRadar.Core;
using RoleRadar.Infrastructure.Places;

namespace RoleRadar.Tests;

/// <summary>
/// The shipped ONS outlines put a place in one of England's 9 regions or in Wales, Scotland or Northern Ireland (F5 PR 4).
/// Border towns are the hard cases: nearest-district-centre got 7 of these wrong, the outlines get them all right.
/// </summary>
public class UkRegionsTests
{
    private static readonly UkRegions Regions = UkRegionsData.Load();

    [Fact]
    public void The_file_holds_the_twelve_regions_and_nations() =>
        Assert.Equal(
            ["East Midlands", "East of England", "London", "North East", "North West", "Northern Ireland", "Scotland", "South East",
             "South West", "Wales", "West Midlands", "Yorkshire and The Humber"],
            Regions.Names.Order(StringComparer.Ordinal));

    [Theory]
    [InlineData("Leeds", 53.80, -1.55, "Yorkshire and The Humber")]
    [InlineData("Canary Wharf", 51.505, -0.02, "London")]
    [InlineData("Uxbridge", 51.55, -0.48, "London")]
    [InlineData("Potters Bar", 51.70, -0.18, "East of England")]
    [InlineData("Slough", 51.51, -0.59, "South East")]
    [InlineData("Bournemouth", 50.72, -1.88, "South West")]
    [InlineData("Salisbury", 51.07, -1.79, "South West")]
    [InlineData("Burton upon Trent", 52.80, -1.64, "West Midlands")]
    [InlineData("Skipton", 53.96, -2.02, "Yorkshire and The Humber")]
    [InlineData("Berwick-upon-Tweed", 55.77, -2.00, "North East")]
    [InlineData("Gretna", 55.00, -3.06, "Scotland")]
    [InlineData("Oswestry", 52.86, -3.05, "West Midlands")]
    [InlineData("Chepstow", 51.64, -2.67, "Wales")]
    [InlineData("Cardiff", 51.48, -3.18, "Wales")]
    [InlineData("Belfast", 54.60, -5.93, "Northern Ireland")]
    [InlineData("Lerwick", 60.155, -1.145, "Scotland")]
    [InlineData("Newport, Isle of Wight", 50.70, -1.29, "South East")]
    public void A_place_falls_in_its_region(string place, double latitude, double longitude, string region) =>
        Assert.True(region == Regions.Of(new(latitude, longitude)), $"{place}: {Regions.Of(new(latitude, longitude))}");

    [Fact]
    public void A_point_just_off_the_simplified_coast_takes_the_nearest_region_and_one_far_out_has_none()
    {
        Assert.Equal("South East", Regions.Of(new(50.80, -0.14)));   // the sea off Brighton, about 2 km out
        Assert.Null(Regions.Of(new(54.15, -4.48)));                  // Douglas, Isle of Man: not in the UK
        Assert.Null(Regions.Of(new(48.86, 2.35)));                   // Paris
    }
}
