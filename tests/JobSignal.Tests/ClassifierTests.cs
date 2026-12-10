using JobSignal.Core;

namespace JobSignal.Tests;

public class ClassifierTests
{
    [Theory]
    [InlineData("Graduate Software Engineer", Seniority.Junior)]
    [InlineData("Mid-level .NET Developer", Seniority.Mid)]
    [InlineData("Snr C# Developer", Seniority.Senior)]
    [InlineData("Lead Engineer - Blazor", Seniority.Lead)]
    [InlineData(".NET Developer", Seniority.Unknown)]
    public void Seniority_is_read_from_the_title(string title, Seniority expected) =>
        Assert.Equal(expected, SeniorityClassifier.FromTitle(title));

    [Theory]
    [InlineData("Noir Recruitment", PosterType.Agency)]
    [InlineData("Harvey Talent Partners", PosterType.Agency)]
    [InlineData("Ocado Technology", PosterType.Unknown)]
    [InlineData("Capgemini Consulting", PosterType.Unknown)]
    public void Agency_detection_is_conservative(string company, PosterType expected) =>
        Assert.Equal(expected, AgencyDetector.Classify(company));

    [Fact]
    public void Job_board_flag_overrides_name_heuristic() =>
        Assert.Equal(PosterType.DirectEmployer, AgencyDetector.Classify("Talent Ltd", PosterType.DirectEmployer));

    [Theory]
    [InlineData("Message us on WhatsApp to start today", "scam.messaging-app")]
    [InlineData("A small training fee of £99 is required", "scam.upfront-fee")]
    [InlineData("Salary is paid weekly in USDT crypto", "scam.crypto")]
    [InlineData("Send your CV to hiring.manager123@gmail.com", "scam.personal-email")]
    [InlineData("No experience needed! Earn £500 per day", "scam.too-good")]
    public void Scam_patterns_are_flagged(string text, string expectedCode) =>
        Assert.Contains(ScamDetector.Check(text), f => f.Code == expectedCode);

    [Fact]
    public void Ordinary_advert_has_no_scam_flags() =>
        Assert.Empty(ScamDetector.Check(TestData.CloudPlatformAd + " Apply via our careers page at careers@acme.co.uk."));
}
