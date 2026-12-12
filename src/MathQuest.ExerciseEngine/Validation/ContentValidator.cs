using System;
using System.Collections.Generic;
using System.Linq;
using MathQuest.ExerciseEngine.Answers;
using MathQuest.ExerciseEngine.Expressions;
using MathQuest.ExerciseEngine.Generation;
using MathQuest.ExerciseEngine.Model;

namespace MathQuest.ExerciseEngine.Validation
{
    /// <summary>
    /// Validation mathématique automatique des contenus (étape du pipeline de publication, avant relecture humaine).
    /// Vérifie la structure, les références de variables, et génère un échantillon d'instances pour s'assurer
    /// que chaque instance est calculable et que sa propre réponse est acceptée par le validateur.
    /// </summary>
    public static class ContentValidator
    {
        public const int DefaultSampleSize = 50;

        public static IReadOnlyList<string> ValidateTemplate(ExerciseTemplateDefinition template, int sampleSize = DefaultSampleSize)
        {
            var errors = new List<string>();
            if (string.IsNullOrWhiteSpace(template.Id)) errors.Add("Identifiant manquant.");
            if (string.IsNullOrWhiteSpace(template.SkillCode)) errors.Add("Compétence (skillCode) manquante.");
            if (string.IsNullOrWhiteSpace(template.Question)) errors.Add("Énoncé manquant.");
            if (string.IsNullOrWhiteSpace(template.Solution)) errors.Add("Solution manquante.");
            if (template.Difficulty < 1 || template.Difficulty > 5) errors.Add("La difficulté doit être comprise entre 1 et 5.");
            if (template.ExperiencePoints < 0 || template.ExperiencePoints > 1000) errors.Add("Points d'expérience hors limites (0-1000).");
            if (template.DecimalPlaces.HasValue && (template.DecimalPlaces < 0 || template.DecimalPlaces > 6)) errors.Add("decimalPlaces doit être compris entre 0 et 6.");
            if (errors.Count > 0) return errors;

            // Références de variables : chaque expression ne peut utiliser que des variables déclarées (avant elle pour les dérivées).
            var declared = new HashSet<string>(StringComparer.Ordinal);
            foreach (var variable in template.Variables)
            {
                if (!IsValidIdentifier(variable.Name)) errors.Add($"Nom de variable invalide '{variable.Name}'.");
                else if (!declared.Add(variable.Name)) errors.Add($"Variable '{variable.Name}' déclarée deux fois.");
                if (!string.IsNullOrWhiteSpace(variable.Expression))
                {
                    CheckExpression(variable.Expression!, declared, $"variable '{variable.Name}'", errors, excludeSelf: variable.Name);
                }
            }

            foreach (var constraint in template.Constraints) CheckExpression(constraint, declared, "contrainte", errors);
            CheckExpression(template.Solution, declared, "solution", errors);
            foreach (var distractor in template.Distractors) CheckExpression(distractor.Expression, declared, "distracteur", errors);
            if (errors.Count > 0) return errors;

            var generator = new ExerciseGenerator();
            for (var seed = 1; seed <= sampleSize; seed++)
            {
                try
                {
                    var exercise = generator.Generate(template, seed);
                    var self = AnswerValidator.Validate(exercise, exercise.CorrectAnswerText);
                    if (!self.IsCorrect)
                    {
                        errors.Add($"Seed {seed} : la réponse affichée '{exercise.CorrectAnswerText}' n'est pas acceptée ({self.Outcome}).");
                    }

                    if (template.Presentation == PresentationMode.MultipleChoice)
                    {
                        if (exercise.Choices.Count < 2) errors.Add($"Seed {seed} : moins de deux choix générés.");
                        if (!exercise.Choices.Contains(exercise.CorrectAnswerText)) errors.Add($"Seed {seed} : la bonne réponse est absente des choix.");
                        if (exercise.Choices.Distinct().Count() != exercise.Choices.Count) errors.Add($"Seed {seed} : choix en double.");
                    }
                }
                catch (Exception ex) when (ex is TemplateGenerationException || ex is ExpressionException || ex is InvalidOperationException)
                {
                    errors.Add($"Seed {seed} : {ex.Message}");
                }

                if (errors.Count >= 10) break;
            }

            return errors;
        }

        public static IReadOnlyList<string> ValidateFixedExercise(FixedExerciseDefinition exercise)
        {
            var errors = new List<string>();
            if (string.IsNullOrWhiteSpace(exercise.Id)) errors.Add("Identifiant manquant.");
            if (string.IsNullOrWhiteSpace(exercise.SkillCode)) errors.Add("Compétence (skillCode) manquante.");
            if (string.IsNullOrWhiteSpace(exercise.Question)) errors.Add("Énoncé manquant.");
            if (string.IsNullOrWhiteSpace(exercise.CorrectAnswer)) errors.Add("Réponse attendue manquante.");
            if (exercise.Difficulty < 1 || exercise.Difficulty > 5) errors.Add("La difficulté doit être comprise entre 1 et 5.");
            if (errors.Count > 0) return errors;

            if (exercise.Type == FixedExerciseType.MultipleChoice)
            {
                if (exercise.Choices.Count < 2) errors.Add("Un QCM doit proposer au moins deux choix.");
                if (exercise.Choices.Select(AnswerParser.NormalizeText).Distinct().Count() != exercise.Choices.Count) errors.Add("Choix en double.");
                var correctChoices = exercise.Choices.Count(c => AnswerValidator.Validate(exercise, c).IsCorrect);
                if (correctChoices != 1) errors.Add($"Un QCM à réponse unique doit avoir exactement une bonne réponse parmi les choix (trouvé : {correctChoices}).");
            }

            if (!AnswerValidator.Validate(exercise, exercise.CorrectAnswer).IsCorrect)
            {
                errors.Add("La réponse attendue n'est pas acceptée par le validateur.");
            }

            foreach (var error in exercise.CommonErrors)
            {
                if (AnswerValidator.Validate(exercise, error.Answer).IsCorrect)
                {
                    errors.Add($"L'erreur fréquente '{error.Answer}' est acceptée comme bonne réponse.");
                }
            }

            return errors;
        }

        private static void CheckExpression(string source, HashSet<string> declared, string context, List<string> errors, string? excludeSelf = null)
        {
            if (!MathExpression.TryParse(source, out var expression, out var error) || expression == null)
            {
                errors.Add($"Expression invalide ({context}) '{source}' : {error}");
                return;
            }

            foreach (var name in expression.Variables)
            {
                if (!declared.Contains(name) || name == excludeSelf)
                {
                    errors.Add($"Variable '{name}' non déclarée (ou déclarée plus loin) utilisée dans {context}.");
                }
            }
        }

        private static bool IsValidIdentifier(string? name)
        {
            if (string.IsNullOrEmpty(name) || name!.Length > 32) return false;
            if (!(char.IsLetter(name[0]) && name[0] < 128)) return false;
            return name.All(c => c < 128 && (char.IsLetterOrDigit(c) || c == '_')) &&
                   name != "and" && name != "or" && name != "not" && name != "answer";
        }
    }
}
