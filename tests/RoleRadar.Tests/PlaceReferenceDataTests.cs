using RoleRadar.Core;
using RoleRadar.Infrastructure.Places;

namespace RoleRadar.Tests;

/// <summary>Checks on the two shipped files that place names are located from, so a bad edit fails the build.</summary>
public class PlaceReferenceDataTests
{
    private static readonly PlaceReferenceData Data = PlaceReferenceData.Load();

    private static bool InTheUk(GeoPoint p) => p.Latitude is > 49.8 and < 60.9 && p.Longitude is > -8.7 and < 1.8;

    [Fact]
    public void Every_UK_council_district_is_there_once_with_a_centre_in_the_UK_and_an_area()
    {
        Assert.Equal(361, Data.Districts.Count);   // ONS, December 2024
        Assert.Equal(Data.Districts.Count, Data.Districts.Select(d => d.Code).Distinct().Count());
        Assert.All(Data.Districts, d =>
        {
            Assert.Matches("^[ENSW][0-9]{8}$", d.Code);
            Assert.True(InTheUk(d.Centre), d.Name);
            Assert.InRange(d.AreaKm2, 1, 27_000);
        });
    }

    [Theory]
    [InlineData("Cambridge", "E07000008")]
    [InlineData("Bristol", "E06000023")]           // listed as "Bristol, City of"
    [InlineData("Brighton and Hove", "E06000043")]
    [InlineData("Glasgow", "S12000049")]           // listed as "Glasgow City"
    [InlineData("Newport", "W06000022")]
    [InlineData("Belfast", "N09000003")]
    [InlineData("Kingston upon Hull", "E06000010")] // listed as "Kingston upon Hull, City of"
    [InlineData("Herefordshire", "E06000019")]      // listed as "Herefordshire, County of"
    public void Districts_are_found_by_the_name_job_adverts_use(string name, string code) =>
        Assert.Equal(code, Data.DistrictFor(name)?.Code);

    [Fact]
    public void Large_rural_districts_are_over_the_size_limit_and_city_districts_are_under_it()
    {
        Assert.True(Data.DistrictFor("North Yorkshire")!.AreaKm2 > PlaceLocator.MaxDistrictAreaKm2);
        Assert.True(Data.DistrictFor("Gwynedd")!.AreaKm2 > PlaceLocator.MaxDistrictAreaKm2);
        Assert.True(Data.DistrictFor("Leeds")!.AreaKm2 < PlaceLocator.MaxDistrictAreaKm2);
    }

    [Fact]
    public void Every_correction_says_why_and_how_it_was_checked_and_any_coordinates_are_in_the_UK()
    {
        Assert.NotEmpty(Data.Corrections);
        Assert.All(Data.Corrections, c =>
        {
            Assert.False(string.IsNullOrWhiteSpace(c.Reason), c.Name);
            Assert.False(string.IsNullOrWhiteSpace(c.Evidence), c.Name);
            Assert.Equal(c.Name, UkPlace.Name(c.Name));   // written as the app writes place names, or it would never match
            if (c.Point is { } point) Assert.True(InTheUk(point), c.Name);
        });
    }

    [Fact]
    public void Corrections_are_found_however_the_name_is_written()
    {
        Assert.Equal(53.7446, Data.CorrectionFor("hull")!.Point!.Value.Latitude);
        Assert.Null(Data.CorrectionFor("Royston")!.Point);   // reviewed: can't tell which
        Assert.Null(Data.CorrectionFor("Cambridge"));
    }

    [Fact]
    public void The_version_includes_the_rules_version_and_changes_when_a_file_does()
    {
        Assert.StartsWith($"{PlaceLocator.RulesVersion}.", Data.Version);
        Assert.Equal(Data.Version, PlaceReferenceData.Load().Version);

        string[] districts = ["code,name,latitude,longitude,area_km2", "E07000008,Cambridge,52.2,0.12,40.3"];
        var before = new PlaceReferenceData(districts, ["name,latitude,longitude,reason,evidence"], "aaa");
        var after = new PlaceReferenceData(districts, ["name,latitude,longitude,reason,evidence"], "bbb");
        Assert.NotEqual(before.Version, after.Version);
    }
}
