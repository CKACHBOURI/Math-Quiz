using System.Collections.Generic;
using System.Text;
using MathQuest.ExerciseEngine.Expressions;
using MathQuest.ExerciseEngine.Model;
using MathQuest.ExerciseEngine.Numerics;

namespace MathQuest.ExerciseEngine.Generation
{
    /// <summary>
    /// Remplace les marqueurs d'un texte : <c>{a}</c> (variable), <c>{=a*b}</c> (expression évaluée),
    /// <c>{answer}</c> (réponse attendue). <c>{{</c> et <c>}}</c> produisent des accolades littérales.
    /// </summary>
    public static class TemplateRenderer
    {
        public static string Render(string? text, IReadOnlyDictionary<string, Rational> variables, string? answerText = null)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            var source = text!;
            var sb = new StringBuilder(source.Length + 16);
            var i = 0;
            while (i < source.Length)
            {
                var c = source[i];
                if (c == '{' && i + 1 < source.Length && source[i + 1] == '{')
                {
                    sb.Append('{');
                    i += 2;
                    continue;
                }

                if (c == '}' && i + 1 < source.Length && source[i + 1] == '}')
                {
                    sb.Append('}');
                    i += 2;
                    continue;
                }

                if (c == '{')
                {
                    var end = source.IndexOf('}', i + 1);
                    if (end < 0) throw new ExpressionException("Marqueur '{' non fermé dans le texte du modèle.");
                    var token = source.Substring(i + 1, end - i - 1).Trim();
                    sb.Append(ResolveToken(token, variables, answerText));
                    i = end + 1;
                    continue;
                }

                sb.Append(c);
                i++;
            }

            return sb.ToString();
        }

        private static string ResolveToken(string token, IReadOnlyDictionary<string, Rational> variables, string? answerText)
        {
            if (token == "answer") return answerText ?? string.Empty;
            if (token.StartsWith('='))
            {
                var value = MathExpression.Parse(token.Substring(1)).Evaluate(variables);
                return NumberFormatter.Format(value, AnswerFormat.Auto);
            }

            if (!variables.TryGetValue(token, out var v))
            {
                throw new ExpressionException($"Marqueur inconnu '{{{token}}}'.");
            }

            return NumberFormatter.Format(v, AnswerFormat.Auto);
        }
    }
}
