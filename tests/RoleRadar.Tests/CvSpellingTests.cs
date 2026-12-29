using RoleRadar.Core;

namespace RoleRadar.Tests;

/// <summary>Round 4, PR 10: words to check against a British English word list, never marked. Made-up CVs only.</summary>
public class CvSpellingTests
{
    private static readonly DateOnly Today = new(2026, 12, 26);

    private static CvReading Paste(string text) => CvText.Read(CvFile.Pasted(text));

    private const string Clean = """
        Priya Example
        priya@example.com · linkedin.com/in/priya-example
        Profile
        Backend developer who enjoys refactoring legacy codebases and mentoring juniors.
        Work experience
        Senior developer, Example Ltd, Jan 2022 – Present
        - Organised the move of 12 microservices to Kubernetes, cutting deployment time by 40%
        - Analysed slow PostgreSQL queries and optimised the checkout API, halving response times
        - Recognised by the CTO for running the on-call rota and writing runbooks
        Developer, Sample Co, Mar 2019 – Dec 2021
        - Built a React frontend and a .NET backend for the customer dashboard
        - Introduced automated tests in GitHub Actions, catching 30 regressions a quarter
        Education
        BSc Computer Science, University of Example, 2015 – 2018
        Skills
        C#, .NET, SQL, Azure, Docker, Kubernetes, React, TypeScript
        """;

    [Fact]
    public void A_well_spelt_cv_has_no_words_to_check()
    {
        var cv = Paste(Clean);

        Assert.Empty(CvSpelling.Unknown(cv, Today));
        var check = CvConventions.Check(cv, Today).Single(c => c.Code == "spelling");
        Assert.Equal((CvCheckStatus.Note, "Every word we checked is in a British English word list."), (check.Status, check.Found));
    }

    [Fact]
    public void Misspelt_words_are_listed_with_no_marks_off()
    {
        var cv = Paste(Clean
            .Replace("Organised the move", "Recieved and organised the move")
            .Replace("and optimised", "and optimsied")
            .Replace("customer dashboard", "custmer dashboard and seperate reports"));

        Assert.Equal(["custmer", "optimsied", "recieved", "seperate"], CvSpelling.Unknown(cv, Today).Order());
        var check = CvConventions.Check(cv, Today).Single(c => c.Code == "spelling");
        Assert.Equal(CvCheckStatus.Note, check.Status);   // notes are never graded
        Assert.StartsWith("Not in our British English word list: ", check.Found);
    }

    [Fact]
    public void Names_places_and_the_contact_lines_are_skipped()
    {
        var cv = Paste("""
            Siobhan Ní Example
            siobhan@example.co.uk · github.com/sni-example
            Work experience
            Developer, Llanfair Digital, Jan 2022 – Present
            - Led the Wrexham office's move to Azure for Gwynedd Council
            Education
            BSc, Example University, 2018 – 2021
            Skills
            C#, SQL
            """);

        Assert.Empty(CvSpelling.Unknown(cv, Today));
    }

    [Fact]
    public void The_list_is_british()
    {
        Assert.Empty(CvSpelling.Unknown(Paste("Work experience\nDeveloper, Example Ltd, Jan 2022 – Present\n- Organised the colour scheme and analysed results"), Today));
        Assert.Equal(["analyzed", "color"], CvSpelling.Unknown(Paste("Work experience\nDeveloper, Example Ltd, Jan 2022 – Present\n- Picked the color scheme and analyzed results"), Today).Order());
    }
}
