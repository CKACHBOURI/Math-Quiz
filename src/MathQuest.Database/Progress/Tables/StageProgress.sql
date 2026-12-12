-- Meilleur résultat d'un enfant par stage (déverrouillage du stage suivant).
CREATE TABLE [Progress].[StageProgress]
(
    [Id] UNIQUEIDENTIFIER NOT NULL,
    [ChildProfileId] UNIQUEIDENTIFIER NOT NULL,
    [StageCode] NVARCHAR (64) NOT NULL,
    [BestStars] INT NOT NULL,
    [BestScorePercent] INT NOT NULL,
    [CompletedCount] INT NOT NULL,
    [FirstPassedAtUtc] DATETIME2 (7) NULL,
    [LastPlayedAtUtc] DATETIME2 (7) NOT NULL,
    [CreatedAtUtc] DATETIME2 (7) NOT NULL,
    [UpdatedAtUtc] DATETIME2 (7) NOT NULL,
    [RowVersion] BIGINT NOT NULL,
    CONSTRAINT [PK_StageProgress] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [UQ_StageProgress_Child_Stage] UNIQUE ([ChildProfileId], [StageCode]),
    CONSTRAINT [FK_StageProgress_ChildProfile] FOREIGN KEY ([ChildProfileId]) REFERENCES [Accounts].[ChildProfile] ([Id]) ON DELETE CASCADE,
    CONSTRAINT [CK_StageProgress_BestStars] CHECK ([BestStars] BETWEEN 0 AND 3),
    CONSTRAINT [CK_StageProgress_BestScorePercent] CHECK ([BestScorePercent] BETWEEN 0 AND 100)
);