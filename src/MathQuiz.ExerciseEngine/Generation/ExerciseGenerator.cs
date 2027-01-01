using System;
using System.Collections.Generic;
using System.Linq;
using MathQuiz.ExerciseEngine.Expressions;
using MathQuiz.ExerciseEngine.Model;
using MathQuiz.ExerciseEngine.Numerics;
using MathQuiz.ExerciseEngine.Randomness;

namespace MathQuiz.ExerciseEngine.Generation
{
    /// <summary>Mauvaise réponse connue, associée à une erreur fréquente.</summary>
    public sealed class KnownWrongAnswer
    {
        public KnownWrongAnswer(Rational value, string? errorCode, string? feedback)
        {
            Value = value;
            ErrorCode = errorCode;
            Feedback = feedback;
        }

        public Rational Value { get; }
        public string? ErrorCode { get; }
        public string? Feedback { get; }
    }

    /// <summary>Instance concrète d'un modèle dynamique pour une seed donnée.</summary>
    public sealed class GeneratedExercise
    {
        public GeneratedExercise(
            ExerciseTemplateDefinition template,
            long seed,
            IReadOnlyDictionary<string, Rational> variables,
            string question,
            Rational exactAnswer,
            Rational expectedAnswer,
            string correctAnswerText,
            IReadOnlyList<string> choices,
            IReadOnlyList<KnownWrongAnswer> knownWrongAnswers,
            string hint,
            string explanation)
        {
            Template = template;
            Seed = seed;
            Variables = variables;
            Question = question;
            ExactAnswer = exactAnswer;
            ExpectedAnswer = expectedAnswer;
            CorrectAnswerText = correctAnswerText;
            Choices = choices;
            KnownWrongAnswers = knownWrongAnswers;
            Hint = hint;
            Explanation = explanation;
        }

        public ExerciseTemplateDefinition Template { get; }
        public long Seed { get; }
        public IReadOnlyDictionary<string, Rational> Variables { get; }
        public string Question { get; }

        /// <summary>Solution exacte, avant arrondi éventuel.</summary>
        public Rational ExactAnswer { get; }

        /// <summary>Valeur attendue (après arrondi éventuel).</summary>
        public Rational ExpectedAnswer { get; }

        public string CorrectAnswerText { get; }

        /// <summary>Choix proposés (vide en mode saisie libre).</summary>
        public IReadOnlyList<string> Choices { get; }

        public IReadOnlyList<KnownWrongAnswer> KnownWrongAnswers { get; }
        public string Hint { get; }
        public string Explanation { get; }
    }

    /// <summary>Erreur de conception d'un modèle (contraintes insatisfiables, variable inconnue, etc.).</summary>
    public sealed class TemplateGenerationException : Exception
    {
        public TemplateGenerationException(string message) : base(message)
        {
        }

        public TemplateGenerationException(string message, Exception innerException) : base(message, innerException)
        {
        }

        public TemplateGenerationException()
        {
        }
    }

    /// <summary>
    /// Génère des exercices à partir de modèles dynamiques, de façon déterministe :
    /// un couple (modèle, seed) produit toujours le même exercice, sur le serveur comme dans Unity.
    /// </summary>
    public sealed class ExerciseGenerator
    {
        /// <summary>Nombre maximal de tirages pour satisfaire les contraintes.</summary>
        public const int MaxAttempts = 2000;

        /// <summary>Nombre maximal de valeurs possibles d'une plage.</summary>
        public const long MaxRangeSize = 1_000_000;

        public GeneratedExercise Generate(ExerciseTemplateDefinition template, long seed)
        {
            if (template == null) throw new ArgumentNullException(nameof(template));
            var compiled = Compile(template);
            var random = new DeterministicRandom(seed);

            for (var attempt = 0; attempt < MaxAttempts; attempt++)
            {
                var variables = TryDraw(compiled, random);
                if (variables == null) continue;

                Rational exact;
                try
                {
                    if (!compiled.Constraints.All(c => c.EvaluateCondition(variables))) continue;
                    exact = compiled.Solution.Evaluate(variables);
                }
                catch (ExpressionException)
                {
                    // Ex. division par zéro pour ce tirage : on retire.
                    continue;
                }

                if (template.AnswerFormat == AnswerFormat.Integer && !exact.IsInteger) continue;

                var expected = NumberFormatter.ExpectedValue(exact, template.AnswerFormat, template.DecimalPlaces);
                var answerText = NumberFormatter.Format(exact, template.AnswerFormat, template.DecimalPlaces);
                var wrongAnswers = EvaluateDistractors(compiled, variables, expected);
                var choices = template.Presentation == PresentationMode.MultipleChoice
                    ? BuildChoices(template, expected, wrongAnswers, random)
                    : (IReadOnlyList<string>)Array.Empty<string>();

                return new GeneratedExercise(
                    template,
                    seed,
                    variables,
                    TemplateRenderer.Render(template.Question, variables, answerText),
                    exact,
                    expected,
                    answerText,
                    choices,
                    wrongAnswers,
                    TemplateRenderer.Render(template.Hint, variables, answerText),
                    TemplateRenderer.Render(template.Explanation, variables, answerText));
            }

            throw new TemplateGenerationException(
                $"Impossible de générer le modèle '{template.Id}' : contraintes non satisfaites après {MaxAttempts} tirages.");
        }

        internal static CompiledTemplate Compile(ExerciseTemplateDefinition template)
        {
            try
            {
                return new CompiledTemplate(
                    template.Variables.Select(v => new CompiledVariable(v)).ToList(),
                    template.Constraints.Select(MathExpression.Parse).ToList(),
                    MathExpression.Parse(template.Solution),
                    template.Distractors.Select(d => (d, MathExpression.Parse(d.Expression))).ToList());
            }
            catch (ExpressionException ex)
            {
                throw new TemplateGenerationException($"Modèle '{template.Id}' invalide : {ex.Message}", ex);
            }
        }

        private static Dictionary<string, Rational>? TryDraw(CompiledTemplate compiled, DeterministicRandom random)
        {
            var values = new Dictionary<string, Rational>(StringComparer.Ordinal);
            foreach (var variable in compiled.Variables)
            {
                Rational value;
                if (variable.Expression != null)
                {
                    try
                    {
                        value = variable.Expression.Evaluate(values);
                    }
                    catch (ExpressionException)
                    {
                        return null;
                    }
                }
                else if (variable.Values != null)
                {
                    value = variable.Values[random.NextInt(variable.Values.Count)];
                }
                else
                {
                    value = variable.Min + variable.Step * new Rational(random.NextInt64(variable.Count));
                }

                if (variable.Exclude.Contains(value)) return null;
                values[variable.Name] = value;
            }

            return values;
        }

        private static List<KnownWrongAnswer> EvaluateDistractors(
            CompiledTemplate compiled, IReadOnlyDictionary<string, Rational> variables, Rational expected)
        {
            var result = new List<KnownWrongAnswer>();
            foreach (var (definition, expression) in compiled.Distractors)
            {
                Rational value;
                try
                {
                    value = expression.Evaluate(variables);
                }
                catch (ExpressionException)
                {
                    continue;
                }

                if (value == expected || result.Any(r => r.Value == value)) continue;
                // Le message peut citer les variables (« Recompte en partant de {a}. ») : on les remplace comme dans l'énoncé.
                var feedback = definition.Feedback is null ? null : TemplateRenderer.Render(definition.Feedback, variables);
                result.Add(new KnownWrongAnswer(value, definition.ErrorCode, feedback));
            }

            return result;
        }

        private static List<string> BuildChoices(
            ExerciseTemplateDefinition template, Rational expected, IReadOnlyList<KnownWrongAnswer> wrongAnswers, DeterministicRandom random)
        {
            var count = Math.Max(2, Math.Min(template.ChoiceCount, 8));
            var values = new List<Rational> { expected };
            foreach (var wrong in wrongAnswers)
            {
                if (values.Count >= count) break;
                if (!values.Contains(wrong.Value)) values.Add(wrong.Value);
            }

            // Compléments plausibles si les distracteurs ne suffisent pas.
            // Pour une fraction, on reste dans la même famille (5/9 → 4/9, 7/9) : 14/9 se repérerait au premier coup d'œil.
            var offsets = template.AnswerFormat == AnswerFormat.Fraction && !expected.IsInteger
                ? new[] { -1, 1, -2, 2, 3, 4, 5 }.Select(n => new Rational(n, expected.Denominator)).ToArray()
                : new Rational[] { 1, -1, 2, -2, 10, -10, new Rational(1, 2), 5, -5, 3 };
            var allowNegative = expected.Sign < 0 || wrongAnswers.Any(w => w.Value.Sign < 0);
            foreach (var offset in offsets)
            {
                if (values.Count >= count) break;
                var candidate = expected + offset;
                if (!allowNegative && candidate.Sign < 0) continue;
                if (template.AnswerFormat == AnswerFormat.Integer && !candidate.IsInteger) continue;
                if (!values.Contains(candidate)) values.Add(candidate);
            }

            // Mélange de Fisher-Yates déterministe.
            for (var i = values.Count - 1; i > 0; i--)
            {
                var j = random.NextInt(i + 1);
                var tmp = values[i];
                values[i] = values[j];
                values[j] = tmp;
            }

            return values.Select(v => NumberFormatter.Format(v, template.AnswerFormat == AnswerFormat.Integer && !v.IsInteger ? AnswerFormat.Auto : template.AnswerFormat, template.DecimalPlaces)).ToList();
        }

        internal sealed class CompiledTemplate
        {
            public CompiledTemplate(
                List<CompiledVariable> variables,
                List<MathExpression> constraints,
                MathExpression solution,
                List<(DistractorDefinition, MathExpression)> distractors)
            {
                Variables = variables;
                Constraints = constraints;
                Solution = solution;
                Distractors = distractors;
            }

            public List<CompiledVariable> Variables { get; }
            public List<MathExpression> Constraints { get; }
            public MathExpression Solution { get; }
            public List<(DistractorDefinition, MathExpression)> Distractors { get; }
        }

        internal sealed class CompiledVariable
        {
            public CompiledVariable(VariableDefinition definition)
            {
                if (string.IsNullOrWhiteSpace(definition.Name)) throw new ExpressionException("Variable sans nom.");
                Name = definition.Name;
                Exclude = new HashSet<Rational>((definition.Exclude ?? new List<decimal>()).Select(Rational.FromDecimal));

                if (!string.IsNullOrWhiteSpace(definition.Expression))
                {
                    Expression = MathExpression.Parse(definition.Expression!);
                    return;
                }

                if (definition.Values != null && definition.Values.Count > 0)
                {
                    Values = definition.Values.Select(Rational.FromDecimal).ToList();
                    return;
                }

                if (!definition.Min.HasValue || !definition.Max.HasValue)
                {
                    throw new ExpressionException($"La variable '{Name}' doit définir min/max, values ou expression.");
                }

                Min = Rational.FromDecimal(definition.Min.Value);
                var max = Rational.FromDecimal(definition.Max.Value);
                Step = Rational.FromDecimal(definition.Step ?? 1m);
                if (Step.Sign <= 0) throw new ExpressionException($"Le pas de la variable '{Name}' doit être positif.");
                if (max < Min) throw new ExpressionException($"Plage invalide pour la variable '{Name}' (max < min).");
                var span = ((max - Min) / Step).Floor();
                if (span.Numerator >= MaxRangeSize) throw new ExpressionException($"Plage trop grande pour la variable '{Name}'.");
                Count = (long)span.Numerator + 1;
            }

            public string Name { get; }
            public MathExpression? Expression { get; }
            public List<Rational>? Values { get; }
            public Rational Min { get; }
            public Rational Step { get; } = Rational.One;
            public long Count { get; }
            public HashSet<Rational> Exclude { get; }
        }
    }
}
