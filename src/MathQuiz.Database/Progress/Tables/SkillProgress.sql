CREATE TABLE [Progress].[SkillProgress]
(
    [Id] UNIQUEIDENTIFIER NOT NULL,
    [ChildProfileId] UNIQUEIDENTIFIER NOT NULL,
    [SkillCode] NVARCHAR (64) NOT NULL,
    [AttemptCount] INT NOT NULL,
    [CorrectCount] INT NOT NULL,
    [ExperienceEarned] INT NOT NULL,
    [LastPracticedAtUtc] DATETIME2 (7) NOT NULL,
    [CreatedAtUtc] DATETIME2 (7) NOT NULL,
    [UpdatedAtUtc] DATETIME2 (7) NOT NULL,
    [RowVersion] BIGINT NOT NULL,
    CONSTRAINT [PK_SkillProgress] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [UQ_SkillProgress_Child_Skill] UNIQUE ([ChildProfileId], [SkillCode]),
    CONSTRAINT [FK_SkillProgress_ChildProfile] FOREIGN KEY ([ChildProfileId]) REFERENCES [Accounts].[ChildProfile] ([Id]) ON DELETE CASCADE,
    CONSTRAINT [CK_SkillProgress_Counts] CHECK ([CorrectCount] BETWEEN 0 AND [AttemptCount] AND [ExperienceEarned] >= 0)
);