-- Profil de jeu d'un enfant : pseudonyme, niveau, avatar. Ni nom réel, ni date de naissance, ni e-mail (RGPD).
CREATE TABLE [Accounts].[ChildProfile]
(
    [Id] UNIQUEIDENTIFIER NOT NULL,
    [ParentAccountId] UNIQUEIDENTIFIER NOT NULL,
    [DisplayName] NVARCHAR (20) NOT NULL,
    [SchoolLevelCode] NVARCHAR (16) NOT NULL,
    [AvatarCode] NVARCHAR (32) NOT NULL,
    [TotalExperience] INT NOT NULL,
    [CreatedAtUtc] DATETIME2 (7) NOT NULL,
    [UpdatedAtUtc] DATETIME2 (7) NOT NULL,
    [RowVersion] BIGINT NOT NULL,
    CONSTRAINT [PK_ChildProfile] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [FK_ChildProfile_ParentAccount] FOREIGN KEY ([ParentAccountId]) REFERENCES [Accounts].[ParentAccount] ([Id]) ON DELETE CASCADE,
    CONSTRAINT [CK_ChildProfile_TotalExperience] CHECK ([TotalExperience] >= 0)
);
GO
CREATE NONCLUSTERED INDEX [IX_ChildProfile_ParentAccountId] ON [Accounts].[ChildProfile] ([ParentAccountId]);