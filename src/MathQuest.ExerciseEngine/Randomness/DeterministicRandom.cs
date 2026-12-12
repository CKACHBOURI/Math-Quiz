using System;

namespace MathQuest.ExerciseEngine.Randomness
{
    /// <summary>
    /// Générateur pseudo-aléatoire SplitMix64, déterministe et identique sur toutes les plateformes
    /// (serveur .NET, Unity/Mono, IL2CPP). <see cref="System.Random"/> n'est pas utilisé car son
    /// algorithme n'est pas garanti identique entre runtimes : une même seed doit produire
    /// exactement le même exercice côté client et côté serveur.
    /// Ce générateur n'est PAS cryptographique : il ne sert qu'à la génération d'exercices.
    /// </summary>
    public sealed class DeterministicRandom
    {
        private ulong _state;

        public DeterministicRandom(long seed)
        {
            _state = unchecked((ulong)seed);
        }

        public ulong NextUInt64()
        {
            unchecked
            {
                _state += 0x9E3779B97F4A7C15UL;
                var z = _state;
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                return z ^ (z >> 31);
            }
        }

        /// <summary>Entier uniforme dans [0, maxExclusive), sans biais de modulo.</summary>
        public long NextInt64(long maxExclusive)
        {
            if (maxExclusive <= 0) throw new ArgumentOutOfRangeException(nameof(maxExclusive));
            var bound = (ulong)maxExclusive;
            var threshold = unchecked((0UL - bound) % bound);
            while (true)
            {
                var r = NextUInt64();
                if (r >= threshold) return (long)(r % bound);
            }
        }

        public int NextInt(int maxExclusive) => (int)NextInt64(maxExclusive);
    }
}
