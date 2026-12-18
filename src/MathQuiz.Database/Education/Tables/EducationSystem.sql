CREATE TABLE [Education].[EducationSystem]
(
    [Id] UNIQUEIDENTIFIER NOT NULL,
    [Code] NVARCHAR (32) NOT NULL,
    [Name] NVARCHAR (200) NOT NULL,
    [CountryCode] NCHAR (2) NOT NULL,
    [LanguageCode] NVARCHAR (16) NOT NULL,
    [CreatedAtUtc] DATETIME2 (7) NOT NULL,
    [UpdatedAtUtc] DATETIME2 (7) NOT NULL,
    [RowVersion] BIGINT NOT NULL,
    CONSTRAINT [PK_EducationSystem] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [UQ_EducationSystem_Code] UNIQUE ([Code])
);
