CREATE TABLE [Accounts].[ParentAccountClaim]
(
    [Id] INT NOT NULL IDENTITY (1, 1),
    [UserId] UNIQUEIDENTIFIER NOT NULL,
    [ClaimType] NVARCHAR (MAX) NULL,
    [ClaimValue] NVARCHAR (MAX) NULL,
    CONSTRAINT [PK_ParentAccountClaim] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [FK_ParentAccountClaim_ParentAccount] FOREIGN KEY ([UserId]) REFERENCES [Accounts].[ParentAccount] ([Id]) ON DELETE CASCADE
);
GO
CREATE NONCLUSTERED INDEX [IX_ParentAccountClaim_UserId] ON [Accounts].[ParentAccountClaim] ([UserId]);