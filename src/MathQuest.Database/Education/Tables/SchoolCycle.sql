CREATE TABLE [Education].[SchoolCycle]
(
    [Id] UNIQUEIDENTIFIER NOT NULL,
    [Code] NVARCHAR (16) NOT NULL,
    [Name] NVARCHAR (100) NOT NULL,
    [CurriculumVersionId] UNIQUEIDENTIFIER NOT NULL,
    [CreatedAtUtc] DATETIME2 (7) NOT NULL,
    [UpdatedAtUtc] DATETIME2 (7) NOT NULL,
    [RowVersion] BIGINT NOT NULL,
    CONSTRAINT [PK_SchoolCycle] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [UQ_SchoolCycle_Version_Code] UNIQUE ([CurriculumVersionId], [Code]),
    CONSTRAINT [FK_SchoolCycle_CurriculumVersion] FOREIGN KEY ([CurriculumVersionId]) REFERENCES [Education].[CurriculumVersion] ([Id])
);
