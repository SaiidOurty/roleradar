using RoleRadar.Core;

namespace RoleRadar.Tests;

/// <summary>Round 4, PR 09: fair rules for the order and the format of job dates, with made-up CVs.</summary>
public class CvFairDatesTests
{
    private static readonly DateOnly Today = new(2026, 12, 26);

    private static CvReading Paste(string text) => CvText.Read(CvFile.Pasted(text));

    private static CvCheck Run(string code, CvReading cv) => CvConventions.Check(cv, Today).Single(c => c.Code == code);

    private static CvReading Cv(string experience, string education = "BSc Computer Science, Example University, 2015 – 2018") => Paste(
        $"Sam Example\nsam@example.com\n\nWork experience\n{experience}\n\nEducation\n{education}\n\nSkills\nC#, SQL");

    private const string FreelanceFirst = """
        Freelance .NET developer, Sep 2025 – Present
        - Built a booking system for a gym in C#, used by 300 members
        Developer, Example Ltd, Jan 2026 – Jun 2026
        - Moved 12 services to Azure, cutting hosting costs by 20%
        - Wrote 40 integration tests for the payments API
        Junior developer, Sample Co, Mar 2022 – Aug 2025
        - Fixed 150 support tickets in the first year
        """;

    [Fact]
    public void A_cv_with_an_ongoing_freelance_job_first_passes_the_order_check()
    {
        var order = Run("order", Cv(FreelanceFirst));

        Assert.Equal(CvCheckStatus.Pass, order.Status);
        Assert.Equal("3 dated jobs, newest first.", order.Found);
    }

    [Fact]
    public void A_finished_job_above_an_ongoing_one_is_out_of_order()
    {
        var order = Run("order", Cv("""
            Developer, Example Ltd, Jan 2024 – Jun 2024
            Freelance developer, Sep 2025 – Present
            """));

        Assert.Equal(CvCheckStatus.Fix, order.Status);
    }

    [Fact]
    public void The_ongoing_job_is_the_latest_even_when_a_finished_one_started_later()
    {
        var jobs = CvEvidence.Jobs(Cv(FreelanceFirst), Today);

        Assert.Equal("Sep 2025 – Present", CvJob.Latest(jobs)!.Period!.Text);
        // The latest job has 1 bullet and an older one has 2: the detail check compares the right job.
        Assert.Equal(CvCheckStatus.Fix, CvEvidence.Check(Cv(FreelanceFirst), Today).Single(c => c.Code == "recent").Status);
    }

    [Fact]
    public void May_june_and_july_fit_either_style()
    {
        var full = Run("dates", Cv("Developer, Example Ltd, May 2023 – Present\nTester, Sample Co, September 2021 – April 2023"));
        var shortForm = Run("dates", Cv("Developer, Example Ltd, Jun 2023 – Present\nTester, Sample Co, July 2021 – Sep 2022"));

        Assert.Equal((CvCheckStatus.Pass, "All 2 job dates are written as Month yyyy."), (full.Status, full.Found));
        Assert.Equal((CvCheckStatus.Pass, "All 2 job dates are written as Mon yyyy."), (shortForm.Status, shortForm.Found));
    }

    [Fact]
    public void Degree_years_dont_count_against_the_job_dates()
    {
        var dates = Run("dates", Cv("Developer, Example Ltd, Jan 2022 – Present\nTester, Sample Co, Mar 2019 – Dec 2021", "MSc Data Science, Example University, 2017 – 2019"));

        Assert.Equal(CvCheckStatus.Pass, dates.Status);
    }

    [Fact]
    public void Two_styles_in_the_job_dates_are_still_a_fix()
    {
        var dates = Run("dates", Cv("Developer, Example Ltd, Jan 2022 – Present\nTester, Sample Co, 03/2019 – 12/2021"));

        Assert.Equal(CvCheckStatus.Fix, dates.Status);
        Assert.Equal("Job dates are written 2 ways: Mon yyyy, mm/yyyy.", dates.Found);
    }

    [Theory]
    [InlineData("Sep 21 – Present", 2021, 9, true)]
    [InlineData("Sep '21 – Mar '23", 2021, 9, false)]
    [InlineData("09.2021 – 03.2023", 2021, 9, false)]
    [InlineData("09/21 – 03/23", 2021, 9, false)]
    [InlineData("Jan – Dec 2022", 2022, 1, false)]
    [InlineData("Nov – Feb 2022", 2021, 11, false)]
    [InlineData("Mar 99 – Jun 2001", 1999, 3, false)]
    [InlineData("2019 – ongoing", 2019, 1, true)]
    public void More_ways_of_writing_a_date_are_read(string text, int year, int month, bool ongoing)
    {
        var range = Assert.Single(CvDates.In([$"Developer, Example Ltd, {text}"], Today));

        Assert.Equal((new DateOnly(year, month, 1), ongoing), (range.Start, range.Ongoing));
    }

    [Fact]
    public void A_job_date_that_cant_be_read_is_shown_not_skipped()
    {
        var dates = Run("dates", Cv("Developer, Example Ltd, Jan 2022 – Present\nTester, Sample Co, Spring 2019 – Autumn 2021\n- Cut test time by 40% - 2 hours a day"));

        Assert.Contains("We couldn't read this date: \"Tester, Sample Co, Spring 2019 – Autumn 2021\".", dates.Found);
        Assert.DoesNotContain("40%", dates.Found);   // a bullet isn't taken for a date
    }

    [Fact]
    public void Words_that_start_like_a_month_arent_dates()
    {
        Assert.DoesNotContain(CvDates.In(["Marketing 2019 – 2020 budget review"], Today), r => r.Styles.Any(s => s.StartsWith("Mon", StringComparison.Ordinal)));
        Assert.Empty(CvDates.In(["Decreased 20 – 25% of costs"], Today));
    }

    [Fact]
    public void A_last_job_that_ended_long_ago_gets_a_kind_note_and_no_marks_off()
    {
        var ended = Cv("Developer, Example Ltd, Jan 2020 – Mar 2023\nTester, Sample Co, Jan 2018 – Dec 2019");
        var since = Run("since", ended);

        Assert.Equal(CvCheckStatus.Note, since.Status);   // notes aren't graded
        Assert.StartsWith("Your latest job ended in Mar 2023, 45 months ago.", since.Found);
        Assert.Contains("a line saying so helps", since.Found);
        Assert.Equal("Your latest job is ongoing.", Run("since", Cv(FreelanceFirst)).Found);
        Assert.Equal("Your latest job ended in Aug 2026.", Run("since", Cv("Developer, Example Ltd, Jan 2024 – Aug 2026")).Found);
    }
}
