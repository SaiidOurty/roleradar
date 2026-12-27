using RoleRadar.Core;

namespace RoleRadar.Tests;

/// <summary>Round 3, CV1: what a parser sees in a CV, and warnings for columns, scans and headers.</summary>
public class CvTextTests
{
    [Fact]
    public void A_one_column_cv_reads_cleanly_into_its_sections()
    {
        var reading = CvText.Read(CvFixtures.OneColumn());

        Assert.Empty(reading.Warnings);
        Assert.Equal([CvSectionKind.Top, CvSectionKind.Profile, CvSectionKind.Experience, CvSectionKind.Skills, CvSectionKind.Education],
            reading.Sections.Select(s => s.Kind));
        // The right-aligned date stays on its job's line.
        Assert.Contains("Software Engineer, Example Retail Ltd Jan 2023 – Present", reading.Section(CvSectionKind.Experience)!.Lines);
        Assert.Equal("Alex Example", reading.Section(CvSectionKind.Top)!.Lines[0]);
    }

    [Fact]
    public void A_two_column_cv_warns_and_shows_the_sides_mixed_as_a_parser_reads_them()
    {
        var reading = CvText.Read(CvFixtures.TwoColumn());

        Assert.Contains(CvWarning.Columns, reading.Warnings);
        // The sidebar's "C#" and the main column's third line come out as one line.
        Assert.Contains("C# Mentored three junior developers through their first production releases", reading.Lines);
    }

    [Fact]
    public void An_image_only_pdf_warns_that_it_cant_be_read()
    {
        var reading = CvText.Read(CvFixtures.ImageOnly());

        Assert.Equal([CvWarning.ImageOnly], reading.Warnings);
    }

    [Fact]
    public void Text_repeated_at_the_top_of_each_page_is_a_header()
    {
        var reading = CvText.Read(CvFixtures.ContactInHeader());

        Assert.Contains(CvWarning.HeaderOrFooter, reading.Warnings);
        Assert.DoesNotContain(CvWarning.NoContactInText, reading.Warnings);
    }

    [Fact]
    public void No_email_or_phone_in_the_text_warns()
    {
        var reading = CvText.Read(CvFile.Pasted("Profile\nDeveloper with five years of C#.\nExperience\nEngineer at Example Ltd"));

        Assert.Equal([CvWarning.NoContactInText], reading.Warnings);
        Assert.Equal([CvSectionKind.Profile, CvSectionKind.Experience], reading.Sections.Select(s => s.Kind));
    }

    [Theory]
    [InlineData("WORK EXPERIENCE", false, CvSectionKind.Experience)]
    [InlineData("Education & Qualifications:", false, CvSectionKind.Education)]
    [InlineData("Key Skills", false, CvSectionKind.Skills)]
    [InlineData("Volunteering", false, CvSectionKind.Other)]
    [InlineData("Open Source", true, CvSectionKind.Other)]      // bold and short: a heading Ping doesn't know
    [InlineData("Open Source", false, null)]
    [InlineData("Experience building APIs for five years in fintech", false, null)]   // a sentence, not a heading
    [InlineData("2019", true, null)]
    public void Headings_are_known_wording_or_short_bold_lines(string line, bool bold, CvSectionKind? kind) =>
        Assert.Equal(kind, CvText.HeadingKind(line, bold));
}
