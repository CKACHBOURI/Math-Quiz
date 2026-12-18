CREATE TABLE [Education].[DocumentSource]
(
    [Id] UNIQUEIDENTIFIER NOT NULL,
    [Code] NVARCHAR (64) NOT NULL,
    [Title] NVARCHAR (300) NOT NULL,
    [Url] NVARCHAR (1000) NULL,
    [License] NVARCHAR (200) NOT NULL,
    [CommercialUseAllowed] BIT NOT NULL,
    [RetrievedAtUtc] DATETIME2 (7) NULL,
    [Notes] NVARCHAR (2000) NULL,
    [CreatedAtUtc] DATETIME2 (7) NOT NULL,
    [UpdatedAtUtc] DATETIME2 (7) NOT NULL,
    [RowVersion] BIGINT NOT NULL,
    CONSTRAINT [PK_DocumentSource] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [UQ_DocumentSource_Code] UNIQUE ([Code])
);
