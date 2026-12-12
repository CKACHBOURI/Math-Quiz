-- Comptes parents (ASP.NET Core Identity). Seul l'adulte a des identifiants. PhoneNumber et TwoFactorEnabled
-- font partie du schéma Identity mais ne sont pas collectés/utilisés par MathQuest (minimisation, voir ADR-0010).
CREATE TABLE [Accounts].[ParentAccount]
(
    [Id] UNIQUEIDENTIFIER NOT NULL,
    [CreatedAtUtc] DATETIME2 (7) NOT NULL,
    [UserName] NVARCHAR (256) NULL,
    [NormalizedUserName] NVARCHAR (256) NULL,
    [Email] NVARCHAR (256) NULL,
    [NormalizedEmail] NVARCHAR (256) NULL,
    [EmailConfirmed] BIT NOT NULL,
    [PasswordHash] NVARCHAR (MAX) NULL,
    [SecurityStamp] NVARCHAR (MAX) NULL,
    [ConcurrencyStamp] NVARCHAR (MAX) NULL,
    [PhoneNumber] NVARCHAR (MAX) NULL,
    [PhoneNumberConfirmed] BIT NOT NULL,
    [TwoFactorEnabled] BIT NOT NULL,
    [LockoutEnd] DATETIMEOFFSET NULL,
    [LockoutEnabled] BIT NOT NULL,
    [AccessFailedCount] INT NOT NULL,
    CONSTRAINT [PK_ParentAccount] PRIMARY KEY CLUSTERED ([Id])
);
GO
CREATE UNIQUE NONCLUSTERED INDEX [UserNameIndex] ON [Accounts].[ParentAccount] ([NormalizedUserName]) WHERE [NormalizedUserName] IS NOT NULL;
GO
CREATE NONCLUSTERED INDEX [EmailIndex] ON [Accounts].[ParentAccount] ([NormalizedEmail]);