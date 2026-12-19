namespace RoleRadar.Core;

/// <summary>
/// A reviewed place outside the UK that adverts name (Places/Data/overseas-places.csv, #83).
/// </summary>
/// <param name="AlsoUk">A UK place has the name too, so it means abroad only with backing (<see cref="OverseasAdverts"/>).</param>
/// <param name="Evidence">What was checked: the adverts and roles naming it, and whether OS Open Names has a UK place of the name.</param>
public sealed record OverseasPlace(string Name, string Country, bool AlsoUk, string Evidence);
