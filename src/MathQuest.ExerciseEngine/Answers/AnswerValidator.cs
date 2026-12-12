using System;
using System.Collections.Generic;
using System.Linq;
using MathQuest.ExerciseEngine.Generation;
using MathQuest.ExerciseEngine.Model;
using MathQuest.ExerciseEngine.Numerics;

namespace MathQuest.ExerciseEngine.Answers
{
    public enum AnswerOutcome
    {
        Correct,
        Incorrect,

        /// <summary>Bonne valeur, mais fraction non simplifiée alors qu'une forme irréductible est exigée.</summary>
        NotSimplified,

        /// <summary>Réponse illisible (ni nombre, ni choix valide).</summary>
        InvalidFormat,

        /// <summary>Bonne valeur avec une unité incorrecte.</summary>
        WrongUnit,
    }

    /// <summary>Résultat pédagogique de la validation d'une réponse.</summary>
    public sealed class AnswerValidationResult
    {
        public AnswerValidationResult(AnswerOutcome outcome, string feedback, string correctAnswer, string? errorCode = null)
        {
            Outcome = outcome;
            Feedback = feedback;
            CorrectAnswer = correctAnswer;
            ErrorCode = errorCode;
        }

        public AnswerOutcome Outcome { get; }
        public bool IsCorrect => Outcome == AnswerOutcome.Correct;

        /// <summary>Message bienveillant destiné à l'enfant.</summary>
        public string Feedback { get; }

        public string CorrectAnswer { get; }

        /// <summary>Code de l'erreur fréquente détectée, le cas échéant (ex. <c>AddedDenominators</c>).</summary>
        public string? ErrorCode { get; }
    }

    /// <summary>Validation des réponses (exercices générés et exercices fixes).</summary>
    public static class AnswerValidator
    {
        public const string CorrectFeedback = "Bravo, c'est la bonne réponse !";
        public const string IncorrectFeedback = "Ce n'est pas encore ça. Regarde l'indice et réessaie !";
        public const string InvalidFormatFeedback = "Je n'ai pas compris ta réponse. Écris un nombre, par exemple 12, 3,5 ou 3/4.";
        public const string NotSimplifiedFeedback = "C'est la bonne valeur, mais tu peux encore simplifier ta fraction.";
        public const string WrongUnitFeedback = "Le nombre est juste, mais vérifie l'unité.";

        public static AnswerValidationResult Validate(GeneratedExercise exercise, string? answer)
        {
            if (exercise == null) throw new ArgumentNullException(nameof(exercise));
            var template = exercise.Template;
            if (!AnswerParser.TryParse(answer, out var parsed) || parsed == null)
            {
                return new AnswerValidationResult(AnswerOutcome.InvalidFormat, InvalidFormatFeedback, exercise.CorrectAnswerText);
            }

            return ValidateNumeric(
                parsed,
                new[] { exercise.ExpectedAnswer, exercise.ExactAnswer },
                template.RequireSimplifiedFraction,
                template.Unit,
                exercise.CorrectAnswerText,
                exercise.KnownWrongAnswers);
        }

        public static AnswerValidationResult Validate(FixedExerciseDefinition exercise, string? answer)
        {
            if (exercise == null) throw new ArgumentNullException(nameof(exercise));
            var correctText = exercise.CorrectAnswer;

            if (exercise.Type == FixedExerciseType.TrueFalse)
            {
                var expected = ParseBoolean(exercise.CorrectAnswer);
                var given = ParseBoolean(answer);
                if (!expected.HasValue) throw new InvalidOperationException($"Réponse attendue invalide pour l'exercice {exercise.Id}.");
                if (!given.HasValue) return new AnswerValidationResult(AnswerOutcome.InvalidFormat, "Réponds par vrai ou faux.", correctText);
                return given == expected
                    ? new AnswerValidationResult(AnswerOutcome.Correct, CorrectFeedback, correctText)
                    : FindCommonError(exercise, answer) ?? new AnswerValidationResult(AnswerOutcome.Incorrect, IncorrectFeedback, correctText);
            }

            // Comparaison numérique exacte lorsque la réponse attendue est un nombre.
            if (exercise.Type != FixedExerciseType.Text &&
                AnswerParser.TryParse(exercise.CorrectAnswer, out var expectedNumber) && expectedNumber != null)
            {
                if (!AnswerParser.TryParse(answer, out var parsed) || parsed == null)
                {
                    return new AnswerValidationResult(AnswerOutcome.InvalidFormat, InvalidFormatFeedback, correctText);
                }

                var expectedValues = new List<Rational> { expectedNumber.Value };
                if (exercise.DecimalPlaces.HasValue) expectedValues.Add(expectedNumber.Value.Round(exercise.DecimalPlaces.Value));
                var knownWrong = exercise.CommonErrors
                    .Select(e => AnswerParser.TryParse(e.Answer, out var p) && p != null ? new KnownWrongAnswer(p.Value, e.ErrorCode, e.Feedback) : null)
                    .Where(k => k != null)
                    .Select(k => k!)
                    .ToList();
                return ValidateNumeric(parsed, expectedValues, exercise.RequireSimplifiedFraction, exercise.Unit ?? expectedNumber.Unit, correctText, knownWrong);
            }

            var normalized = AnswerParser.NormalizeText(answer);
            if (normalized.Length == 0) return new AnswerValidationResult(AnswerOutcome.InvalidFormat, "Écris une réponse.", correctText);
            var accepted = new[] { exercise.CorrectAnswer }.Concat(exercise.AcceptedAnswers).Select(AnswerParser.NormalizeText);
            if (accepted.Contains(normalized))
            {
                return new AnswerValidationResult(AnswerOutcome.Correct, CorrectFeedback, correctText);
            }

            return FindCommonError(exercise, answer) ?? new AnswerValidationResult(AnswerOutcome.Incorrect, IncorrectFeedback, correctText);
        }

        private static AnswerValidationResult ValidateNumeric(
            ParsedAnswer parsed,
            IReadOnlyCollection<Rational> acceptedValues,
            bool requireSimplified,
            string? expectedUnit,
            string correctText,
            IEnumerable<KnownWrongAnswer> knownWrongAnswers)
        {
            if (acceptedValues.Contains(parsed.Value))
            {
                if (!string.IsNullOrEmpty(parsed.Unit) && !UnitMatches(parsed.Unit!, expectedUnit))
                {
                    return new AnswerValidationResult(AnswerOutcome.WrongUnit, WrongUnitFeedback, correctText, "WrongUnit");
                }

                if (requireSimplified && parsed.IsFraction && !parsed.IsReducedFraction)
                {
                    return new AnswerValidationResult(AnswerOutcome.NotSimplified, NotSimplifiedFeedback, correctText, "NotSimplified");
                }

                return new AnswerValidationResult(AnswerOutcome.Correct, CorrectFeedback, correctText);
            }

            var known = knownWrongAnswers.FirstOrDefault(k => k.Value == parsed.Value);
            if (known != null)
            {
                return new AnswerValidationResult(
                    AnswerOutcome.Incorrect,
                    string.IsNullOrWhiteSpace(known.Feedback) ? IncorrectFeedback : known.Feedback!,
                    correctText,
                    known.ErrorCode);
            }

            return new AnswerValidationResult(AnswerOutcome.Incorrect, IncorrectFeedback, correctText);
        }

        private static bool UnitMatches(string given, string? expected)
        {
            if (string.IsNullOrWhiteSpace(expected)) return false;
            return string.Equals(
                AnswerParser.NormalizeText(given).Replace(" ", string.Empty),
                AnswerParser.NormalizeText(expected).Replace(" ", string.Empty),
                StringComparison.Ordinal);
        }

        private static AnswerValidationResult? FindCommonError(FixedExerciseDefinition exercise, string? answer)
        {
            var normalized = AnswerParser.NormalizeText(answer);
            var match = exercise.CommonErrors.FirstOrDefault(e => AnswerParser.NormalizeText(e.Answer) == normalized);
            return match == null
                ? null
                : new AnswerValidationResult(AnswerOutcome.Incorrect, match.Feedback ?? IncorrectFeedback, exercise.CorrectAnswer, match.ErrorCode);
        }

        private static bool? ParseBoolean(string? text)
        {
            switch (AnswerParser.NormalizeText(text))
            {
                case "vrai":
                case "v":
                case "true":
                case "oui":
                    return true;
                case "faux":
                case "f":
                case "false":
                case "non":
                    return false;
                default:
                    return null;
            }
        }
    }
}
