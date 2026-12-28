using RoleRadar.Core;

namespace RoleRadar.Tests;

/// <summary>
/// Made-up CVs (no real people) shaped the way pdf.js reads a PDF: text runs with their place on an A4 page, in points
/// from the top left (round 3, CV1). Each has the findings it should give, in <see cref="CvTextTests"/>.
/// </summary>
public static class CvFixtures
{
    public const double A4Width = 595, A4Height = 842;

    private static CvTextItem At(string text, double x, double y, int page = 1, bool bold = false, double width = 0) =>
        new(text, x, y, width > 0 ? width : text.Length * 5.5, 11, page, bold);

    /// <summary>One column, standard headings, contact details in the body: reads cleanly.</summary>
    public static CvFile OneColumn()
    {
        var y = 50.0;
        var items = new List<CvTextItem>();
        void Line(string text, bool bold = false, double x = 56) { items.Add(At(text, x, y, bold: bold)); y += 16; }
        Line("Alex Example", bold: true);
        Line("alex.example@example.com · 07700 900123 · linkedin.com/in/alex-example · Leeds");
        Line("Profile", bold: true);
        Line("C# developer with four years building ASP.NET Core APIs for retail and finance clients.");
        Line("Experience", bold: true);
        items.Add(At("Software Engineer, Example Retail Ltd", 56, y, bold: true));
        items.Add(At("Jan 2023 – Present", 450, y)); y += 16;   // a right-aligned date: not a column
        Line("• Cut checkout API response time by 40% by adding Redis caching.");
        Line("• Led the move of 12 services from .NET Framework to .NET 8.");
        items.Add(At("Junior Developer, Example Finance plc", 56, y, bold: true));
        items.Add(At("Sep 2021 – Dec 2022", 450, y)); y += 16;
        Line("• Built reporting endpoints used by 300 staff.");
        Line("Skills", bold: true);
        Line("C#, ASP.NET Core, Entity Framework, SQL Server, Azure, Docker");
        Line("Education", bold: true);
        Line("BSc Computer Science, University of Example, 2021");
        return new CvFile(CvFileKind.Pdf, 1, A4Width, A4Height, items);
    }

    /// <summary>A sidebar of skills and contact on the left, experience on the right: a parser reads across both.</summary>
    public static CvFile TwoColumn()
    {
        var items = new List<CvTextItem>();
        string[] left = ["Sam Sample", "sam@example.com", "Skills", "C#", "SQL Server", "Azure", "Docker", "Languages", "English", "French"];
        string[] right =
        [
            "Experience",
            "Backend developer building payment services in C# for a UK fintech",
            "Designed an event-driven ledger handling two million transactions a day",
            "Mentored three junior developers through their first production releases",
            "Moved the team from manual releases to automated pipelines in Azure DevOps",
            "Education",
            "MSc Software Engineering from the University of Sample with distinction",
            "Wrote a dissertation on testing distributed systems with contract tests",
            "Projects",
            "Open-source library for parsing UK postcodes used by several small charities",
        ];
        for (var i = 0; i < Math.Max(left.Length, right.Length); i++)
        {
            var y = 60 + i * 18;
            if (i < left.Length) items.Add(At(left[i], 40, y, bold: left[i] is "Sam Sample" or "Skills" or "Languages", width: 90));
            if (i < right.Length) items.Add(At(right[i], 220, y, bold: right[i] is "Experience" or "Education" or "Projects"));
        }
        return new CvFile(CvFileKind.Pdf, 1, A4Width, A4Height, items);
    }

    /// <summary>A scanned CV: two pages and only a stray page number as text.</summary>
    public static CvFile ImageOnly() =>
        new(CvFileKind.Pdf, 2, A4Width, A4Height, [At("1", 290, 820), At("2", 290, 820, page: 2)]);

    /// <summary>Two pages with the name and contact details in a header on each page, and page numbers in the footer.</summary>
    public static CvFile ContactInHeader()
    {
        var items = new List<CvTextItem>();
        for (var page = 1; page <= 2; page++)
        {
            items.Add(At("Jo Specimen · jo@example.com · 07700 900456", 56, 20, page));
            items.Add(At($"Page {page} of 2", 260, 815, page));
            items.Add(At(page == 1 ? "Experience" : "Education", 56, 80, page, bold: true));
            items.Add(At(page == 1 ? "Data engineer building pipelines in Python and SQL for a logistics firm" : "BSc Mathematics, University of Specimen", 56, 100, page));
            for (var i = 0; i < 4; i++)
                items.Add(At("• Moved nightly reports from spreadsheets to a tested Python pipeline, saving the team a day a week", 56, 120 + i * 16, page));
        }
        return new CvFile(CvFileKind.Pdf, 2, A4Width, A4Height, items);
    }
}
