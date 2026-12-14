namespace RoleRadar.Core;

/// <summary>
/// Where a visitor is, for measuring distances: <see cref="Label"/> is what links carry (<c>near=</c>) and always resolves
/// back to the same <see cref="Point"/>; <see cref="Description"/> tells the visitor what was used.
/// </summary>
public sealed record VisitorLocation(string Label, GeoPoint Point, bool IsPostcodeDistrict)
{
    /// <summary>"Using the CB2 area" or "Using Newport, Isle of Wight": never a full postcode, which is never kept.</summary>
    public string Description => IsPostcodeDistrict ? $"Using the {Label} area" : $"Using {Label}";
}
