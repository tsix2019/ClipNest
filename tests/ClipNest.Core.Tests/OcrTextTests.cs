using ClipNest.Core.Capture;

namespace ClipNest.Core.Tests;

public class OcrTextTests
{
    private static OcrLine Line(int y, params string[] words)
    {
        var list = new List<OcrWord>();
        var x = 0;
        foreach (var w in words)
        {
            list.Add(new OcrWord(w, new RectI(x, y, w.Length * 10, 20)));
            x += w.Length * 10 + 8;
        }
        return new OcrLine(list);
    }

    [Fact]
    public void Join_keeps_cjk_together_and_spaces_latin()
    {
        Assert.Equal("剪贴板 history 很好用", OcrText.Join(["剪", "贴", "板", "history", "很", "好", "用"]));
        Assert.Equal("Hello world", OcrText.Join(["Hello", "world"]));
    }

    [Fact]
    public void Line_box_and_text()
    {
        var line = Line(5, "ab", "cd");
        Assert.Equal(new RectI(0, 5, 48, 20), line.Box);
        Assert.Equal("ab cd", line.Text);
        Assert.Equal("ab cd\n截图", OcrText.Join([line, Line(30, "截", "图")]));
    }

    [Fact]
    public void Word_at_point()
    {
        IReadOnlyList<OcrLine> lines = [Line(0, "one", "two"), Line(40, "three")];
        Assert.Equal(new OcrText.WordRef(0, 1), OcrText.WordAt(lines, new PointI(45, 10)));
        Assert.Equal(new OcrText.WordRef(1, 0), OcrText.WordAt(lines, new PointI(5, 50)));
        Assert.Null(OcrText.WordAt(lines, new PointI(5, 200)));
    }

    [Fact]
    public void Range_text_spans_lines_in_either_order()
    {
        IReadOnlyList<OcrLine> lines = [Line(0, "a", "b", "c"), Line(40, "d", "e")];
        var text = OcrText.RangeText(lines, new OcrText.WordRef(1, 0), new OcrText.WordRef(0, 1));
        Assert.Equal("b c\nd", text);
    }

    [Fact]
    public void Finds_emails_phones_ids_and_secrets()
    {
        IReadOnlyList<OcrLine> lines =
        [
            Line(0, "Mail:", "tom@example.com", "now"),
            Line(30, "Tel", "138", "0013", "8000", "ok"),
            Line(60, "ID", "11010519491231002X"),
            Line(90, "nothing", "here", "2026"),
            Line(120, "key", "sk-AAAABBBBCCCCDDDDEEEE"),
        ];
        var boxes = OcrText.FindSensitive(lines, w => w.StartsWith("sk-", StringComparison.Ordinal));
        Assert.Equal(4, boxes.Count);
        Assert.Equal(lines[0].Words[1].Box, boxes[0]);
        Assert.Equal(lines[1].Words[1].Box.Union(lines[1].Words[3].Box), boxes[1]); // one box over the split number
        Assert.Equal(lines[2].Words[1].Box, boxes[2]);
        Assert.Equal(lines[4].Words[1].Box, boxes[3]);
    }

    [Fact]
    public void Short_numbers_are_not_phones() =>
        Assert.Empty(OcrText.FindSensitive([Line(0, "Room", "1203", "floor", "12")]));
}
