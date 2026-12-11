using System.Text;

namespace RoleRadar.Core;

/// <summary>Writes rows as CSV that Excel, Numbers and Google Sheets open correctly.</summary>
public static class Csv
{
    /// <summary>
    /// The rows as CSV text, starting with a byte-order mark so Excel reads "£" and "–" as UTF-8.
    /// Cells holding a comma, quote or line break are quoted. A cell starting with =, +, - or @ gets a leading
    /// apostrophe: job titles and advertiser names come from adverts, and a spreadsheet would run those as formulas.
    /// </summary>
    public static string Write(IEnumerable<IReadOnlyList<string?>> rows)
    {
        var text = new StringBuilder("﻿");
        foreach (var row in rows)
            text.Append(string.Join(",", row.Select(Cell))).Append("\r\n");
        return text.ToString();
    }

    private static string Cell(string? value)
    {
        var cell = value ?? "";
        if (cell.Length > 0 && cell[0] is '=' or '+' or '-' or '@' or '\t' or '\r') cell = "'" + cell;
        return cell.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? $"\"{cell.Replace("\"", "\"\"")}\"" : cell;
    }
}
