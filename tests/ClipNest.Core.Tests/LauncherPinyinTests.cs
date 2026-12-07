using ClipNest.Core.Launcher;

namespace ClipNest.Core.Tests;

public class LauncherPinyinTests
{
    [Fact]
    public void Common_characters_have_readings()
    {
        Assert.Equal("wei", Pinyin.Readings('微')![0]);
        Assert.Equal("xin", Pinyin.Readings('信')![0]);
        Assert.Equal("lv", Pinyin.Readings('绿')![0]);
    }

    [Fact]
    public void Every_listed_reading_is_kept()
    {
        // Which characters kMandarin lists with two readings varies by Unihan version, so check the loader on
        // whatever the generated file contains: a character under [secondary] has at least two readings.
        var secondary = typeof(Pinyin).Assembly.GetManifestResourceStream("ClipNest.Core.Launcher.pinyin.txt")!;
        var text = new StreamReader(secondary).ReadToEnd();
        var line = text[(text.IndexOf("[secondary]", StringComparison.Ordinal) + 11)..].TrimStart().Split('\n')[0].TrimEnd('\r');
        var tab = line.IndexOf('\t');
        var c = line[tab + 1];
        Assert.True(Pinyin.Readings(c)!.Length >= 2);
        Assert.Contains(line[..tab], Pinyin.Readings(c)!);
    }

    [Fact]
    public void Non_han_has_no_readings()
    {
        Assert.Null(Pinyin.Readings('a'));
        Assert.False(Pinyin.IsHan('a'));
        Assert.True(Pinyin.IsHan('中'));
    }

    [Fact]
    public void Search_key_contains_name_initials_and_full_pinyin()
    {
        var key = Pinyin.SearchKey("微信 Setup.exe");
        Assert.Contains("微信 setup.exe", key);
        Assert.Contains("wx setup.exe", key);
        Assert.Contains("weixin setup.exe", key);
    }

    [Fact]
    public void Search_key_of_plain_ascii_is_just_lower_case()
    {
        Assert.Equal("readme.md", Pinyin.SearchKey("README.md"));
    }
}
