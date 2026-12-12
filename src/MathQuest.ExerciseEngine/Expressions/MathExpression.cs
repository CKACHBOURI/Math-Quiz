using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using MathQuest.ExerciseEngine.Numerics;

namespace MathQuest.ExerciseEngine.Expressions
{
    /// <summary>
    /// Expression mathématique analysée puis évaluée de manière sûre sur des <see cref="Rational"/> exacts.
    /// Aucun code n'est compilé ni exécuté dynamiquement : la grammaire est fermée (nombres, variables,
    /// opérateurs, liste blanche de fonctions) et l'évaluation est bornée (longueur, profondeur, taille des nombres).
    /// </summary>
    /// <remarks>
    /// Grammaire (de la priorité la plus faible à la plus forte) :
    /// <c>||</c>, <c>&amp;&amp;</c>, comparaisons (<c>== != &lt; &lt;= &gt; &gt;=</c>), <c>+ -</c>, <c>* / %</c>,
    /// unaires (<c>- + !</c>), puissance <c>^</c> (associative à droite), primaires.
    /// Les booléens valent 1 (vrai) ou 0 (faux).
    /// Fonctions : abs, min, max, floor, ceil, trunc, round(x[, n]), gcd, lcm, sqrt (exacte), num, den, if(c, a, b).
    /// </remarks>
    public sealed class MathExpression
    {
        public const int MaxSourceLength = 2000;
        public const int MaxDepth = 64;
        public const int MaxBits = 4096;

        private readonly Node _root;

        private MathExpression(string source, Node root, IReadOnlyCollection<string> variables)
        {
            Source = source;
            _root = root;
            Variables = variables;
        }

        public string Source { get; }

        /// <summary>Noms des variables référencées par l'expression.</summary>
        public IReadOnlyCollection<string> Variables { get; }

        public static MathExpression Parse(string source)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (source.Length > MaxSourceLength)
            {
                throw new ExpressionException($"Expression trop longue (maximum {MaxSourceLength} caractères).");
            }

            var parser = new Parser(Tokenizer.Tokenize(source));
            var root = parser.ParseRoot();
            return new MathExpression(source, root, parser.Identifiers.ToArray());
        }

        public static bool TryParse(string source, out MathExpression? expression, out string? error)
        {
            try
            {
                expression = Parse(source);
                error = null;
                return true;
            }
            catch (ExpressionException ex)
            {
                expression = null;
                error = ex.Message;
                return false;
            }
        }

        public Rational Evaluate(IReadOnlyDictionary<string, Rational> variables)
        {
            try
            {
                return _root.Evaluate(variables);
            }
            catch (DivideByZeroException ex)
            {
                throw new ExpressionException("Division par zéro dans l'expression '" + Source + "'.", ex);
            }
        }

        public Rational Evaluate() => Evaluate(new Dictionary<string, Rational>());

        public bool EvaluateCondition(IReadOnlyDictionary<string, Rational> variables) => !Evaluate(variables).Numerator.IsZero;

        public override string ToString() => Source;

        private static Rational Checked(Rational value)
        {
            if (value.BitLength > MaxBits)
            {
                throw new ExpressionException("Résultat intermédiaire trop grand.");
            }

            return value;
        }

        private static Rational Bool(bool value) => value ? Rational.One : Rational.Zero;

        private static BigInteger RequireInteger(Rational value, string context)
        {
            if (!value.IsInteger) throw new ExpressionException($"'{context}' attend un nombre entier.");
            return value.Numerator;
        }

        private abstract class Node
        {
            public abstract Rational Evaluate(IReadOnlyDictionary<string, Rational> variables);
        }

        private sealed class NumberNode : Node
        {
            private readonly Rational _value;

            public NumberNode(Rational value) => _value = value;

            public override Rational Evaluate(IReadOnlyDictionary<string, Rational> variables) => _value;
        }

        private sealed class VariableNode : Node
        {
            private readonly string _name;

            public VariableNode(string name) => _name = name;

            public override Rational Evaluate(IReadOnlyDictionary<string, Rational> variables)
            {
                if (!variables.TryGetValue(_name, out var value))
                {
                    throw new ExpressionException($"Variable inconnue '{_name}'.");
                }

                return value;
            }
        }

        private sealed class UnaryNode : Node
        {
            private readonly string _op;
            private readonly Node _operand;

            public UnaryNode(string op, Node operand)
            {
                _op = op;
                _operand = operand;
            }

            public override Rational Evaluate(IReadOnlyDictionary<string, Rational> variables)
            {
                var v = _operand.Evaluate(variables);
                switch (_op)
                {
                    case "-": return -v;
                    case "+": return v;
                    case "!": return Bool(v.Numerator.IsZero);
                    default: throw new ExpressionException("Opérateur unaire inconnu " + _op);
                }
            }
        }

        private sealed class BinaryNode : Node
        {
            private readonly string _op;
            private readonly Node _left;
            private readonly Node _right;

            public BinaryNode(string op, Node left, Node right)
            {
                _op = op;
                _left = left;
                _right = right;
            }

            public override Rational Evaluate(IReadOnlyDictionary<string, Rational> variables)
            {
                // Opérateurs logiques évalués de façon paresseuse.
                if (_op == "&&") return Bool(!_left.Evaluate(variables).Numerator.IsZero && !_right.Evaluate(variables).Numerator.IsZero);
                if (_op == "||") return Bool(!_left.Evaluate(variables).Numerator.IsZero || !_right.Evaluate(variables).Numerator.IsZero);

                var a = _left.Evaluate(variables);
                var b = _right.Evaluate(variables);
                switch (_op)
                {
                    case "+": return Checked(a + b);
                    case "-": return Checked(a - b);
                    case "*": return Checked(a * b);
                    case "/": return Checked(a / b);
                    case "%":
                    {
                        var x = RequireInteger(a, "%");
                        var m = RequireInteger(b, "%");
                        if (m.IsZero) throw new DivideByZeroException();
                        var r = BigInteger.Remainder(x, m);
                        if (r.Sign < 0) r += BigInteger.Abs(m);
                        return new Rational(r);
                    }

                    case "^":
                    {
                        var e = RequireInteger(b, "^");
                        if (BigInteger.Abs(e) > 1000) throw new ExpressionException("Exposant trop grand.");
                        var exponent = (int)e;
                        if (a.BitLength * Math.Abs((long)exponent) > MaxBits * 2L)
                        {
                            throw new ExpressionException("Résultat de puissance trop grand.");
                        }

                        return Checked(a.Pow(exponent));
                    }

                    case "==": return Bool(a == b);
                    case "!=": return Bool(a != b);
                    case "<": return Bool(a < b);
                    case "<=": return Bool(a <= b);
                    case ">": return Bool(a > b);
                    case ">=": return Bool(a >= b);
                    default: throw new ExpressionException("Opérateur inconnu " + _op);
                }
            }
        }

        private sealed class FunctionNode : Node
        {
            private readonly string _name;
            private readonly Node[] _args;

            public FunctionNode(string name, Node[] args)
            {
                _name = name;
                _args = args;
                Validate();
            }

            public override Rational Evaluate(IReadOnlyDictionary<string, Rational> variables)
            {
                if (_name == "if")
                {
                    return !_args[0].Evaluate(variables).Numerator.IsZero
                        ? _args[1].Evaluate(variables)
                        : _args[2].Evaluate(variables);
                }

                var values = _args.Select(a => a.Evaluate(variables)).ToArray();
                switch (_name)
                {
                    case "abs": return values[0].Abs();
                    case "min": return values.Min();
                    case "max": return values.Max();
                    case "floor": return values[0].Floor();
                    case "ceil": return values[0].Ceiling();
                    case "trunc": return values[0].Truncate();
                    case "round":
                    {
                        var decimals = values.Length > 1 ? (int)RequireInteger(values[1], "round") : 0;
                        if (decimals < 0 || decimals > 10) throw new ExpressionException("round : nombre de décimales entre 0 et 10.");
                        return values[0].Round(decimals);
                    }

                    case "gcd":
                        return new Rational(BigInteger.GreatestCommonDivisor(RequireInteger(values[0], "gcd"), RequireInteger(values[1], "gcd")));
                    case "lcm":
                    {
                        var x = RequireInteger(values[0], "lcm");
                        var y = RequireInteger(values[1], "lcm");
                        if (x.IsZero || y.IsZero) return Rational.Zero;
                        return new Rational(BigInteger.Abs(x * y) / BigInteger.GreatestCommonDivisor(x, y));
                    }

                    case "sqrt":
                        if (!values[0].TrySqrt(out var root))
                        {
                            throw new ExpressionException("sqrt : la valeur n'est pas un carré parfait (calcul exact impossible).");
                        }

                        return root;
                    case "num": return new Rational(values[0].Numerator);
                    case "den": return new Rational(values[0].Denominator);
                    default: throw new ExpressionException("Fonction inconnue " + _name);
                }
            }

            private void Validate()
            {
                int min, max;
                switch (_name)
                {
                    case "abs":
                    case "floor":
                    case "ceil":
                    case "trunc":
                    case "sqrt":
                    case "num":
                    case "den":
                        min = max = 1;
                        break;
                    case "round":
                        min = 1;
                        max = 2;
                        break;
                    case "gcd":
                    case "lcm":
                        min = max = 2;
                        break;
                    case "min":
                    case "max":
                        min = 1;
                        max = 16;
                        break;
                    case "if":
                        min = max = 3;
                        break;
                    default:
                        throw new ExpressionException($"Fonction non autorisée '{_name}'.");
                }

                if (_args.Length < min || _args.Length > max)
                {
                    throw new ExpressionException($"Nombre d'arguments invalide pour '{_name}'.");
                }
            }
        }

        private sealed class Parser
        {
            private readonly List<Token> _tokens;
            private int _position;
            private int _depth;

            public Parser(List<Token> tokens) => _tokens = tokens;

            public HashSet<string> Identifiers { get; } = new HashSet<string>(StringComparer.Ordinal);

            private Token Current => _tokens[_position];

            public Node ParseRoot()
            {
                var node = ParseOr();
                if (Current.Kind != TokenKind.End)
                {
                    throw new ExpressionException($"Symbole inattendu '{Current.Text}' à la position {Current.Position}.");
                }

                return node;
            }

            private Node ParseOr()
            {
                Enter();
                var left = ParseAnd();
                while (IsOperator("||"))
                {
                    _position++;
                    left = new BinaryNode("||", left, ParseAnd());
                }

                Leave();
                return left;
            }

            private Node ParseAnd()
            {
                var left = ParseComparison();
                while (IsOperator("&&"))
                {
                    _position++;
                    left = new BinaryNode("&&", left, ParseComparison());
                }

                return left;
            }

            private Node ParseComparison()
            {
                var left = ParseAdditive();
                if (IsOperator("==") || IsOperator("!=") || IsOperator("<") || IsOperator("<=") || IsOperator(">") || IsOperator(">="))
                {
                    var op = Current.Text;
                    _position++;
                    left = new BinaryNode(op, left, ParseAdditive());
                }

                return left;
            }

            private Node ParseAdditive()
            {
                var left = ParseMultiplicative();
                while (IsOperator("+") || IsOperator("-"))
                {
                    var op = Current.Text;
                    _position++;
                    left = new BinaryNode(op, left, ParseMultiplicative());
                }

                return left;
            }

            private Node ParseMultiplicative()
            {
                var left = ParseUnary();
                while (IsOperator("*") || IsOperator("/") || IsOperator("%"))
                {
                    var op = Current.Text;
                    _position++;
                    left = new BinaryNode(op, left, ParseUnary());
                }

                return left;
            }

            private Node ParseUnary()
            {
                if (IsOperator("-") || IsOperator("+") || IsOperator("!"))
                {
                    var op = Current.Text;
                    _position++;
                    Enter();
                    var operand = ParseUnary();
                    Leave();
                    return new UnaryNode(op, operand);
                }

                return ParsePower();
            }

            private Node ParsePower()
            {
                var baseNode = ParsePrimary();
                if (IsOperator("^"))
                {
                    _position++;
                    Enter();
                    var exponent = ParseUnary();
                    Leave();
                    return new BinaryNode("^", baseNode, exponent);
                }

                return baseNode;
            }

            private Node ParsePrimary()
            {
                var token = Current;
                switch (token.Kind)
                {
                    case TokenKind.Number:
                        _position++;
                        if (!Rational.TryParseDecimalLiteral(token.Text, out var value))
                        {
                            throw new ExpressionException($"Nombre invalide '{token.Text}'.");
                        }

                        return new NumberNode(value);

                    case TokenKind.Identifier:
                        _position++;
                        if (Current.Kind == TokenKind.LeftParen)
                        {
                            _position++;
                            var args = new List<Node>();
                            if (Current.Kind != TokenKind.RightParen)
                            {
                                args.Add(ParseOr());
                                while (Current.Kind == TokenKind.Comma)
                                {
                                    _position++;
                                    args.Add(ParseOr());
                                }
                            }

                            Expect(TokenKind.RightParen, ")");
                            return new FunctionNode(token.Text, args.ToArray());
                        }

                        Identifiers.Add(token.Text);
                        return new VariableNode(token.Text);

                    case TokenKind.LeftParen:
                        _position++;
                        var inner = ParseOr();
                        Expect(TokenKind.RightParen, ")");
                        return inner;

                    default:
                        throw new ExpressionException(
                            token.Kind == TokenKind.End
                                ? "Expression incomplète."
                                : $"Symbole inattendu '{token.Text}' à la position {token.Position}.");
                }
            }

            private bool IsOperator(string op) => Current.Kind == TokenKind.Operator && Current.Text == op;

            private void Expect(TokenKind kind, string text)
            {
                if (Current.Kind != kind)
                {
                    throw new ExpressionException($"'{text}' attendu à la position {Current.Position}.");
                }

                _position++;
            }

            private void Enter()
            {
                if (++_depth > MaxDepth) throw new ExpressionException("Expression trop imbriquée.");
            }

            private void Leave() => _depth--;
        }
    }
}
