CREATE TABLE [Accounts].[ParentAccountToken]
(
    [UserId] UNIQUEIDENTIFIER NOT NULL,
    [LoginProvider] NVARCHAR (450) NOT NULL,
    [Name] NVARCHAR (450) NOT NULL,
    [Value] NVARCHAR (MAX) NULL,
    CONSTRAINT [PK_ParentAccountToken] PRIMARY KEY CLUSTERED ([UserId], [LoginProvider], [Name]),
    CONSTRAINT [FK_ParentAccountToken_ParentAccount] FOREIGN KEY ([UserId]) REFERENCES [Accounts].[ParentAccount] ([Id]) ON DELETE CASCADE
);