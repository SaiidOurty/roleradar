using RoleRadar.Core;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>Round 3, PR 09: a search for several words finds titles with all of them, exact phrase first.</summary>
public class TitleSearchTests
{
    [Fact]
    public void Csharp_software_engineer_finds_only_titles_with_all_three_words()
    {
        // Live on 26 Dec this search returned 123 roles, many without C#: ".NET Developer" matched because the
        // grouping words treat C# as .NET, engineer as developer and drop "software".
        var exact = Role(Listing("C# Software Engineer"));
        var reordered = Role(Listing("Software Engineer (C#, Azure)"));
        var dotnet = Role(Listing(".NET Developer"));
        var noCsharp = Role(Listing("Senior Software Engineer"));
        var developer = Role(Listing("C# Software Developer"));

        var found = new RoleQuery(Q: "C# Software Engineer").Apply([exact, reordered, dotnet, noCsharp, developer]).ToList();

        Assert.Equal([exact, reordered], found);
    }

    [Fact]
    public void The_exact_phrase_comes_first_and_the_rest_keep_their_order()
    {
        var reordered = Role(Listing("Software Engineer - C#"));
        var exact = Role(Listing("Senior C# Software Engineer"));
        var query = new RoleQuery(Q: "C# Software Engineer");

        Assert.Equal([exact, reordered], query.PhraseFirst([reordered, exact]).ToList());
    }

    [Fact]
    public void With_no_title_having_every_word_roles_with_some_of_them_show_and_say_so()
    {
        var python = Role(Listing("Python Developer"));
        var data = Role(Listing("Data Analyst"));

        var (roles, someWords) = new RoleQuery(Q: "Python Haskell").ApplyOrSomeWords([python, data]);

        Assert.True(someWords);
        Assert.Equal([python], roles);
    }

    [Fact]
    public void When_a_title_has_every_word_there_is_no_fallback()
    {
        var both = Role(Listing("Python Data Engineer"));
        var one = Role(Listing("Python Developer"));

        var (roles, someWords) = new RoleQuery(Q: "python data").ApplyOrSomeWords([both, one]);

        Assert.False(someWords);
        Assert.Equal([both], roles);
    }

    [Theory]
    [InlineData("engineers", "Software Engineer", true)]
    [InlineData("C#", "C#/.NET Developer", true)]
    [InlineData("C#", ".NET Developer", false)]
    [InlineData(".net", "Senior .NET Developer", true)]
    [InlineData("data and analytics", "Head of Data & Analytics", true)]
    public void Words_match_whole_words_with_plurals(string search, string title, bool matches) =>
        Assert.Equal(matches, TitleSearch.Matches(title, TitleSearch.Words(search)));
}
