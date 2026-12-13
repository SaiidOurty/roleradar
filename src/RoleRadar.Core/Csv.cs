using System.Text;

namespace RoleRadar.Core;

/// <summary>Reads CSV, and writes rows as CSV that Excel, Numbers and Google Sheets open correctly.</summary>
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

    /// <summary>Reads CSV records, honouring quoted fields with commas, doubled quotes and line breaks.</summary>
    public static IEnumerable<List<string>> Read(IEnumerable<string> lines)
    {
        var fields = new List<string>();
        var field = new StringBuilder();
        var quoted = false;
        foreach (var line in lines)
        {
            for (var i = 0; i < line.Length; i++)
            {
                var ch = line[i];
                if (quoted)
                {
                    if (ch != '"') field.Append(ch);
                    else if (i + 1 < line.Length && line[i + 1] == '"') { field.Append('"'); i++; }
                    else quoted = false;
                }
                else if (ch == '"') quoted = true;
                else if (ch == ',') { fields.Add(field.ToString()); field.Clear(); }
                else field.Append(ch);
            }
            if (quoted) { field.Append(' '); continue; }   // a quoted field runs on to the next line
            fields.Add(field.ToString());
            field.Clear();
            yield return fields;
            fields = [];
        }
    }
}
