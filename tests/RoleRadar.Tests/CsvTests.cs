using RoleRadar.Core;
using RoleRadar.Web.Components.Shared;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

public class CsvTests
{
    private static string[] Lines(string csv) => csv.TrimStart('\uFEFF').Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

    [Fact]
    public void Cells_with_commas_quotes_or_line_breaks_are_quoted()
    {
        var csv = Csv.Write([["plain", "a, b", "say \"hi\"", "two\nlines", null]]);

        Assert.StartsWith("\uFEFF", csv);                       // so Excel reads £ as UTF-8
        Assert.Equal("plain,\"a, b\",\"say \"\"hi\"\"\",\"two\nlines\",\r\n", csv[1..]);
    }

    [Fact]
    public void Reading_returns_what_writing_wrote()
    {
        var rows = Csv.Read(Csv.Write([["plain", "a, b", "say \"hi\"", ""]]).TrimStart('\uFEFF').Split("\r\n")).ToList();

        Assert.Equal(["plain", "a, b", "say \"hi\"", ""], rows[0]);
    }

    [Theory]
    [InlineData("=HYPERLINK(\"http://evil\")")]
    [InlineData("+44 20 7946 0000")]
    [InlineData("-1+1")]
    [InlineData("@SUM(A1)")]
    public void Text_a_spreadsheet_would_run_as_a_formula_is_defused(string cell) =>
        Assert.StartsWith("'", Lines(Csv.Write([[cell]]))[0].TrimStart('"'));

    [Fact]
    public void The_applications_spreadsheet_has_a_row_per_application_with_its_status_and_link()
    {
        var listing = Listing(company: "Hays", location: "Leeds");
        var snapshot = MarketAnalyzer.Analyze([listing], Now);
        var role = Assert.Single(snapshot.Roles);
        var applied = Applications.Record(role.Cluster, "Hays", Now.AddDays(-2));
        var gone = new AppliedRole("gone", "Old Role", ["reed:none"], null, Now.AddDays(-30));

        var lines = Lines(AppliedRow.ToCsv([AppliedRow.For(applied, snapshot), AppliedRow.For(gone, snapshot)], Now, new Uri("https://roleradar.example/")));

        Assert.Equal("Role,Location,Stage,Applied,Through,Status,Follow up,Notes,Link", lines[0]);
        Assert.Equal($"Senior .NET Developer,Leeds,Applied,{Now.AddDays(-2):yyyy-MM-dd},Hays,Still advertised,{Now.AddDays(5):yyyy-MM-dd},,https://roleradar.example/roles/{Uri.EscapeDataString(role.Cluster.Key)}", lines[1]);
        Assert.Equal($"Old Role,,Applied,{Now.AddDays(-30):yyyy-MM-dd},Not noted,No longer tracked,,,", lines[2]);
    }

    [Fact]
    public void An_application_whose_advert_reed_has_closed_says_so()
    {
        // #165: Reed's search still returned it, but its details call had no job.
        var listing = Listing(company: "Hays", location: "Leeds");
        listing.ClosedAt = Now.AddHours(-1);
        var snapshot = MarketAnalyzer.Analyze([listing], Now) with { LiveSince = Now.AddDays(-3) };
        var applied = Applications.Record(Assert.Single(snapshot.Roles).Cluster, "Hays", Now.AddDays(-2));

        Assert.Equal("Advert closed", AppliedRow.For(applied, snapshot).StatusText(Now));
    }
}
