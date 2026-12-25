using System.Text.Json;
using System.Text.Json.Serialization;

namespace RoleRadar.Core;

/// <summary>
/// Where an application has got to (F4, #34), in journey order. Offer and Rejected close it. Saved as lower-case words
/// ("interview"), so an exported file reads plainly; a word this version doesn't know reads as Applied.
/// </summary>
[JsonConverter(typeof(ApplicationStatusJson))]
public enum ApplicationStatus { Interested, Applied, Interview, Offer, Rejected }

/// <summary>One step of an application's history: the status it moved to and when.</summary>
public sealed record StatusChange(ApplicationStatus Status, DateTimeOffset At);

/// <summary>The tracker's overview: how many applications are at each status (journey order) and which follow-ups are due.</summary>
public sealed record TrackerOverview(IReadOnlyList<(ApplicationStatus Status, int Count)> ByStatus, IReadOnlyList<AppliedRole> FollowUpsDue)
{
    /// <summary>Applications not yet closed by an offer or a rejection.</summary>
    public int Active => ByStatus.Where(s => s.Status is not (ApplicationStatus.Offer or ApplicationStatus.Rejected)).Sum(s => s.Count);
}

/// <summary>Writes a status as its lower-case name; reads any known name (any case) or number, and anything else as Applied.</summary>
public sealed class ApplicationStatusJson : JsonConverter<ApplicationStatus>
{
    public override ApplicationStatus Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => reader.TokenType switch
    {
        JsonTokenType.String when Enum.TryParse<ApplicationStatus>(reader.GetString(), ignoreCase: true, out var s) && Enum.IsDefined(s) => s,
        JsonTokenType.Number when reader.TryGetInt32(out var n) && Enum.IsDefined((ApplicationStatus)n) => (ApplicationStatus)n,
        JsonTokenType.String or JsonTokenType.Number => ApplicationStatus.Applied,
        _ => throw new JsonException("A status is a word."),
    };

    public override void Write(Utf8JsonWriter writer, ApplicationStatus value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToString().ToLowerInvariant());
}
