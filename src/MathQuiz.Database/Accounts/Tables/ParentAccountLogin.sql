-- Connexions externes (non utilisées à ce jour ; table imposée par le schéma Identity).
CREATE TABLE [Accounts].[ParentAccountLogin]
(
    [LoginProvider] NVARCHAR (450) NOT NULL,
    [ProviderKey] NVARCHAR (450) NOT NULL,
    [ProviderDisplayName] NVARCHAR (MAX) NULL,
    [UserId] UNIQUEIDENTIFIER NOT NULL,
    CONSTRAINT [PK_ParentAccountLogin] PRIMARY KEY CLUSTERED ([LoginProvider], [ProviderKey]),
    CONSTRAINT [FK_ParentAccountLogin_ParentAccount] FOREIGN KEY ([UserId]) REFERENCES [Accounts].[ParentAccount] ([Id]) ON DELETE CASCADE
);
GO
CREATE NONCLUSTERED INDEX [IX_ParentAccountLogin_UserId] ON [Accounts].[ParentAccountLogin] ([UserId]);