CREATE TABLE [Education].[Chapter]
(
    [Id] UNIQUEIDENTIFIER NOT NULL,
    [Code] NVARCHAR (64) NOT NULL,
    [Name] NVARCHAR (200) NOT NULL,
    [Order] INT NOT NULL,
    [LearningDomainId] UNIQUEIDENTIFIER NOT NULL,
    [SchoolLevelId] UNIQUEIDENTIFIER NOT NULL,
    [CreatedAtUtc] DATETIME2 (7) NOT NULL,
    [UpdatedAtUtc] DATETIME2 (7) NOT NULL,
    [RowVersion] BIGINT NOT NULL,
    CONSTRAINT [PK_Chapter] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [UQ_Chapter_Code] UNIQUE ([Code]),
    CONSTRAINT [FK_Chapter_LearningDomain] FOREIGN KEY ([LearningDomainId]) REFERENCES [Education].[LearningDomain] ([Id]),
    CONSTRAINT [FK_Chapter_SchoolLevel] FOREIGN KEY ([SchoolLevelId]) REFERENCES [Education].[SchoolLevel] ([Id])
);
GO
CREATE NONCLUSTERED INDEX [IX_Chapter_SchoolLevelId_Order] ON [Education].[Chapter] ([SchoolLevelId], [Order]);
GO
CREATE NONCLUSTERED INDEX [IX_Chapter_LearningDomainId] ON [Education].[Chapter] ([LearningDomainId]);
