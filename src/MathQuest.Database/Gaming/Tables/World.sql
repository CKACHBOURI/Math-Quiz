-- Mondes du jeu (un par niveau scolaire), importés depuis content/Worlds.
CREATE TABLE [Gaming].[World]
(
    [Id] UNIQUEIDENTIFIER NOT NULL,
    [Code] NVARCHAR (64) NOT NULL,
    [Title] NVARCHAR (200) NOT NULL,
    [Description] NVARCHAR (1000) NULL,
    [SchoolLevelCode] NVARCHAR (16) NOT NULL,
    [Order] INT NOT NULL,
    [Theme] NVARCHAR (32) NOT NULL,
    [CreatedAtUtc] DATETIME2 (7) NOT NULL,
    [UpdatedAtUtc] DATETIME2 (7) NOT NULL,
    [RowVersion] BIGINT NOT NULL,
    CONSTRAINT [PK_World] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [UQ_World_Code] UNIQUE ([Code])
);