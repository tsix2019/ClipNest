using ClipNest.Core.Launcher;

namespace ClipNest.Core.Tests;

public class LauncherCalculatorTests
{
    [Theory]
    [InlineData("1+2*3", 7)]
    [InlineData("(1+2)*3", 9)]
    [InlineData("2^3^2", 512)]
    [InlineData("-2^2", -4)]
    [InlineData("10 % 4", 2)]
    [InlineData("sqrt(16)+abs(-2)", 6)]
    [InlineData("2*pi", 6.283185307179586)]
    [InlineData("1,234.5 + 1", 1235.5)]
    [InlineData("（3＋4）×2÷7", 2)]
    [InlineData("12*3=", 36)]
    [InlineData("log(1000)", 3)]
    public void Evaluates(string text, double expected)
    {
        Assert.True(Calculator.TryEvaluate(text, out var v));
        Assert.Equal(expected, v, 9);
    }

    [Theory]
    [InlineData("1/0")]
    [InlineData("2+")]
    [InlineData("foo(2)")]
    [InlineData("(1+2")]
    [InlineData("")]
    public void Rejects(string text) => Assert.False(Calculator.TryEvaluate(text, out _));

    [Theory]
    [InlineData("1+1", true)]
    [InlineData("sqrt(2)", true)]
    [InlineData("2024", false)]
    [InlineData("notepad", false)]
    [InlineData("win+r", false)]
    [InlineData("c++", false)]
    public void Recognizes_expressions(string text, bool expected) => Assert.Equal(expected, Calculator.LooksLikeExpression(text));

    [Theory]
    [InlineData(2.0, "2")]
    [InlineData(0.1 + 0.2, "0.3")]
    [InlineData(1e21, "1E+21")]
    public void Formats(double value, string expected) => Assert.Equal(expected, Calculator.Format(value));

    [Fact]
    public void Format_never_prints_negative_zero()
    {
        Assert.Equal("0", Calculator.Format(-0.0));
        Assert.True(Calculator.TryEvaluate("0*-1", out var v));
        Assert.Equal("0", Calculator.Format(v));
        Assert.True(Calculator.TryEvaluate("0.3-0.1-0.2", out var w));
        Assert.Equal("0", Calculator.Format(w));
    }

    [Fact]
    public void Deeply_nested_parentheses_are_rejected_without_crashing()
    {
        var text = "1+" + new string('(', 5000) + "1" + new string(')', 5000);
        Assert.False(Calculator.LooksLikeExpression(text));
        Assert.False(Calculator.TryEvaluate(text, out _));
    }

    [Fact]
    public void Long_unary_chains_are_rejected_without_crashing()
    {
        var text = new string('-', 5000) + "1";
        Assert.False(Calculator.LooksLikeExpression(text));
        Assert.False(Calculator.TryEvaluate(text, out _));
        var pow = "2" + string.Concat(Enumerable.Repeat("^", 5000)) + "1";
        Assert.False(Calculator.LooksLikeExpression(pow));
    }

    [Fact]
    public void Moderately_nested_parentheses_still_evaluate()
    {
        var text = new string('(', 50) + "1+2" + new string(')', 50);
        Assert.True(Calculator.TryEvaluate(text, out var v));
        Assert.Equal(3, v);
        Assert.True(Calculator.LooksLikeExpression(text));
    }
}
