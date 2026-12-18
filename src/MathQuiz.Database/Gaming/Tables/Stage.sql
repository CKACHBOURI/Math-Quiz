-- Stages : suites de questions tirées d'exercices du catalogue (RoundsJson). Premium si un exercice l'est.
CREATE TABLE [Gaming].[Stage]
(
    [Id] UNIQUEIDENTIFIER NOT NULL,
    [Code] NVARCHAR (64) NOT NULL,
    [WorldId] UNIQUEIDENTIFIER NOT NULL,
    [Order] INT NOT NULL,
    [Title] NVARCHAR (200) NOT NULL,
    [Description] NVARCHAR (1000) NULL,
    [IsChallenge] BIT NOT NULL,
    [RoundsJson] NVARCHAR (MAX) NOT NULL,
    [QuestionCount] INT NOT NULL,
    [AccessTier] NVARCHAR (16) NOT NULL,
    [CreatedAtUtc] DATETIME2 (7) NOT NULL,
    [UpdatedAtUtc] DATETIME2 (7) NOT NULL,
    [RowVersion] BIGINT NOT NULL,
    CONSTRAINT [PK_Stage] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [UQ_Stage_Code] UNIQUE ([Code]),
    CONSTRAINT [FK_Stage_World] FOREIGN KEY ([WorldId]) REFERENCES [Gaming].[World] ([Id]),
    CONSTRAINT [CK_Stage_RoundsJson] CHECK (ISJSON([RoundsJson]) = 1),
    CONSTRAINT [CK_Stage_QuestionCount] CHECK ([QuestionCount] BETWEEN 1 AND 15),
    CONSTRAINT [CK_Stage_AccessTier] CHECK ([AccessTier] IN (N'Free', N'Premium'))
);
GO
CREATE NONCLUSTERED INDEX [IX_Stage_WorldId_Order] ON [Gaming].[Stage] ([WorldId], [Order]);