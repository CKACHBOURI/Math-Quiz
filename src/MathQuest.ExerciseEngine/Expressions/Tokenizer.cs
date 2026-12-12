using System;
using System.Collections.Generic;

namespace MathQuest.ExerciseEngine.Expressions
{
    internal enum TokenKind
    {
        Number,
        Identifier,
        Operator,
        LeftParen,
        RightParen,
        Comma,
        End,
    }

    internal readonly struct Token
    {
        public Token(TokenKind kind, string text, int position)
        {
            Kind = kind;
            Text = text;
            Position = position;
        }

        public TokenKind Kind { get; }
        public string Text { get; }
        public int Position { get; }

        public override string ToString() => Kind + ":" + Text;
    }

    /// <summary>Analyse lexicale d'une expression. Seuls les caractères explicitement reconnus sont acceptés.</summary>
    internal static class Tokenizer
    {
        public static List<Token> Tokenize(string source)
        {
            var tokens = new List<Token>();
            var i = 0;
            while (i < source.Length)
            {
                var c = source[i];
                if (char.IsWhiteSpace(c))
                {
                    i++;
                    continue;
                }

                if (char.IsDigit(c) || (c == '.' && i + 1 < source.Length && char.IsDigit(source[i + 1])))
                {
                    var start = i;
                    var seenDot = false;
                    while (i < source.Length && (char.IsDigit(source[i]) || (source[i] == '.' && !seenDot)))
                    {
                        if (source[i] == '.') seenDot = true;
                        i++;
                    }

                    tokens.Add(new Token(TokenKind.Number, source.Substring(start, i - start), start));
                    continue;
                }

                if (IsAsciiLetter(c) || c == '_')
                {
                    var start = i;
                    while (i < source.Length && (IsAsciiLetter(source[i]) || char.IsDigit(source[i]) || source[i] == '_'))
                    {
                        i++;
                    }

                    var word = source.Substring(start, i - start);
                    // Mots-clés logiques acceptés en toutes lettres.
                    switch (word)
                    {
                        case "and":
                            tokens.Add(new Token(TokenKind.Operator, "&&", start));
                            break;
                        case "or":
                            tokens.Add(new Token(TokenKind.Operator, "||", start));
                            break;
                        case "not":
                            tokens.Add(new Token(TokenKind.Operator, "!", start));
                            break;
                        default:
                            tokens.Add(new Token(TokenKind.Identifier, word, start));
                            break;
                    }

                    continue;
                }

                switch (c)
                {
                    case '(':
                        tokens.Add(new Token(TokenKind.LeftParen, "(", i++));
                        continue;
                    case ')':
                        tokens.Add(new Token(TokenKind.RightParen, ")", i++));
                        continue;
                    case ',':
                        tokens.Add(new Token(TokenKind.Comma, ",", i++));
                        continue;
                    case '+':
                    case '-':
                    case '*':
                    case '/':
                    case '^':
                    case '%':
                        tokens.Add(new Token(TokenKind.Operator, c.ToString(), i++));
                        continue;
                    case '×':
                        tokens.Add(new Token(TokenKind.Operator, "*", i++));
                        continue;
                    case '÷':
                        tokens.Add(new Token(TokenKind.Operator, "/", i++));
                        continue;
                    case '−':
                        tokens.Add(new Token(TokenKind.Operator, "-", i++));
                        continue;
                }

                var two = i + 1 < source.Length ? source.Substring(i, 2) : string.Empty;
                if (two == "==" || two == "!=" || two == "<=" || two == ">=" || two == "&&" || two == "||")
                {
                    tokens.Add(new Token(TokenKind.Operator, two, i));
                    i += 2;
                    continue;
                }

                if (c == '<' || c == '>' || c == '!')
                {
                    tokens.Add(new Token(TokenKind.Operator, c.ToString(), i++));
                    continue;
                }

                throw new ExpressionException($"Caractère non autorisé '{c}' à la position {i}.");
            }

            tokens.Add(new Token(TokenKind.End, string.Empty, source.Length));
            return tokens;
        }

        private static bool IsAsciiLetter(char c) => (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z');
    }

    /// <summary>Erreur de syntaxe ou d'évaluation d'une expression mathématique.</summary>
    public sealed class ExpressionException : Exception
    {
        public ExpressionException(string message) : base(message)
        {
        }

        public ExpressionException(string message, Exception innerException) : base(message, innerException)
        {
        }

        public ExpressionException()
        {
        }
    }
}
