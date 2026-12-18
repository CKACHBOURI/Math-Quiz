-- Traçabilité des consentements (objet, version des documents, date de recueil et de retrait). Pas d'adresse IP.
CREATE TABLE [Accounts].[Consent]
(
    [Id] UNIQUEIDENTIFIER NOT NULL,
    [ParentAccountId] UNIQUEIDENTIFIER NOT NULL,
    [Type] NVARCHAR (32) NOT NULL,
    [DocumentVersion] NVARCHAR (32) NOT NULL,
    [GivenAtUtc] DATETIME2 (7) NOT NULL,
    [WithdrawnAtUtc] DATETIME2 (7) NULL,
    [CreatedAtUtc] DATETIME2 (7) NOT NULL,
    [UpdatedAtUtc] DATETIME2 (7) NOT NULL,
    [RowVersion] BIGINT NOT NULL,
    CONSTRAINT [PK_Consent] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [FK_Consent_ParentAccount] FOREIGN KEY ([ParentAccountId]) REFERENCES [Accounts].[ParentAccount] ([Id]) ON DELETE CASCADE,
    CONSTRAINT [CK_Consent_Type] CHECK ([Type] IN (N'TermsOfService', N'PrivacyPolicy', N'ChildDataProcessing', N'ParentalAuthority', N'ImmediateAccessWaiver'))
);
GO
CREATE NONCLUSTERED INDEX [IX_Consent_ParentAccountId_Type] ON [Accounts].[Consent] ([ParentAccountId], [Type]);