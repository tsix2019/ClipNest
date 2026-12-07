using ClipNest.Core.Launcher;

namespace ClipNest.Core.Tests;

public class LauncherMatcherTests
{
    private static MatchResult? M(string query, string text) => Matcher.Match(query, new MatchTarget(text));

    [Fact]
    public void Initials_of_words_match()
    {
        var r = M("vsc", "Visual Studio Code");
        Assert.NotNull(r);
        Assert.Equal([0, 7, 14], r.Positions);
    }

    [Fact]
    public void No_match_returns_null() => Assert.Null(M("qq", "微信"));

    [Fact]
    public void Empty_query_matches_everything() => Assert.Equal(0, M("  ", "Anything")!.Score);

    [Theory]
    [InlineData("wx")]
    [InlineData("weixin")]
    [InlineData("wxin")]
    [InlineData("微信")]
    [InlineData("WX")]
    public void Pinyin_forms_match_han(string query)
    {
        var r = M(query, "微信");
        Assert.NotNull(r);
        Assert.Equal([0, 1], r.Positions);
    }

    [Fact]
    public void Mixed_han_and_latin_names_match_by_initials()
    {
        Assert.NotNull(M("wps", "WPS Office"));
        Assert.NotNull(M("qywx", "企业微信"));
        Assert.NotNull(M("bdwp", "百度网盘"));
    }

    [Fact]
    public void Word_start_beats_middle_of_word()
    {
        Assert.True(M("code", "Visual Studio Code")!.Score > M("code", "Decode Tool")!.Score);
    }

    [Fact]
    public void Prefix_beats_later_match()
    {
        Assert.True(M("note", "Notepad")!.Score > M("note", "OneNote")!.Score);
    }

    [Fact]
    public void Exact_beats_prefix()
    {
        Assert.True(M("word", "Word")!.Score > M("word", "WordPad")!.Score);
    }

    [Fact]
    public void Terms_match_in_any_order()
    {
        Assert.NotNull(M("studio code", "Visual Studio Code"));
        Assert.NotNull(M("code studio", "Visual Studio Code"));
        Assert.Null(M("code python", "Visual Studio Code"));
    }

    [Fact]
    public void Consecutive_letters_beat_scattered_ones()
    {
        Assert.True(M("term", "Windows Terminal")!.Score > M("term", "Task Explorer Remote Manager")!.Score);
    }

    [Fact]
    public void Very_long_text_is_cut_not_rejected()
    {
        var text = new string('x', 1000) + "abc";
        Assert.Null(M("abc", text)); // beyond MatchTarget.MaxLength
        Assert.NotNull(M("xx", text));
    }
}
