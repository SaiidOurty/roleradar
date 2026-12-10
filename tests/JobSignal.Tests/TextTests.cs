using JobSignal.Core;

namespace JobSignal.Tests;

public class TextTests
{
    [Theory]
    [InlineData("Senior C# Developer - Remote - £70k", "Senior .NET Software Engineer")]
    [InlineData("Snr C# Engineer (Hybrid)", "Senior C# Developer")]
    public void Agency_rewrites_of_the_same_title_are_similar(string a, string b)
    {
        var sim = Text.Jaccard(Text.TitleTokens(a), Text.TitleTokens(b));
        Assert.True(sim >= 0.5, $"Expected >= 0.5 but was {sim:F2}");
    }

    [Fact]
    public void Canonicalise_maps_tech_names_and_strips_salaries()
    {
        Assert.Equal("aspdotnet core csharp dev", Text.Canonicalise("ASP.NET Core / C# dev £55,000"));
    }

    [Fact]
    public void Title_tokens_drop_work_pattern_noise()
    {
        var tokens = Text.TitleTokens("Junior .NET Developer - Fully Remote - Immediate Start");
        Assert.Equal(new HashSet<string> { "junior", "dotnet", "dev", "fully" }, tokens.ToHashSet());
    }

    [Fact]
    public void Jaccard_of_identical_sets_is_one_and_of_disjoint_sets_is_zero()
    {
        var a = new HashSet<string> { "x", "y" };
        Assert.Equal(1, Text.Jaccard(a, new HashSet<string> { "y", "x" }));
        Assert.Equal(0, Text.Jaccard(a, new HashSet<string> { "z" }));
        Assert.Equal(0, Text.Jaccard(new HashSet<string>(), new HashSet<string>()));
    }

    [Fact]
    public void Shingles_ignore_stopwords_and_case()
    {
        var a = Text.Shingles("The team builds APIs in C# for the NHS");
        var b = Text.Shingles("team BUILDS apis C# NHS");
        Assert.Equal(1, Text.Jaccard(a, b));
    }

    [Theory]
    [InlineData("Searchability Ltd", "searchability")]
    [InlineData("SoCode Recruitment Limited", "socode recruitment")]
    [InlineData("  ", "")]
    public void Poster_key_strips_company_suffixes(string input, string expected) =>
        Assert.Equal(expected, Text.PosterKey(input));
}
