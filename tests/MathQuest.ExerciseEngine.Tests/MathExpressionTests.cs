using MathQuest.ExerciseEngine.Expressions;
using MathQuest.ExerciseEngine.Numerics;

namespace MathQuest.ExerciseEngine.Tests;

public class MathExpressionTests
{
    private static Rational Eval(string source, params (string Name, int Value)[] vars) =>
        MathExpression.Parse(source).Evaluate(vars.ToDictionary(v => v.Name, v => (Rational)v.Value));

    [Theory]
    [InlineData("2 + 3 * 4", "14")]
    [InlineData("(2 + 3) * 4", "20")]
    [InlineData("10 - 4 - 3", "3")]
    [InlineData("2 ^ 3 ^ 2", "512")]
    [InlineData("-2 ^ 2", "-4")]
    [InlineData("(-2) ^ 2", "4")]
    [InlineData("2 ^ -2", "1/4")]
    [InlineData("7 / 2", "7/2")]
    [InlineData("7 % 3", "1")]
    [InlineData("-7 % 3", "2")]
    [InlineData("0.1 + 0.2", "3/10")]
    [InlineData("6 × 7", "42")]
    [InlineData("8 ÷ 2", "4")]
    public void Evaluate_Arithmetic(string source, string expected) =>
        Assert.Equal(Rational.Parse(expected), Eval(source));

    [Theory]
    [InlineData("3 > 2", "1")]
    [InlineData("3 <= 2", "0")]
    [InlineData("1 == 1 && 2 != 3", "1")]
    [InlineData("1 == 2 or 2 == 2", "1")]
    [InlineData("not (1 < 2)", "0")]
    public void Evaluate_Logic(string source, string expected) =>
        Assert.Equal(Rational.Parse(expected), Eval(source));

    [Theory]
    [InlineData("abs(-3)", "3")]
    [InlineData("min(4, 2, 9)", "2")]
    [InlineData("max(4, 2, 9)", "9")]
    [InlineData("round(2.345, 2)", "2.35")]
    [InlineData("round(7/2)", "4")]
    [InlineData("floor(7/2)", "3")]
    [InlineData("ceil(7/2)", "4")]
    [InlineData("gcd(12, 18)", "6")]
    [InlineData("lcm(4, 6)", "12")]
    [InlineData("sqrt(144)", "12")]
    [InlineData("num(6/8)", "3")]
    [InlineData("den(6/8)", "4")]
    [InlineData("if(1 > 2, 10, 20)", "20")]
    public void Evaluate_Functions(string source, string expected) =>
        Assert.Equal(Rational.Parse(expected), Eval(source));

    [Fact]
    public void Evaluate_WithVariables() =>
        Assert.Equal((Rational)42, Eval("a * b", ("a", 6), ("b", 7)));

    [Fact]
    public void Variables_AreReported() =>
        Assert.Equal(new[] { "a", "b" }, MathExpression.Parse("a + b * a").Variables.OrderBy(v => v));

    [Fact]
    public void If_IsLazy_NoDivisionByZeroOnUnusedBranch() =>
        Assert.Equal((Rational)0, Eval("if(a == 0, 0, 1 / a)", ("a", 0)));

    [Theory]
    [InlineData("1 / 0")]
    [InlineData("a + 1")]
    [InlineData("sqrt(2)")]
    [InlineData("7.5 % 2")]
    [InlineData("10 ^ 2000")]
    [InlineData("2 ^ 0.5")]
    public void Evaluate_Invalid_ThrowsExpressionException(string source) =>
        Assert.Throws<ExpressionException>(() => MathExpression.Parse(source).Evaluate());

    [Theory]
    [InlineData("System.IO.File.Delete(\"x\")")]
    [InlineData("exec(1)")]
    [InlineData("a; b")]
    [InlineData("\"text\"")]
    [InlineData("a = 3")]
    [InlineData("2 +")]
    [InlineData("(1 + 2")]
    [InlineData("1 2")]
    [InlineData("abs(1, 2)")]
    [InlineData("")]
    public void Parse_RejectsUnsafeOrInvalidInput(string source) =>
        Assert.Throws<ExpressionException>(() => MathExpression.Parse(source));

    [Fact]
    public void Parse_RejectsTooDeepNesting()
    {
        var source = new string('(', 200) + "1" + new string(')', 200);
        Assert.Throws<ExpressionException>(() => MathExpression.Parse(source));
    }

    [Fact]
    public void Parse_RejectsTooLongSource()
    {
        var source = string.Join("+", Enumerable.Repeat("1", 1500));
        Assert.Throws<ExpressionException>(() => MathExpression.Parse(source));
    }

    [Fact]
    public void Evaluate_RejectsResultGrowingTooLarge()
    {
        // Chaque puissance reste sous la limite mais le produit la dépasse.
        var source = string.Join(" * ", Enumerable.Repeat("10^300", 6));
        Assert.Throws<ExpressionException>(() => MathExpression.Parse(source).Evaluate());
    }
}
