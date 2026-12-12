-- Exercices fixes et modèles dynamiques. Colonnes relationnelles pour le filtrage, JSON pour le contenu variable.
-- NVARCHAR(MAX) + ISJSON plutôt que le type JSON natif (ADR-0005) : compatibilité SQLite (dev/tests) et EF Core.
CREATE TABLE [Education].[Exercise]
(
    [Id] UNIQUEIDENTIFIER NOT NULL,
    [Code] NVARCHAR (64) NOT NULL,
    [Title] NVARCHAR (200) NOT NULL,
    [Kind] NVARCHAR (16) NOT NULL,
    [ExerciseType] NVARCHAR (32) NOT NULL,
    [SkillId] UNIQUEIDENTIFIER NOT NULL,
    [Difficulty] INT NOT NULL,
    [ExperiencePoints] INT NOT NULL,
    [LanguageCode] NVARCHAR (16) NOT NULL,
    [Version] INT NOT NULL,
    [Status] NVARCHAR (32) NOT NULL,
    [DefinitionJson] NVARCHAR (MAX) NOT NULL,
    [DocumentSourceId] UNIQUEIDENTIFIER NULL,
    [PublishedAtUtc] DATETIME2 (7) NULL,
    [AccessTier] NVARCHAR (16) NOT NULL CONSTRAINT [DF_Exercise_AccessTier] DEFAULT (N'Premium'),
    [CreatedAtUtc] DATETIME2 (7) NOT NULL,
    [UpdatedAtUtc] DATETIME2 (7) NOT NULL,
    [RowVersion] BIGINT NOT NULL,
    CONSTRAINT [PK_Exercise] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [UQ_Exercise_Code] UNIQUE ([Code]),
    CONSTRAINT [FK_Exercise_Skill] FOREIGN KEY ([SkillId]) REFERENCES [Education].[Skill] ([Id]),
    CONSTRAINT [FK_Exercise_DocumentSource] FOREIGN KEY ([DocumentSourceId]) REFERENCES [Education].[DocumentSource] ([Id]),
    CONSTRAINT [CK_Exercise_DefinitionJson] CHECK (ISJSON([DefinitionJson]) = 1),
    CONSTRAINT [CK_Exercise_Kind] CHECK ([Kind] IN (N'Fixed', N'Template')),
    CONSTRAINT [CK_Exercise_Status] CHECK ([Status] IN (N'Draft', N'Generated', N'PendingValidation', N'Validated', N'Published', N'Rejected', N'Archived')),
    CONSTRAINT [CK_Exercise_AccessTier] CHECK ([AccessTier] IN (N'Free', N'Premium')),
    CONSTRAINT [CK_Exercise_Difficulty] CHECK ([Difficulty] BETWEEN 1 AND 5),
    CONSTRAINT [CK_Exercise_ExperiencePoints] CHECK ([ExperiencePoints] BETWEEN 0 AND 1000)
);
GO
CREATE NONCLUSTERED INDEX [IX_Exercise_SkillId_Status] ON [Education].[Exercise] ([SkillId], [Status]);
GO
CREATE NONCLUSTERED INDEX [IX_Exercise_Status_Kind] ON [Education].[Exercise] ([Status], [Kind]) INCLUDE ([Code], [Title], [Difficulty]);
GO
CREATE NONCLUSTERED INDEX [IX_Exercise_DocumentSourceId] ON [Education].[Exercise] ([DocumentSourceId]);
