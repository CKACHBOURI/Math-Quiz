CREATE TABLE [Education].[SkillPrerequisite]
(
    [SkillId] UNIQUEIDENTIFIER NOT NULL,
    [PrerequisiteSkillId] UNIQUEIDENTIFIER NOT NULL,
    CONSTRAINT [PK_SkillPrerequisite] PRIMARY KEY CLUSTERED ([SkillId], [PrerequisiteSkillId]),
    CONSTRAINT [FK_SkillPrerequisite_Skill] FOREIGN KEY ([SkillId]) REFERENCES [Education].[Skill] ([Id]) ON DELETE CASCADE,
    CONSTRAINT [FK_SkillPrerequisite_Prerequisite] FOREIGN KEY ([PrerequisiteSkillId]) REFERENCES [Education].[Skill] ([Id]),
    CONSTRAINT [CK_SkillPrerequisite_NotSelf] CHECK ([SkillId] <> [PrerequisiteSkillId])
);
GO
CREATE NONCLUSTERED INDEX [IX_SkillPrerequisite_PrerequisiteSkillId] ON [Education].[SkillPrerequisite] ([PrerequisiteSkillId]);
