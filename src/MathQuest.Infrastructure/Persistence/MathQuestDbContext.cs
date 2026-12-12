using MathQuest.Application.Common;
using MathQuest.Domain.Accounts;
using MathQuest.Domain.Billing;
using MathQuest.Domain.Common;
using MathQuest.Domain.Education;
using MathQuest.Domain.Gaming;
using MathQuest.Domain.Progress;
using MathQuest.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MathQuest.Infrastructure.Persistence;

/// <summary>
/// Contexte EF Core. Le schéma SQL Server de référence est défini par le projet DACPAC (MathQuest.Database) ;
/// ce mapping doit rester aligné avec lui (voir ADR-0003). Aucune migration EF Core n'est utilisée.
/// </summary>
public sealed class MathQuestDbContext(DbContextOptions<MathQuestDbContext> options, TimeProvider timeProvider)
    : IdentityUserContext<ParentAccount, Guid>(options), IApplicationDbContext
{
    public const string EducationSchema = "Education";
    public const string AccountsSchema = "Accounts";
    public const string ProgressSchema = "Progress";
    public const string BillingSchema = "Billing";
    public const string GamingSchema = "Gaming";

    public DbSet<EducationSystem> EducationSystems => Set<EducationSystem>();
    public DbSet<Subject> Subjects => Set<Subject>();
    public DbSet<CurriculumVersion> CurriculumVersions => Set<CurriculumVersion>();
    public DbSet<SchoolCycle> SchoolCycles => Set<SchoolCycle>();
    public DbSet<SchoolLevel> SchoolLevels => Set<SchoolLevel>();
    public DbSet<LearningDomain> LearningDomains => Set<LearningDomain>();
    public DbSet<Chapter> Chapters => Set<Chapter>();
    public DbSet<Skill> Skills => Set<Skill>();
    public DbSet<SkillPrerequisite> SkillPrerequisites => Set<SkillPrerequisite>();
    public DbSet<ExerciseContent> Exercises => Set<ExerciseContent>();
    public DbSet<DocumentSource> DocumentSources => Set<DocumentSource>();
    public DbSet<ChildProfile> ChildProfiles => Set<ChildProfile>();
    public DbSet<ConsentRecord> Consents => Set<ConsentRecord>();
    public DbSet<ExerciseAttempt> ExerciseAttempts => Set<ExerciseAttempt>();
    public DbSet<SkillProgress> SkillProgress => Set<SkillProgress>();
    public DbSet<Subscription> Subscriptions => Set<Subscription>();
    public DbSet<GameWorld> Worlds => Set<GameWorld>();
    public DbSet<GameStage> Stages => Set<GameStage>();
    public DbSet<ChildStageProgress> StageProgress => Set<ChildStageProgress>();
    public DbSet<StageRun> StageRuns => Set<StageRun>();

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        StampEntities();
        return base.SaveChangesAsync(cancellationToken);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        StampEntities();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        var modelBuilder = builder;

        // SQLite (développement sans SQL Server, tests) ne gère pas les schémas.
        var isSqlServer = Database.IsSqlServer();
        var schema = isSqlServer ? EducationSchema : null;
        ConfigureAccounts(modelBuilder, isSqlServer ? AccountsSchema : null);
        ConfigureProgress(modelBuilder, isSqlServer ? ProgressSchema : null);
        ConfigureBilling(modelBuilder, isSqlServer ? BillingSchema : null);
        ConfigureGaming(modelBuilder, isSqlServer ? GamingSchema : null, isSqlServer ? ProgressSchema : null);

        modelBuilder.Entity<EducationSystem>(b =>
        {
            ConfigureEntity(b, "EducationSystem", schema);
            b.Property(x => x.Code).HasMaxLength(32);
            b.Property(x => x.Name).HasMaxLength(200);
            b.Property(x => x.CountryCode).HasMaxLength(2).IsFixedLength();
            b.Property(x => x.LanguageCode).HasMaxLength(16);
            b.HasIndex(x => x.Code).IsUnique();
        });

        modelBuilder.Entity<Subject>(b =>
        {
            ConfigureEntity(b, "Subject", schema);
            b.Property(x => x.Code).HasMaxLength(32);
            b.Property(x => x.Name).HasMaxLength(200);
            b.HasIndex(x => x.Code).IsUnique();
        });

        modelBuilder.Entity<CurriculumVersion>(b =>
        {
            ConfigureEntity(b, "CurriculumVersion", schema);
            b.Property(x => x.Code).HasMaxLength(32);
            b.Property(x => x.Name).HasMaxLength(200);
            b.Property(x => x.OfficialReference).HasMaxLength(500);
            b.HasIndex(x => x.Code).IsUnique();
            b.HasOne(x => x.EducationSystem).WithMany().HasForeignKey(x => x.EducationSystemId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(x => x.Subject).WithMany().HasForeignKey(x => x.SubjectId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<SchoolCycle>(b =>
        {
            ConfigureEntity(b, "SchoolCycle", schema);
            b.Property(x => x.Code).HasMaxLength(16);
            b.Property(x => x.Name).HasMaxLength(100);
            b.HasIndex(x => new { x.CurriculumVersionId, x.Code }).IsUnique();
            b.HasOne(x => x.CurriculumVersion).WithMany().HasForeignKey(x => x.CurriculumVersionId).OnDelete(DeleteBehavior.Restrict);
            b.HasMany(x => x.Levels).WithOne(x => x.SchoolCycle).HasForeignKey(x => x.SchoolCycleId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<SchoolLevel>(b =>
        {
            ConfigureEntity(b, "SchoolLevel", schema);
            b.Property(x => x.Code).HasMaxLength(16);
            b.Property(x => x.Name).HasMaxLength(100);
            b.HasIndex(x => x.Code).IsUnique();
        });

        modelBuilder.Entity<LearningDomain>(b =>
        {
            ConfigureEntity(b, "LearningDomain", schema);
            b.Property(x => x.Code).HasMaxLength(32);
            b.Property(x => x.Name).HasMaxLength(200);
            b.HasIndex(x => new { x.CurriculumVersionId, x.Code }).IsUnique();
            b.HasOne(x => x.CurriculumVersion).WithMany().HasForeignKey(x => x.CurriculumVersionId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Chapter>(b =>
        {
            ConfigureEntity(b, "Chapter", schema);
            b.Property(x => x.Code).HasMaxLength(64);
            b.Property(x => x.Name).HasMaxLength(200);
            b.HasIndex(x => x.Code).IsUnique();
            b.HasIndex(x => new { x.SchoolLevelId, x.Order });
            b.HasOne(x => x.LearningDomain).WithMany().HasForeignKey(x => x.LearningDomainId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(x => x.SchoolLevel).WithMany().HasForeignKey(x => x.SchoolLevelId).OnDelete(DeleteBehavior.Restrict);
            b.HasMany(x => x.Skills).WithOne(x => x.Chapter).HasForeignKey(x => x.ChapterId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Skill>(b =>
        {
            ConfigureEntity(b, "Skill", schema);
            b.Property(x => x.Code).HasMaxLength(64);
            b.Property(x => x.Name).HasMaxLength(300);
            b.Property(x => x.Description).HasMaxLength(2000);
            b.Property(x => x.OfficialReference).HasMaxLength(500);
            b.HasIndex(x => x.Code).IsUnique();
            b.HasMany(x => x.Prerequisites).WithOne(x => x.Skill).HasForeignKey(x => x.SkillId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<SkillPrerequisite>(b =>
        {
            b.ToTable("SkillPrerequisite", schema);
            b.HasKey(x => new { x.SkillId, x.PrerequisiteSkillId });
            b.HasOne(x => x.PrerequisiteSkill).WithMany().HasForeignKey(x => x.PrerequisiteSkillId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<DocumentSource>(b =>
        {
            ConfigureEntity(b, "DocumentSource", schema);
            b.Property(x => x.Code).HasMaxLength(64);
            b.Property(x => x.Title).HasMaxLength(300);
            b.Property(x => x.Url).HasMaxLength(1000);
            b.Property(x => x.License).HasMaxLength(200);
            b.Property(x => x.Notes).HasMaxLength(2000);
            b.HasIndex(x => x.Code).IsUnique();
        });

        modelBuilder.Entity<ExerciseContent>(b =>
        {
            ConfigureEntity(b, "Exercise", schema);
            b.Property(x => x.Code).HasMaxLength(64);
            b.Property(x => x.Title).HasMaxLength(200);
            b.Property(x => x.ExerciseType).HasMaxLength(32);
            b.Property(x => x.LanguageCode).HasMaxLength(16);
            b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(16);
            b.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
            b.Property(x => x.AccessTier).HasConversion<string>().HasMaxLength(16);
            // NVARCHAR(MAX) + contrainte ISJSON côté DACPAC (voir ADR-0005).
            b.Property(x => x.DefinitionJson);
            b.HasIndex(x => x.Code).IsUnique();
            b.HasIndex(x => new { x.SkillId, x.Status });
            b.HasIndex(x => new { x.Status, x.Kind });
            b.HasOne(x => x.Skill).WithMany().HasForeignKey(x => x.SkillId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(x => x.DocumentSource).WithMany().HasForeignKey(x => x.DocumentSourceId).OnDelete(DeleteBehavior.Restrict);
        });
    }

    /// <summary>Comptes parents (Identity), profils enfants et consentements.</summary>
    private static void ConfigureAccounts(ModelBuilder modelBuilder, string? schema)
    {
        modelBuilder.Entity<ParentAccount>(b =>
        {
            b.ToTable("ParentAccount", schema);
            b.Property(x => x.CreatedAtUtc);
        });
        modelBuilder.Entity<IdentityUserClaim<Guid>>().ToTable("ParentAccountClaim", schema);
        modelBuilder.Entity<IdentityUserLogin<Guid>>().ToTable("ParentAccountLogin", schema);
        modelBuilder.Entity<IdentityUserToken<Guid>>().ToTable("ParentAccountToken", schema);

        modelBuilder.Entity<ChildProfile>(b =>
        {
            ConfigureEntity(b, "ChildProfile", schema);
            b.Property(x => x.DisplayName).HasMaxLength(ChildProfile.DisplayNameMaxLength);
            b.Property(x => x.SchoolLevelCode).HasMaxLength(16);
            b.Property(x => x.AvatarCode).HasMaxLength(32);
            b.HasIndex(x => x.ParentAccountId);
            b.HasOne<ParentAccount>().WithMany().HasForeignKey(x => x.ParentAccountId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ConsentRecord>(b =>
        {
            ConfigureEntity(b, "Consent", schema);
            b.Property(x => x.Type).HasConversion<string>().HasMaxLength(32);
            b.Property(x => x.DocumentVersion).HasMaxLength(32);
            b.HasIndex(x => new { x.ParentAccountId, x.Type });
            b.HasOne<ParentAccount>().WithMany().HasForeignKey(x => x.ParentAccountId).OnDelete(DeleteBehavior.Cascade);
        });
    }

    /// <summary>Réponses et progression des enfants.</summary>
    private static void ConfigureProgress(ModelBuilder modelBuilder, string? schema)
    {
        modelBuilder.Entity<ExerciseAttempt>(b =>
        {
            ConfigureEntity(b, "ExerciseAttempt", schema);
            b.Property(x => x.ExerciseCode).HasMaxLength(64);
            b.Property(x => x.SkillCode).HasMaxLength(64);
            b.Property(x => x.Outcome).HasMaxLength(32);
            b.HasIndex(x => new { x.ChildProfileId, x.ExerciseCode, x.Seed });
            b.HasOne<ChildProfile>().WithMany().HasForeignKey(x => x.ChildProfileId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<SkillProgress>(b =>
        {
            ConfigureEntity(b, "SkillProgress", schema);
            b.Property(x => x.SkillCode).HasMaxLength(64);
            b.HasIndex(x => new { x.ChildProfileId, x.SkillCode }).IsUnique();
            b.HasOne<ChildProfile>().WithMany().HasForeignKey(x => x.ChildProfileId).OnDelete(DeleteBehavior.Cascade);
        });
    }

    /// <summary>Mondes et stages (schéma Gaming) ; parties et meilleurs résultats des enfants (schéma Progress).</summary>
    private static void ConfigureGaming(ModelBuilder modelBuilder, string? gamingSchema, string? progressSchema)
    {
        modelBuilder.Entity<GameWorld>(b =>
        {
            ConfigureEntity(b, "World", gamingSchema);
            b.Property(x => x.Code).HasMaxLength(64);
            b.Property(x => x.Title).HasMaxLength(200);
            b.Property(x => x.Description).HasMaxLength(1000);
            b.Property(x => x.SchoolLevelCode).HasMaxLength(16);
            b.Property(x => x.Theme).HasMaxLength(32);
            b.HasIndex(x => x.Code).IsUnique();
        });

        modelBuilder.Entity<GameStage>(b =>
        {
            ConfigureEntity(b, "Stage", gamingSchema);
            b.Property(x => x.Code).HasMaxLength(64);
            b.Property(x => x.Title).HasMaxLength(200);
            b.Property(x => x.Description).HasMaxLength(1000);
            b.Property(x => x.RoundsJson);
            b.Property(x => x.AccessTier).HasConversion<string>().HasMaxLength(16);
            b.HasIndex(x => x.Code).IsUnique();
            b.HasIndex(x => new { x.WorldId, x.Order });
            b.HasOne(x => x.World).WithMany().HasForeignKey(x => x.WorldId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ChildStageProgress>(b =>
        {
            ConfigureEntity(b, "StageProgress", progressSchema);
            b.Property(x => x.StageCode).HasMaxLength(64);
            b.HasIndex(x => new { x.ChildProfileId, x.StageCode }).IsUnique();
            b.HasOne<ChildProfile>().WithMany().HasForeignKey(x => x.ChildProfileId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<StageRun>(b =>
        {
            ConfigureEntity(b, "StageRun", progressSchema);
            b.Property(x => x.StageCode).HasMaxLength(64);
            b.Property(x => x.QuestionsJson);
            b.HasIndex(x => new { x.ChildProfileId, x.StartedAtUtc });
            b.HasOne<ChildProfile>().WithMany().HasForeignKey(x => x.ChildProfileId).OnDelete(DeleteBehavior.Cascade);
        });
    }

    /// <summary>Abonnements achetés dans les boutiques d'applications.</summary>
    private static void ConfigureBilling(ModelBuilder modelBuilder, string? schema)
    {
        modelBuilder.Entity<Subscription>(b =>
        {
            ConfigureEntity(b, "Subscription", schema);
            b.Property(x => x.Store).HasConversion<string>().HasMaxLength(16);
            b.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            b.Property(x => x.ProductId).HasMaxLength(100);
            b.Property(x => x.OriginalTransactionId).HasMaxLength(200);
            b.HasIndex(x => new { x.Store, x.OriginalTransactionId }).IsUnique();
            b.HasIndex(x => x.ParentAccountId);
            b.HasOne<ParentAccount>().WithMany().HasForeignKey(x => x.ParentAccountId).OnDelete(DeleteBehavior.Cascade);
        });
    }

    private static void ConfigureEntity<T>(EntityTypeBuilder<T> builder, string table, string? schema)
        where T : Entity
    {
        builder.ToTable(table, schema);
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.RowVersion).IsConcurrencyToken();
    }

    private void StampEntities()
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        foreach (var entry in ChangeTracker.Entries<Entity>())
        {
            switch (entry.State)
            {
                case EntityState.Added:
                    entry.Entity.CreatedAtUtc = now;
                    entry.Entity.UpdatedAtUtc = now;
                    entry.Entity.RowVersion = 1;
                    break;
                case EntityState.Modified:
                    entry.Entity.UpdatedAtUtc = now;
                    entry.Entity.RowVersion++;
                    break;
            }
        }
    }
}
