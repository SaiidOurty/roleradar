using RoleRadar.Core;

namespace RoleRadar.Tests;

/// <summary>Round 4, PR 01: a job's dates pushed onto a second line by a long title are read as one period.</summary>
public class CvWrappedDatesTests
{
    private static readonly DateOnly Today = new(2026, 12, 28);

    // Made up: no real person, employer or CV.
    private const string Wrapped = """
        Experience
        Senior Developer, Example Health Ltd · Jul 2023 – Present
        - Built a booking service used by 4,000 patients a week.
        - Cut report run time from 2 hours to 10 minutes.
        Finance Systems Analyst / SQL Developer / Software Developer — Example Law LLP (law firm) · Sep 2019 – Jun
        2023
        - Wrote SQL Server reports for 300 fee earners.
        - Automated month-end billing, saving 2 days a month.
        - Moved 14 legacy Access databases to SQL Server.
        Support Analyst, Example Retail plc · Jan 2017 – May 2019
        - Resolved 40 tickets a week across 3 stores.
        """;

    private static CvReading Read(string text) => CvText.Read(CvFile.Pasted(text));

    private static CvCheck Run(string code, CvReading cv) => CvConventions.Check(cv, Today).Single(c => c.Code == code);

    [Fact]
    public void A_date_range_wrapped_onto_the_next_line_is_read_as_one_job_with_its_own_bullets()
    {
        var jobs = CvEvidence.Jobs(Read(Wrapped), Today);

        Assert.Equal(3, jobs.Count);
        Assert.Equal(new DateOnly(2019, 9, 1), jobs[1].Period?.Start);
        Assert.Equal(new[] { 2, 3, 1 }, jobs.Select(j => j.Bullets.Count));
        Assert.Contains("Wrote SQL Server reports for 300 fee earners.", jobs[1].Bullets);
    }

    [Fact]
    public void A_wrapped_date_range_leaves_no_false_gap_and_keeps_its_end_date()
    {
        var cv = Read(Wrapped);

        Assert.Contains(cv.Lines, l => l.EndsWith("Sep 2019 – Jun 2023", StringComparison.Ordinal));
        Assert.DoesNotContain("2023", cv.Lines);
        Assert.Equal(CvCheckStatus.Pass, Run("gaps", cv).Status);
        Assert.Equal(CvCheckStatus.Pass, Run("order", cv).Status);
        var period = CvDates.In(cv.Lines, Today).Single(r => r.Start == new DateOnly(2019, 9, 1));
        Assert.Equal(new DateOnly(2023, 6, 1), period.End);
    }

    [Theory]
    [InlineData("Analyst, Example Co · Sep 2019 –", "Present")]
    [InlineData("Analyst, Example Co · Sep 2019 – Jun", "2023")]
    [InlineData("Analyst, Example Co · Sep 2019 -", "Jun 2023")]
    [InlineData("Analyst, Example Co · Sep 2019", "– Jun 2023")]
    [InlineData("Analyst, Example Co · 2019 to", "2023")]
    public void The_rest_of_a_date_on_the_next_line_completes_the_range(string line, string next) =>
        Assert.True(CvDates.WrapsOnto(line, next));

    [Theory]
    [InlineData("Analyst, Example Co · Sep 2019 – Jun", "Led a team of 4 analysts.")]
    [InlineData("AWS Certified Cloud Practitioner, 2019", "– 2021 Azure Fundamentals, passed first time")]
    [InlineData("Analyst, Example Co · Sep 2019 – Jun 2023", "2024 London marathon finisher")]
    [InlineData("Analyst, Example Co · Jan 2020 – Present", "Present")]
    [InlineData("", "2023")]
    public void A_next_line_that_doesnt_finish_a_date_is_left_alone(string line, string next) =>
        Assert.False(CvDates.WrapsOnto(line, next));

    [Fact]
    public void An_open_ended_range_wrapped_before_present_is_still_current()
    {
        var cv = Read("""
            Experience
            Freelance Software Developer and Data Consultant — Example Studio · Mar 2024 –
            Present
            - Built 6 reporting dashboards for small charities.
            """);

        var job = Assert.Single(CvEvidence.Jobs(cv, Today));
        Assert.Equal(new DateOnly(2024, 3, 1), job.Period?.Start);
        Assert.Single(job.Bullets);
        Assert.Equal(new DateOnly(2026, 12, 1), CvDates.In(cv.Lines, Today).Single().End);
    }
}
