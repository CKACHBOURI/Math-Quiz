using MathQuest.Application.Common;
using MathQuest.Domain.Common;
using MathQuest.Domain.Education;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MathQuest.Infrastructure.Persistence;

/// <summary>
/// Contexte EF Core. Le schéma SQL Server de référence est défini par le projet DACPAC (MathQuest.Database) ;
/// ce mapping doit rester aligné avec lui (voir ADR-0003). Aucune migration EF Core n'est utilisée.
/// </summary>
public sealed class MathQuestDbContext(DbContextOptions<MathQuestDbContext> options, TimeProvider timeProvider)
    : DbContext(options), IApplicationDbContext
{
    public const string EducationSchema = "Education";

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

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // SQLite (développement sans SQL Server, tests) ne gère pas les schémas.
        var schema = Database.IsSqlServer() ? EducationSchema : null;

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
            // NVARCHAR(MAX) + contrainte ISJSON côté DACPAC (voir ADR-0005).
            b.Property(x => x.DefinitionJson);
            b.HasIndex(x => x.Code).IsUnique();
            b.HasIndex(x => new { x.SkillId, x.Status });
            b.HasIndex(x => new { x.Status, x.Kind });
            b.HasOne(x => x.Skill).WithMany().HasForeignKey(x => x.SkillId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(x => x.DocumentSource).WithMany().HasForeignKey(x => x.DocumentSourceId).OnDelete(DeleteBehavior.Restrict);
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
