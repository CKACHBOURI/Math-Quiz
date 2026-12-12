using System;
using System.Globalization;
using System.Numerics;
using System.Text;

namespace MathQuest.ExerciseEngine.Numerics
{
    /// <summary>
    /// Nombre rationnel exact (numérateur / dénominateur en <see cref="BigInteger"/>).
    /// Toujours normalisé : dénominateur strictement positif et fraction irréductible.
    /// Utilisé à la place de double/float pour éviter toute erreur d'arrondi.
    /// </summary>
    public readonly struct Rational : IEquatable<Rational>, IComparable<Rational>
    {
        private readonly BigInteger _denominator;

        public static readonly Rational Zero = new Rational(BigInteger.Zero);
        public static readonly Rational One = new Rational(BigInteger.One);

        public Rational(BigInteger value)
        {
            Numerator = value;
            _denominator = BigInteger.One;
        }

        public Rational(BigInteger numerator, BigInteger denominator)
        {
            if (denominator.IsZero)
            {
                throw new DivideByZeroException("Le dénominateur ne peut pas être nul.");
            }

            if (denominator.Sign < 0)
            {
                numerator = -numerator;
                denominator = -denominator;
            }

            var gcd = BigInteger.GreatestCommonDivisor(numerator, denominator);
            if (!gcd.IsOne && !gcd.IsZero)
            {
                numerator /= gcd;
                denominator /= gcd;
            }

            Numerator = numerator;
            _denominator = numerator.IsZero ? BigInteger.One : denominator;
        }

        public BigInteger Numerator { get; }

        /// <summary>Dénominateur (1 pour la valeur par défaut de la structure).</summary>
        public BigInteger Denominator => _denominator.IsZero ? BigInteger.One : _denominator;

        public bool IsInteger => Denominator.IsOne;

        public int Sign => Numerator.Sign;

        /// <summary>Vrai si la valeur s'écrit avec un nombre fini de décimales (dénominateur de la forme 2^a·5^b).</summary>
        public bool IsTerminatingDecimal
        {
            get
            {
                var d = Denominator;
                while ((d % 2).IsZero) d /= 2;
                while ((d % 5).IsZero) d /= 5;
                return d.IsOne;
            }
        }

        /// <summary>Nombre de bits de la plus grande composante, utilisé pour borner les calculs.</summary>
        public long BitLength => Math.Max(BitsOf(Numerator), BitsOf(Denominator));

        public static Rational FromDecimal(decimal value)
        {
            var bits = decimal.GetBits(value);
            var lo = (uint)bits[0];
            var mid = (uint)bits[1];
            var hi = (uint)bits[2];
            var scale = (bits[3] >> 16) & 0xFF;
            var negative = (bits[3] & unchecked((int)0x80000000)) != 0;
            var mantissa = new BigInteger(hi);
            mantissa = (mantissa << 32) | mid;
            mantissa = (mantissa << 32) | lo;
            if (negative) mantissa = -mantissa;
            return new Rational(mantissa, BigInteger.Pow(10, scale));
        }

        /// <summary>Analyse une valeur invariante : "12", "-3.5", "2/3", "-7/4".</summary>
        public static Rational Parse(string text)
        {
            if (!TryParse(text, out var value))
            {
                throw new FormatException($"Valeur rationnelle invalide : '{text}'.");
            }

            return value;
        }

        public static bool TryParse(string? text, out Rational value)
        {
            value = Zero;
            if (string.IsNullOrWhiteSpace(text)) return false;
            var s = text!.Trim();
            var slash = s.IndexOf('/');
            if (slash >= 0)
            {
                if (!TryParseDecimalLiteral(s.Substring(0, slash), out var num) ||
                    !TryParseDecimalLiteral(s.Substring(slash + 1), out var den) ||
                    den.Numerator.IsZero)
                {
                    return false;
                }

                value = num / den;
                return true;
            }

            return TryParseDecimalLiteral(s, out value);
        }

        /// <summary>Analyse un littéral décimal invariant ("-12.25"), sans exposant ni séparateur de milliers.</summary>
        public static bool TryParseDecimalLiteral(string text, out Rational value)
        {
            value = Zero;
            var s = text.Trim();
            if (s.Length == 0 || s.Length > 200) return false;
            var negative = false;
            if (s[0] == '-' || s[0] == '+')
            {
                negative = s[0] == '-';
                s = s.Substring(1);
            }

            if (s.Length == 0) return false;
            var dot = s.IndexOf('.');
            var intPart = dot >= 0 ? s.Substring(0, dot) : s;
            var fracPart = dot >= 0 ? s.Substring(dot + 1) : string.Empty;
            if (intPart.Length == 0 && fracPart.Length == 0) return false;
            foreach (var c in intPart + fracPart)
            {
                if (c < '0' || c > '9') return false;
            }

            var digits = (intPart.Length == 0 ? "0" : intPart) + fracPart;
            var mantissa = BigInteger.Parse(digits, NumberStyles.None, CultureInfo.InvariantCulture);
            if (negative) mantissa = -mantissa;
            value = new Rational(mantissa, BigInteger.Pow(10, fracPart.Length));
            return true;
        }

        public static Rational operator +(Rational a, Rational b) =>
            new Rational(a.Numerator * b.Denominator + b.Numerator * a.Denominator, a.Denominator * b.Denominator);

        public static Rational operator -(Rational a, Rational b) =>
            new Rational(a.Numerator * b.Denominator - b.Numerator * a.Denominator, a.Denominator * b.Denominator);

        public static Rational operator *(Rational a, Rational b) =>
            new Rational(a.Numerator * b.Numerator, a.Denominator * b.Denominator);

        public static Rational operator /(Rational a, Rational b)
        {
            if (b.Numerator.IsZero) throw new DivideByZeroException("Division par zéro.");
            return new Rational(a.Numerator * b.Denominator, a.Denominator * b.Numerator);
        }

        public static Rational operator -(Rational a) => new Rational(-a.Numerator, a.Denominator);

        public static bool operator ==(Rational a, Rational b) => a.Equals(b);
        public static bool operator !=(Rational a, Rational b) => !a.Equals(b);
        public static bool operator <(Rational a, Rational b) => a.CompareTo(b) < 0;
        public static bool operator >(Rational a, Rational b) => a.CompareTo(b) > 0;
        public static bool operator <=(Rational a, Rational b) => a.CompareTo(b) <= 0;
        public static bool operator >=(Rational a, Rational b) => a.CompareTo(b) >= 0;

        public static implicit operator Rational(int value) => new Rational(value);
        public static implicit operator Rational(long value) => new Rational(value);

        public Rational Abs() => Numerator.Sign < 0 ? -this : this;

        public Rational Pow(int exponent)
        {
            if (exponent == 0) return One;
            if (exponent < 0)
            {
                if (Numerator.IsZero) throw new DivideByZeroException("Zéro ne peut pas être élevé à une puissance négative.");
                return new Rational(BigInteger.Pow(Denominator, -exponent), BigInteger.Pow(Numerator, -exponent));
            }

            return new Rational(BigInteger.Pow(Numerator, exponent), BigInteger.Pow(Denominator, exponent));
        }

        public Rational Floor()
        {
            var q = BigInteger.DivRem(Numerator, Denominator, out var r);
            if (r.Sign < 0) q -= 1;
            return new Rational(q);
        }

        public Rational Ceiling() => -(-this).Floor();

        public Rational Truncate() => new Rational(BigInteger.Divide(Numerator, Denominator));

        /// <summary>Arrondi à <paramref name="decimals"/> décimales, au plus proche, demi éloigné de zéro (règle scolaire).</summary>
        public Rational Round(int decimals)
        {
            if (decimals < 0 || decimals > 28) throw new ArgumentOutOfRangeException(nameof(decimals));
            var factor = new Rational(BigInteger.Pow(10, decimals));
            var scaled = (this * factor).Abs();
            var half = new Rational(1, 2);
            var rounded = (scaled + half).Floor();
            if (Sign < 0) rounded = -rounded;
            return rounded / factor;
        }

        /// <summary>Racine carrée exacte ; renvoie false si la valeur n'est pas un carré parfait rationnel.</summary>
        public bool TrySqrt(out Rational root)
        {
            root = Zero;
            if (Numerator.Sign < 0) return false;
            if (!TryIntegerSqrt(Numerator, out var n) || !TryIntegerSqrt(Denominator, out var d)) return false;
            root = new Rational(n, d);
            return true;
        }

        /// <summary>Écriture fractionnaire irréductible : "3/4", "-5/2" ou "7" si entier.</summary>
        public string ToFractionString() =>
            IsInteger
                ? Numerator.ToString(CultureInfo.InvariantCulture)
                : Numerator.ToString(CultureInfo.InvariantCulture) + "/" + Denominator.ToString(CultureInfo.InvariantCulture);

        /// <summary>
        /// Écriture décimale exacte (si décimal fini) ou arrondie à <paramref name="maxDecimals"/>.
        /// Les zéros terminaux sont supprimés sauf si <paramref name="fixedDecimals"/> est vrai.
        /// </summary>
        public string ToDecimalString(int maxDecimals = 10, char decimalSeparator = '.', bool fixedDecimals = false)
        {
            var value = IsTerminatingDecimal && !fixedDecimals ? this : Round(maxDecimals);
            var negative = value.Sign < 0;
            var abs = value.Abs();
            var integerPart = BigInteger.Divide(abs.Numerator, abs.Denominator);
            var remainder = abs - new Rational(integerPart);
            var sb = new StringBuilder();
            if (negative) sb.Append('-');
            sb.Append(integerPart.ToString(CultureInfo.InvariantCulture));
            var fraction = new StringBuilder();
            var count = 0;
            while ((!remainder.Numerator.IsZero || (fixedDecimals && count < maxDecimals)) && count < maxDecimals)
            {
                remainder *= 10;
                var digit = BigInteger.Divide(remainder.Numerator, remainder.Denominator);
                fraction.Append(digit.ToString(CultureInfo.InvariantCulture));
                remainder -= new Rational(digit);
                count++;
            }

            if (fraction.Length > 0)
            {
                sb.Append(decimalSeparator).Append(fraction);
            }

            return sb.ToString();
        }

        public bool Equals(Rational other) => Numerator == other.Numerator && Denominator == other.Denominator;

        public override bool Equals(object? obj) => obj is Rational other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(Numerator, Denominator);

        public int CompareTo(Rational other) => (Numerator * other.Denominator).CompareTo(other.Numerator * Denominator);

        public override string ToString() => ToFractionString();

        private static long BitsOf(BigInteger value)
        {
            var bytes = BigInteger.Abs(value).ToByteArray();
            return bytes.LongLength * 8;
        }

        private static bool TryIntegerSqrt(BigInteger value, out BigInteger root)
        {
            root = BigInteger.Zero;
            if (value.Sign < 0) return false;
            if (value < 2)
            {
                root = value;
                return true;
            }

            // Méthode de Newton sur entiers, en partant d'une valeur supérieure à la racine (convergence décroissante).
            var x = BigInteger.One << (int)((BitsOf(value) + 1) / 2 + 1);
            while (true)
            {
                var next = (x + value / x) / 2;
                if (next >= x) break;
                x = next;
            }

            if (x * x != value) return false;
            root = x;
            return true;
        }
    }
}
