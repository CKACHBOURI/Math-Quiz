-- Parties de stage : questions tirées par le serveur (exercice + seed) et nombre d'essais, en JSON.
CREATE TABLE [Progress].[StageRun]
(
    [Id] UNIQUEIDENTIFIER NOT NULL,
    [ChildProfileId] UNIQUEIDENTIFIER NOT NULL,
    [StageCode] NVARCHAR (64) NOT NULL,
    [StartedAtUtc] DATETIME2 (7) NOT NULL,
    [CompletedAtUtc] DATETIME2 (7) NULL,
    [QuestionsJson] NVARCHAR (MAX) NOT NULL,
    [QuestionCount] INT NOT NULL,
    [Stars] INT NOT NULL,
    [ScorePercent] INT NOT NULL,
    [ExperienceEarned] INT NOT NULL,
    [CreatedAtUtc] DATETIME2 (7) NOT NULL,
    [UpdatedAtUtc] DATETIME2 (7) NOT NULL,
    [RowVersion] BIGINT NOT NULL,
    CONSTRAINT [PK_StageRun] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [FK_StageRun_ChildProfile] FOREIGN KEY ([ChildProfileId]) REFERENCES [Accounts].[ChildProfile] ([Id]) ON DELETE CASCADE,
    CONSTRAINT [CK_StageRun_QuestionsJson] CHECK (ISJSON([QuestionsJson]) = 1),
    CONSTRAINT [CK_StageRun_Stars] CHECK ([Stars] BETWEEN 0 AND 3),
    CONSTRAINT [CK_StageRun_ExperienceEarned] CHECK ([ExperienceEarned] >= 0)
);
GO
CREATE NONCLUSTERED INDEX [IX_StageRun_Child_StartedAt] ON [Progress].[StageRun] ([ChildProfileId], [StartedAtUtc]);