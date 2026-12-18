CREATE TABLE [Education].[LearningDomain]
(
    [Id] UNIQUEIDENTIFIER NOT NULL,
    [Code] NVARCHAR (32) NOT NULL,
    [Name] NVARCHAR (200) NOT NULL,
    [CurriculumVersionId] UNIQUEIDENTIFIER NOT NULL,
    [CreatedAtUtc] DATETIME2 (7) NOT NULL,
    [UpdatedAtUtc] DATETIME2 (7) NOT NULL,
    [RowVersion] BIGINT NOT NULL,
    CONSTRAINT [PK_LearningDomain] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [UQ_LearningDomain_Version_Code] UNIQUE ([CurriculumVersionId], [Code]),
    CONSTRAINT [FK_LearningDomain_CurriculumVersion] FOREIGN KEY ([CurriculumVersionId]) REFERENCES [Education].[CurriculumVersion] ([Id])
);
