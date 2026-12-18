-- Réponses corrigées par le serveur. La réponse saisie n'est pas conservée (minimisation).
CREATE TABLE [Progress].[ExerciseAttempt]
(
    [Id] UNIQUEIDENTIFIER NOT NULL,
    [ChildProfileId] UNIQUEIDENTIFIER NOT NULL,
    [ExerciseCode] NVARCHAR (64) NOT NULL,
    [SkillCode] NVARCHAR (64) NOT NULL,
    [Seed] BIGINT NULL,
    [AttemptNumber] INT NOT NULL,
    [Outcome] NVARCHAR (32) NOT NULL,
    [IsCorrect] BIT NOT NULL,
    [HintUsed] BIT NOT NULL,
    [ExperienceAwarded] INT NOT NULL,
    [AnsweredAtUtc] DATETIME2 (7) NOT NULL,
    [CreatedAtUtc] DATETIME2 (7) NOT NULL,
    [UpdatedAtUtc] DATETIME2 (7) NOT NULL,
    [RowVersion] BIGINT NOT NULL,
    CONSTRAINT [PK_ExerciseAttempt] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [FK_ExerciseAttempt_ChildProfile] FOREIGN KEY ([ChildProfileId]) REFERENCES [Accounts].[ChildProfile] ([Id]) ON DELETE CASCADE,
    CONSTRAINT [CK_ExerciseAttempt_ExperienceAwarded] CHECK ([ExperienceAwarded] >= 0),
    CONSTRAINT [CK_ExerciseAttempt_AttemptNumber] CHECK ([AttemptNumber] >= 1)
);
GO
CREATE NONCLUSTERED INDEX [IX_ExerciseAttempt_Child_Exercise_Seed] ON [Progress].[ExerciseAttempt] ([ChildProfileId], [ExerciseCode], [Seed]);