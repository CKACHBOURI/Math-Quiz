using System.Globalization;
using System.Numerics;
using System.Text;
using MathQuest.ExerciseEngine.Numerics;

namespace MathQuest.ExerciseEngine.Answers
{
    /// <summary>Réponse numérique saisie par le joueur, après analyse.</summary>
    public sealed class ParsedAnswer
    {
        public ParsedAnswer(Rational value, bool isFraction, bool isReducedFraction, string? unit)
        {
            Value = value;
            IsFraction = isFraction;
            IsReducedFraction = isReducedFraction;
            Unit = unit;
        }

        public Rational Value { get; }

        /// <summary>Vrai si la réponse a été écrite sous forme de fraction a/b.</summary>
        public bool IsFraction { get; }

        /// <summary>Vrai si la fraction saisie est irréductible (toujours vrai si ce n'est pas une fraction).</summary>
        public bool IsReducedFraction { get; }

        public string? Unit { get; }
    }

    /// <summary>
    /// Analyse tolérante des réponses d'enfants : virgule ou point décimal, espaces de milliers (« 1 000 »),
    /// signe moins typographique, fraction « 3/4 », unité finale facultative (« 12 cm », « 25 % »).
    /// </summary>
    public static class AnswerParser
    {
        public const int MaxInputLength = 64;

        public static bool TryParse(string? input, out ParsedAnswer? answer)
        {
            answer = null;
            if (string.IsNullOrWhiteSpace(input) || input!.Length > MaxInputLength) return false;

            var s = input.Trim()
                .Replace(' ', ' ')
                .Replace(' ', ' ')
                .Replace('−', '-')
                .Replace('–', '-')
                .ToLowerInvariant();

            // Unité finale éventuelle.
            var end = s.Length;
            while (end > 0 && IsUnitChar(s[end - 1])) end--;
            string? unit = null;
            if (end < s.Length)
            {
                unit = s.Substring(end).Trim();
                s = s.Substring(0, end).Trim();
            }

            if (s.Length == 0) return false;

            var slash = s.IndexOf('/');
            if (slash >= 0)
            {
                if (!TryParseNumber(s.Substring(0, slash), out var num, out var numIsInteger) ||
                    !TryParseNumber(s.Substring(slash + 1), out var den, out var denIsInteger) ||
                    den.Numerator.IsZero)
                {
                    return false;
                }

                var reduced = true;
                if (numIsInteger && denIsInteger)
                {
                    reduced = BigInteger.GreatestCommonDivisor(num.Numerator, den.Numerator).IsOne && den.Sign > 0;
                }

                answer = new ParsedAnswer(num / den, isFraction: true, isReducedFraction: reduced, unit);
                return true;
            }

            if (!TryParseNumber(s, out var value, out _)) return false;
            answer = new ParsedAnswer(value, isFraction: false, isReducedFraction: true, unit);
            return true;
        }

        private static bool TryParseNumber(string text, out Rational value, out bool isInteger)
        {
            value = Rational.Zero;
            isInteger = false;
            var s = text.Trim();
            if (s.Length == 0) return false;

            var negative = false;
            if (s[0] == '-' || s[0] == '+')
            {
                negative = s[0] == '-';
                s = s.Substring(1).TrimStart();
            }

            s = s.Replace(',', '.');
            if (s.IndexOf('.') != s.LastIndexOf('.')) return false;

            var dot = s.IndexOf('.');
            var intPart = dot >= 0 ? s.Substring(0, dot) : s;
            var fracPart = dot >= 0 ? s.Substring(dot + 1) : string.Empty;

            if (!TryNormalizeThousands(intPart, out var digits)) return false;
            if (fracPart.Contains(' ')) return false;

            var literal = (negative ? "-" : string.Empty) + (digits.Length == 0 ? "0" : digits) + (fracPart.Length > 0 ? "." + fracPart : string.Empty);
            if (digits.Length == 0 && fracPart.Length == 0) return false;
            if (!Rational.TryParseDecimalLiteral(literal, out value)) return false;
            isInteger = fracPart.Length == 0;
            return true;
        }

        /// <summary>Accepte « 1000 » ou « 1 000 » (groupes de trois chiffres), refuse « 1 2 ».</summary>
        private static bool TryNormalizeThousands(string text, out string digits)
        {
            digits = string.Empty;
            if (!text.Contains(' '))
            {
                digits = text;
                return true;
            }

            var groups = text.Split(' ');
            var sb = new StringBuilder();
            for (var i = 0; i < groups.Length; i++)
            {
                var g = groups[i];
                if (g.Length == 0) return false;
                if (i == 0 && g.Length > 3) return false;
                if (i > 0 && g.Length != 3) return false;
                sb.Append(g);
            }

            digits = sb.ToString();
            return true;
        }

        private static bool IsUnitChar(char c) =>
            char.IsLetter(c) || c == '%' || c == '²' || c == '³' || c == '€' || c == '°' || c == ' ';

        internal static string NormalizeText(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return string.Empty;
            var decomposed = text!.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(decomposed.Length);
            var lastWasSpace = false;
            foreach (var c in decomposed)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
                if (char.IsWhiteSpace(c))
                {
                    if (!lastWasSpace) sb.Append(' ');
                    lastWasSpace = true;
                    continue;
                }

                lastWasSpace = false;
                sb.Append(c);
            }

            return sb.ToString().Trim().Normalize(NormalizationForm.FormC);
        }
    }
}
