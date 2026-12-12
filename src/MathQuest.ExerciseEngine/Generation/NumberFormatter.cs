using System;
using MathQuest.ExerciseEngine.Model;
using MathQuest.ExerciseEngine.Numerics;

namespace MathQuest.ExerciseEngine.Generation
{
    /// <summary>Mise en forme des nombres selon les conventions françaises (virgule décimale, signe moins).</summary>
    public static class NumberFormatter
    {
        public const char FrenchDecimalSeparator = ',';

        public static string Format(Rational value, AnswerFormat format, int? decimalPlaces = null)
        {
            switch (format)
            {
                case AnswerFormat.Integer:
                    if (!value.IsInteger) throw new InvalidOperationException($"La valeur {value} n'est pas entière.");
                    return value.ToFractionString();
                case AnswerFormat.Fraction:
                    return value.ToFractionString();
                case AnswerFormat.Decimal:
                    return decimalPlaces.HasValue
                        ? value.Round(decimalPlaces.Value).ToDecimalString(decimalPlaces.Value, FrenchDecimalSeparator)
                        : value.ToDecimalString(10, FrenchDecimalSeparator);
                default:
                    if (decimalPlaces.HasValue) return value.Round(decimalPlaces.Value).ToDecimalString(decimalPlaces.Value, FrenchDecimalSeparator);
                    if (value.IsInteger) return value.ToFractionString();
                    return value.IsTerminatingDecimal
                        ? value.ToDecimalString(10, FrenchDecimalSeparator)
                        : value.ToFractionString();
            }
        }

        /// <summary>Valeur effectivement attendue après application de l'arrondi éventuel.</summary>
        public static Rational ExpectedValue(Rational exact, AnswerFormat format, int? decimalPlaces) =>
            decimalPlaces.HasValue && format != AnswerFormat.Fraction && format != AnswerFormat.Integer
                ? exact.Round(decimalPlaces.Value)
                : exact;
    }
}
