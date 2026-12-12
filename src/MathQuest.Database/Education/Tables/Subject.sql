CREATE TABLE [Education].[Subject]
(
    [Id] UNIQUEIDENTIFIER NOT NULL,
    [Code] NVARCHAR (32) NOT NULL,
    [Name] NVARCHAR (200) NOT NULL,
    [CreatedAtUtc] DATETIME2 (7) NOT NULL,
    [UpdatedAtUtc] DATETIME2 (7) NOT NULL,
    [RowVersion] BIGINT NOT NULL,
    CONSTRAINT [PK_Subject] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [UQ_Subject_Code] UNIQUE ([Code])
);
