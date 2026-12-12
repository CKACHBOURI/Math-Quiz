using System.Numerics;
using MathQuest.ExerciseEngine.Numerics;

namespace MathQuest.ExerciseEngine.Tests;

public class RationalTests
{
    [Fact]
    public void Constructor_NormalizesSignAndReduces()
    {
        var r = new Rational(6, -8);
        Assert.Equal(new BigInteger(-3), r.Numerator);
        Assert.Equal(new BigInteger(4), r.Denominator);
    }

    [Fact]
    public void Constructor_ZeroDenominator_Throws() =>
        Assert.Throws<DivideByZeroException>(() => new Rational(1, 0));

    [Fact]
    public void Default_IsZeroWithDenominatorOne()
    {
        var r = default(Rational);
        Assert.Equal(Rational.Zero, r);
        Assert.Equal(BigInteger.One, r.Denominator);
    }

    [Fact]
    public void Arithmetic_IsExact_NoFloatingPointError()
    {
        // 0,1 + 0,2 = 0,3 exactement (contrairement au type double).
        var sum = Rational.Parse("0.1") + Rational.Parse("0.2");
        Assert.Equal(Rational.Parse("0.3"), sum);
    }

    [Theory]
    [InlineData("2/7", "3/7", "5/7")]
    [InlineData("1/2", "1/3", "5/6")]
    [InlineData("-1/4", "1/4", "0")]
    public void Addition_OfFractions(string a, string b, string expected) =>
        Assert.Equal(Rational.Parse(expected), Rational.Parse(a) + Rational.Parse(b));

    [Fact]
    public void Division_ByZero_Throws() =>
        Assert.Throws<DivideByZeroException>(() => Rational.One / Rational.Zero);

    [Theory]
    [InlineData("2.345", 2, "2.35")]
    [InlineData("2.344", 2, "2.34")]
    [InlineData("-2.345", 2, "-2.35")]
    [InlineData("0.5", 0, "1")]
    [InlineData("-0.5", 0, "-1")]
    public void Round_HalfAwayFromZero(string value, int decimals, string expected) =>
        Assert.Equal(Rational.Parse(expected), Rational.Parse(value).Round(decimals));

    [Theory]
    [InlineData("1/4", true)]
    [InlineData("3/20", true)]
    [InlineData("1/3", false)]
    [InlineData("5/7", false)]
    public void IsTerminatingDecimal(string value, bool expected) =>
        Assert.Equal(expected, Rational.Parse(value).IsTerminatingDecimal);

    [Theory]
    [InlineData("7/2", ',', "3,5")]
    [InlineData("-1/8", '.', "-0.125")]
    [InlineData("12", ',', "12")]
    public void ToDecimalString_FormatsExactly(string value, char separator, string expected) =>
        Assert.Equal(expected, Rational.Parse(value).ToDecimalString(10, separator));

    [Fact]
    public void ToDecimalString_RoundsNonTerminating() =>
        Assert.Equal("0,33", Rational.Parse("1/3").ToDecimalString(2, ','));

    [Theory]
    [InlineData("49", "7")]
    [InlineData("9/16", "3/4")]
    [InlineData("0", "0")]
    public void TrySqrt_PerfectSquares(string value, string expected)
    {
        Assert.True(Rational.Parse(value).TrySqrt(out var root));
        Assert.Equal(Rational.Parse(expected), root);
    }

    [Theory]
    [InlineData("2")]
    [InlineData("-4")]
    public void TrySqrt_NonPerfectSquares_ReturnsFalse(string value) =>
        Assert.False(Rational.Parse(value).TrySqrt(out _));

    [Fact]
    public void TrySqrt_HugePerfectSquare()
    {
        var big = BigInteger.Pow(10, 400) + 7;
        Assert.True(new Rational(big * big).TrySqrt(out var root));
        Assert.Equal(new Rational(big), root);
    }

    [Theory]
    [InlineData("7/2", "3", "4")]
    [InlineData("-7/2", "-4", "-3")]
    public void FloorAndCeiling(string value, string floor, string ceiling)
    {
        Assert.Equal(Rational.Parse(floor), Rational.Parse(value).Floor());
        Assert.Equal(Rational.Parse(ceiling), Rational.Parse(value).Ceiling());
    }

    [Fact]
    public void FromDecimal_IsExact() =>
        Assert.Equal(Rational.Parse("-12.375"), Rational.FromDecimal(-12.375m));

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("1/0")]
    [InlineData("1e5")]
    [InlineData("--3")]
    public void TryParse_Invalid_ReturnsFalse(string text) =>
        Assert.False(Rational.TryParse(text, out _));
}
