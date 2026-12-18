-- Abonnements achetés dans les boutiques (App Store, Google Play) ou sur le site (Web, prestataire de paiement, ADR-0023),
-- vérifiés côté serveur. Aucune donnée bancaire : le paiement est entièrement traité par la boutique ou le prestataire.
CREATE TABLE [Billing].[Subscription]
(
    [Id] UNIQUEIDENTIFIER NOT NULL,
    [ParentAccountId] UNIQUEIDENTIFIER NOT NULL,
    [Store] NVARCHAR (16) NOT NULL,
    [ProductId] NVARCHAR (100) NOT NULL,
    [OriginalTransactionId] NVARCHAR (200) NOT NULL,
    [Status] NVARCHAR (16) NOT NULL,
    [ExpiresAtUtc] DATETIME2 (7) NOT NULL,
    [IsSandbox] BIT NOT NULL,
    [LastVerifiedAtUtc] DATETIME2 (7) NOT NULL,
    [CreatedAtUtc] DATETIME2 (7) NOT NULL,
    [UpdatedAtUtc] DATETIME2 (7) NOT NULL,
    [RowVersion] BIGINT NOT NULL,
    CONSTRAINT [PK_Subscription] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [UQ_Subscription_Store_Transaction] UNIQUE ([Store], [OriginalTransactionId]),
    CONSTRAINT [FK_Subscription_ParentAccount] FOREIGN KEY ([ParentAccountId]) REFERENCES [Accounts].[ParentAccount] ([Id]) ON DELETE CASCADE,
    CONSTRAINT [CK_Subscription_Store] CHECK ([Store] IN (N'AppStore', N'GooglePlay', N'Web')),
    CONSTRAINT [CK_Subscription_Status] CHECK ([Status] IN (N'Active', N'GracePeriod', N'Expired', N'Revoked'))
);
GO
CREATE NONCLUSTERED INDEX [IX_Subscription_ParentAccountId] ON [Billing].[Subscription] ([ParentAccountId]);