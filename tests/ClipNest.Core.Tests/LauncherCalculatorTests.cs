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
}
