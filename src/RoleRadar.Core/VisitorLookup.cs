namespace RoleRadar.Core;

/// <summary>How a visitor's place lookup ended.</summary>
public enum VisitorLookupStatus
{
    /// <summary>A location to measure from (<see cref="VisitorLookup.Location"/>).</summary>
    Found,
    /// <summary>Several places fit: the visitor picks one of <see cref="VisitorLookup.Choices"/>.</summary>
    Choose,
    NotFound,
    /// <summary>A county, region or country: too large to measure distances from.</summary>
    TooBroad,
    /// <summary>Empty, too long, or not a place at all.</summary>
    Invalid,
    /// <summary>Too many lookups this minute: try again shortly.</summary>
    Busy,
    /// <summary>The lookup service couldn't be reached.</summary>
    Unavailable,
}

/// <summary>
/// The answer to a visitor's place lookup: a location, or choices, or a message ready to show. Nothing here is an
/// error page: every outcome has words for the visitor, and the rest of the page keeps working without distances.
/// </summary>
public sealed record VisitorLookup(VisitorLookupStatus Status, string Message)
{
    public const int MaxChoices = 5;
    internal const string EnterAPlace = "Enter a UK town, city or postcode.";
    internal const string TooLong = "That's too long for a place: enter a town, city or postcode district.";

    public VisitorLocation? Location { get; init; }

    /// <summary>Labels to pick from (each one resolves to its own place), at most <see cref="MaxChoices"/>.</summary>
    public IReadOnlyList<string> Choices { get; init; } = [];

    /// <summary>The visitor typed a whole postcode; only its district was used.</summary>
    public bool WasFullPostcode { get; init; }

    public bool Found => Status == VisitorLookupStatus.Found;

    public static VisitorLookup At(VisitorLocation location) => new(VisitorLookupStatus.Found, location.Description) { Location = location };

    public static VisitorLookup Choose(string name, IReadOnlyList<string> choices, bool onlySmallPlaces) =>
        new(VisitorLookupStatus.Choose, onlySmallPlaces
            ? $"We only know {name} as a smaller place. Is it one of these?"
            : $"There's more than one {name}. Which one do you mean?") { Choices = choices };

    public static VisitorLookup NotFound(string what) =>
        new(VisitorLookupStatus.NotFound, $"We couldn't find {what}. Try a nearby town, or a postcode district such as CB2.");

    public static VisitorLookup TooBroad(string name) =>
        new(VisitorLookupStatus.TooBroad, $"{name} is too large an area to measure distances from. Try a town in it.");

    public static VisitorLookup Invalid(string message) => new(VisitorLookupStatus.Invalid, message);

    public static readonly VisitorLookup Busy = new(VisitorLookupStatus.Busy,
        "Location search is busy just now. Try again in a minute; roles are shown without distances.");

    public static readonly VisitorLookup Unavailable = new(VisitorLookupStatus.Unavailable,
        "Location search is unavailable just now. Roles are shown without distances.");
}
