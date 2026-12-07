using ClipNest.Core.Ai;
using ClipNest.Core.Capture;

namespace ClipNest.Core.Tests;

public class TweenTests
{
    [Fact]
    public void Eases_out_to_the_target()
    {
        var t = new Tween(1);
        t.Animate(2, 100, nowMs: 1000);
        Assert.Equal(1, t.Value(1000), 3);
        Assert.InRange(t.Value(1050), 1.8, 1.9); // ease-out: most of the way at half time
        Assert.Equal(2, t.Value(1100), 3);
        Assert.False(t.IsRunning(1100));
        Assert.True(t.IsRunning(1099));
    }

    [Fact]
    public void Retargeting_starts_from_the_current_value()
    {
        var t = new Tween(0);
        t.Animate(10, 100, 0);
        var mid = t.Value(50);
        t.Animate(20, 100, 50);
        Assert.Equal(mid, t.Value(50), 3);
        Assert.Equal(20, t.Value(150), 3);
        t.Set(5);
        Assert.Equal(5, t.Value(151));
    }
}

public class AspectSelectionTests
{
    private static readonly RectI Screen = new(0, 0, 2000, 2000);

    [Fact]
    public void Square_follows_the_longer_side()
    {
        Assert.Equal(new RectI(10, 10, 51, 51), SelectionMath.Square(new PointI(10, 10), new PointI(60, 30)));
        Assert.Equal(new RectI(-40, 10, 51, 51), SelectionMath.Square(new PointI(10, 10), new PointI(-40, 20)));
    }

    [Fact]
    public void Corner_drag_keeps_the_proportions()
    {
        var start = new RectI(100, 100, 200, 100); // 2:1
        var r = SelectionMath.ResizeKeepingAspect(start, Handle.BottomRight, new PointI(299, 199), new PointI(499, 210), Screen);
        Assert.Equal(new RectI(100, 100, 400, 200), r);
        var l = SelectionMath.ResizeKeepingAspect(start, Handle.TopLeft, new PointI(100, 100), new PointI(0, 95), Screen);
        Assert.Equal(new RectI(0, 50, 300, 150), l);
    }

    [Fact]
    public void Edges_resize_freely() =>
        Assert.Equal(new RectI(100, 100, 250, 100),
            SelectionMath.ResizeKeepingAspect(new RectI(100, 100, 200, 100), Handle.Right, new PointI(299, 150), new PointI(349, 150), Screen));
}

public class ModelListTests
{
    [Theory]
    [InlineData("https://api.deepseek.com/v1", "https://api.deepseek.com/v1/models")]
    [InlineData("https://api.deepseek.com/v1/chat/completions", "https://api.deepseek.com/v1/models")]
    public void Models_url(string baseUrl, string expected) => Assert.Equal(expected, AiProtocol.ModelsUrl(baseUrl).ToString());

    [Fact]
    public void Parses_openai_and_ollama_lists()
    {
        Assert.Equal(new[] { "deepseek-chat", "deepseek-reasoner" },
            AiProtocol.ParseModels("{\"object\":\"list\",\"data\":[{\"id\":\"deepseek-reasoner\"},{\"id\":\"deepseek-chat\"},{\"id\":\"deepseek-chat\"}]}"));
        Assert.Equal(new[] { "llava", "qwen2.5" }, AiProtocol.ParseModels("{\"models\":[{\"name\":\"qwen2.5\"},{\"name\":\"llava\"}]}"));
        Assert.Empty(AiProtocol.ParseModels("<html>"));
    }
}
