CREATE TABLE [Education].[SchoolLevel]
(
    [Id] UNIQUEIDENTIFIER NOT NULL,
    [Code] NVARCHAR (16) NOT NULL,
    [Name] NVARCHAR (100) NOT NULL,
    [Order] INT NOT NULL,
    [SchoolCycleId] UNIQUEIDENTIFIER NOT NULL,
    [CreatedAtUtc] DATETIME2 (7) NOT NULL,
    [UpdatedAtUtc] DATETIME2 (7) NOT NULL,
    [RowVersion] BIGINT NOT NULL,
    CONSTRAINT [PK_SchoolLevel] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [UQ_SchoolLevel_Code] UNIQUE ([Code]),
    CONSTRAINT [FK_SchoolLevel_SchoolCycle] FOREIGN KEY ([SchoolCycleId]) REFERENCES [Education].[SchoolCycle] ([Id])
);
GO
CREATE NONCLUSTERED INDEX [IX_SchoolLevel_SchoolCycleId] ON [Education].[SchoolLevel] ([SchoolCycleId]);
