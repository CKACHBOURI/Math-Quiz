CREATE TABLE [Education].[CurriculumVersion]
(
    [Id] UNIQUEIDENTIFIER NOT NULL,
    [Code] NVARCHAR (32) NOT NULL,
    [Name] NVARCHAR (200) NOT NULL,
    [EducationSystemId] UNIQUEIDENTIFIER NOT NULL,
    [SubjectId] UNIQUEIDENTIFIER NOT NULL,
    [OfficialReference] NVARCHAR (500) NULL,
    [IsCurrent] BIT NOT NULL,
    [CreatedAtUtc] DATETIME2 (7) NOT NULL,
    [UpdatedAtUtc] DATETIME2 (7) NOT NULL,
    [RowVersion] BIGINT NOT NULL,
    CONSTRAINT [PK_CurriculumVersion] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [UQ_CurriculumVersion_Code] UNIQUE ([Code]),
    CONSTRAINT [FK_CurriculumVersion_EducationSystem] FOREIGN KEY ([EducationSystemId]) REFERENCES [Education].[EducationSystem] ([Id]),
    CONSTRAINT [FK_CurriculumVersion_Subject] FOREIGN KEY ([SubjectId]) REFERENCES [Education].[Subject] ([Id])
);
GO
CREATE NONCLUSTERED INDEX [IX_CurriculumVersion_EducationSystemId] ON [Education].[CurriculumVersion] ([EducationSystemId]);
GO
CREATE NONCLUSTERED INDEX [IX_CurriculumVersion_SubjectId] ON [Education].[CurriculumVersion] ([SubjectId]);
