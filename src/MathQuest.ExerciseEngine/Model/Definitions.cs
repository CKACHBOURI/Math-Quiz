using System.Collections.Generic;

namespace MathQuest.ExerciseEngine.Model
{
    /// <summary>Format attendu de la réponse numérique.</summary>
    public enum AnswerFormat
    {
        /// <summary>Entier si possible, sinon décimal fini, sinon fraction irréductible.</summary>
        Auto,
        Integer,
        Decimal,
        Fraction,
    }

    /// <summary>Mode de présentation de la question au joueur.</summary>
    public enum PresentationMode
    {
        /// <summary>Saisie libre de la réponse.</summary>
        Input,

        /// <summary>QCM à réponse unique généré à partir de la solution et des distracteurs.</summary>
        MultipleChoice,
    }

    /// <summary>Type d'un exercice fixe.</summary>
    public enum FixedExerciseType
    {
        MultipleChoice,
        Numeric,
        TrueFalse,
        Text,
    }

    /// <summary>
    /// Définition d'une variable d'un modèle dynamique.
    /// Soit une plage (<see cref="Min"/>, <see cref="Max"/>, <see cref="Step"/>), soit une liste de <see cref="Values"/>,
    /// soit une variable dérivée calculée par <see cref="Expression"/> à partir des variables précédentes.
    /// L'ordre de déclaration est significatif : il garantit la reproductibilité à partir d'une seed.
    /// </summary>
    public sealed class VariableDefinition
    {
        public string Name { get; set; } = string.Empty;
        public decimal? Min { get; set; }
        public decimal? Max { get; set; }
        public decimal? Step { get; set; }
        public List<decimal>? Values { get; set; }
        public List<decimal>? Exclude { get; set; }
        public string? Expression { get; set; }
    }

    /// <summary>
    /// Distracteur : mauvaise réponse plausible correspondant à une erreur fréquente.
    /// Sert à la fois à construire les QCM et à reconnaître l'erreur dans une saisie libre.
    /// </summary>
    public sealed class DistractorDefinition
    {
        public string Expression { get; set; } = string.Empty;
        public string? ErrorCode { get; set; }
        public string? Feedback { get; set; }
    }

    /// <summary>Modèle d'exercice dynamique (paramétrable).</summary>
    public sealed class ExerciseTemplateDefinition
    {
        public string Id { get; set; } = string.Empty;
        public string SkillCode { get; set; } = string.Empty;
        public string SchoolLevel { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public int Difficulty { get; set; } = 1;
        public int ExperiencePoints { get; set; } = 10;
        public int EstimatedDurationSeconds { get; set; } = 30;

        /// <summary>Énoncé avec marqueurs <c>{a}</c> (variable) et <c>{=expr}</c> (valeur calculée).</summary>
        public string Question { get; set; } = string.Empty;

        public List<VariableDefinition> Variables { get; set; } = new List<VariableDefinition>();

        /// <summary>Conditions booléennes devant toutes être vraies (ex. <c>a != b</c>, <c>a - b &gt;= 0</c>).</summary>
        public List<string> Constraints { get; set; } = new List<string>();

        /// <summary>Expression de la solution exacte (ex. <c>a * b</c>).</summary>
        public string Solution { get; set; } = string.Empty;

        public AnswerFormat AnswerFormat { get; set; } = AnswerFormat.Auto;

        /// <summary>Nombre de décimales attendu lorsque la solution doit être arrondie.</summary>
        public int? DecimalPlaces { get; set; }

        /// <summary>Si vrai, une fraction équivalente non simplifiée n'est pas acceptée comme réponse finale.</summary>
        public bool RequireSimplifiedFraction { get; set; }

        public string? Unit { get; set; }
        public PresentationMode Presentation { get; set; } = PresentationMode.Input;
        public int ChoiceCount { get; set; } = 4;
        public List<DistractorDefinition> Distractors { get; set; } = new List<DistractorDefinition>();
        public string? Hint { get; set; }
        public string? Explanation { get; set; }
    }

    /// <summary>Réponse erronée connue d'un exercice fixe, avec un retour pédagogique ciblé.</summary>
    public sealed class CommonErrorDefinition
    {
        public string Answer { get; set; } = string.Empty;
        public string? ErrorCode { get; set; }
        public string? Feedback { get; set; }
    }

    /// <summary>Exercice fixe (énoncé et réponse figés).</summary>
    public sealed class FixedExerciseDefinition
    {
        public string Id { get; set; } = string.Empty;
        public string SkillCode { get; set; } = string.Empty;
        public string SchoolLevel { get; set; } = string.Empty;
        public FixedExerciseType Type { get; set; } = FixedExerciseType.Numeric;
        public int Difficulty { get; set; } = 1;
        public int ExperiencePoints { get; set; } = 10;
        public int EstimatedDurationSeconds { get; set; } = 30;
        public string Question { get; set; } = string.Empty;
        public List<string> Choices { get; set; } = new List<string>();
        public string CorrectAnswer { get; set; } = string.Empty;

        /// <summary>Autres écritures acceptées (textuelles) en plus de la réponse principale.</summary>
        public List<string> AcceptedAnswers { get; set; } = new List<string>();

        public bool RequireSimplifiedFraction { get; set; }
        public int? DecimalPlaces { get; set; }
        public string? Unit { get; set; }
        public List<CommonErrorDefinition> CommonErrors { get; set; } = new List<CommonErrorDefinition>();
        public string? Hint { get; set; }
        public string? Explanation { get; set; }
    }
}
