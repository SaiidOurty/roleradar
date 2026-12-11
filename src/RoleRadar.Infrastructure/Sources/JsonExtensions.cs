using System.Globalization;
using System.Text.Json;

namespace RoleRadar.Infrastructure.Sources;

internal static class JsonExtensions
{
    public static string? Str(this JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) ? v.ValueKind switch
        {
            JsonValueKind.String => v.GetString(),
            JsonValueKind.Number => v.GetRawText(),
            _ => null,
        } : null;

    public static decimal? Dec(this JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDecimal(out var d) && d > 0
            ? d
            : null;

    /// <summary>A whole number, zero included (a count, unlike a salary, can be 0).</summary>
    public static int? Int(this JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) && i >= 0 ? i : null;

    /// <summary>Reed dates are dd/MM/yyyy.</summary>
    public static DateTimeOffset? UkDate(this JsonElement e, string name) =>
        DateTime.TryParseExact(e.Str(name), "dd/MM/yyyy", CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var d)
            ? new DateTimeOffset(d, TimeSpan.Zero)
            : null;
}
