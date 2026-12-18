CREATE TABLE [Education].[Skill]
(
    [Id] UNIQUEIDENTIFIER NOT NULL,
    [Code] NVARCHAR (64) NOT NULL,
    [Name] NVARCHAR (300) NOT NULL,
    [Description] NVARCHAR (2000) NULL,
    [Order] INT NOT NULL,
    [ChapterId] UNIQUEIDENTIFIER NOT NULL,
    [OfficialReference] NVARCHAR (500) NULL,
    [ReferenceVerified] BIT NOT NULL,
    [CreatedAtUtc] DATETIME2 (7) NOT NULL,
    [UpdatedAtUtc] DATETIME2 (7) NOT NULL,
    [RowVersion] BIGINT NOT NULL,
    CONSTRAINT [PK_Skill] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [UQ_Skill_Code] UNIQUE ([Code]),
    CONSTRAINT [FK_Skill_Chapter] FOREIGN KEY ([ChapterId]) REFERENCES [Education].[Chapter] ([Id])
);
GO
CREATE NONCLUSTERED INDEX [IX_Skill_ChapterId] ON [Education].[Skill] ([ChapterId]);
