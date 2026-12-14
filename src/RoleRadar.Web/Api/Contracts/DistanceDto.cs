using RoleRadar.Core;

namespace RoleRadar.Web.Api.Contracts;

/// <summary>
/// How far a role is from the <c>near</c> place: a straight line to the nearest of its located places, rounded to the
/// mile (places are town centres; London is the City of London's), never a commute or the workplace itself.
/// </summary>
/// <param name="Miles">Rounded to the nearest mile; 0 means under a mile.</param>
/// <param name="Text">"about 12 miles" or "under 1 mile", as the site shows it.</param>
/// <param name="Place">The role's place measured to.</param>
/// <param name="MeasuredFrom">What was measured from: "the CB2 area" or a place's label.</param>
public sealed record DistanceDto(int Miles, string Text, string Place, string MeasuredFrom, string Kind = "straight-line")
{
    public static DistanceDto? From(RoleDistance? distance, VisitorLocation? near) =>
        distance is null || near is null ? null
            : new(distance.Miles < 1 ? 0 : distance.RoundedMiles, distance.Text, distance.Place, near.IsPostcodeDistrict ? $"the {near.Label} area" : near.Label);
}
