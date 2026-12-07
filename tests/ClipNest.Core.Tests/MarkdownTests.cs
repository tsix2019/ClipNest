using ClipNest.Core.Ai;

namespace ClipNest.Core.Tests;

public class MarkdownTests
{
    [Fact]
    public void Bold_inside_a_sentence()
    {
        var runs = Markdown.ParseInlines("这是 **ClipNest**（截图标题栏）。");
        Assert.Equal(3, runs.Count);
        Assert.Equal(new MdInline("这是 ", InlineStyle.None), runs[0]);
        Assert.Equal(new MdInline("ClipNest", InlineStyle.Bold), runs[1]);
        Assert.Equal("（截图标题栏）。", runs[2].Text);
    }

    [Fact]
    public void Italic_code_strike_and_links()
    {
        var runs = Markdown.ParseInlines("a *i* `x*y` ~~s~~ [site](https://e.com) **b _bi_**");
        Assert.Contains(new MdInline("i", InlineStyle.Italic), runs);
        Assert.Contains(new MdInline("x*y", InlineStyle.Code), runs);
        Assert.Contains(new MdInline("s", InlineStyle.Strike), runs);
        Assert.Contains(new MdInline("site", InlineStyle.Link, "https://e.com"), runs);
        Assert.Contains(new MdInline("b ", InlineStyle.Bold), runs);
        Assert.Contains(new MdInline("bi", InlineStyle.Bold | InlineStyle.Italic), runs);
    }

    [Fact]
    public void Unclosed_markers_stay_text()
    {
        Assert.Equal("2 * 3 = 6 and **open", Markdown.PlainText(Markdown.ParseInlines("2 * 3 = 6 and **open")));
        Assert.Equal("snake_case_name", Markdown.PlainText(Markdown.ParseInlines("snake_case_name")));
    }

    [Fact]
    public void Blocks_of_a_typical_answer()
    {
        var md = """
            ## 结论
            从设置界面来看，它是一款 **剪贴板管理工具**：

            - **面板位置**：可从屏幕底部滑出
              - 子项
            1. 第一步
            2. 第二步
            > 提示
            ---
            ```csharp
            var x = 1;
            ```
            最后一段
            """;
        var blocks = Markdown.Parse(md);
        Assert.Equal(
            new[]
            {
                MdBlockKind.Heading, MdBlockKind.Paragraph, MdBlockKind.Bullet, MdBlockKind.Bullet, MdBlockKind.Numbered,
                MdBlockKind.Numbered, MdBlockKind.Quote, MdBlockKind.Rule, MdBlockKind.Code, MdBlockKind.Paragraph,
            },
            blocks.Select(b => b.Kind).ToArray());
        Assert.Equal(2, blocks[0].Level);
        Assert.Equal(0, blocks[2].Level);
        Assert.Equal(1, blocks[3].Level);
        Assert.Equal(2, blocks[5].Number);
        Assert.Equal("var x = 1;", blocks[8].Code);
        Assert.Equal("csharp", blocks[8].Language);
        Assert.Equal(new MdInline("面板位置", InlineStyle.Bold), blocks[2].Inlines[0]);
    }

    [Fact]
    public void Lines_of_a_paragraph_keep_their_breaks()
    {
        var blocks = Markdown.Parse("one\ntwo");
        var p = Assert.Single(blocks);
        Assert.Equal("one\ntwo", Markdown.PlainText(p.Inlines));
    }

    [Fact]
    public void Unclosed_code_fence_takes_the_rest()
    {
        var blocks = Markdown.Parse("text\n```\ncode line");
        Assert.Equal(MdBlockKind.Code, blocks[^1].Kind);
        Assert.Equal("code line", blocks[^1].Code);
    }
}
