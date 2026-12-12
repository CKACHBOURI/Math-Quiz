using MathQuest.Application.Common;
using MathQuest.Contracts;
using Microsoft.EntityFrameworkCore;

namespace MathQuest.Application.Curriculum;

/// <summary>Consultation du référentiel pédagogique (lecture seule, sans suivi des entités).</summary>
public sealed class CurriculumQueries(IApplicationDbContext db)
{
    public async Task<IReadOnlyList<SchoolLevelDto>> GetSchoolLevelsAsync(CancellationToken cancellationToken) =>
        await db.SchoolLevels.AsNoTracking()
            .OrderBy(l => l.Order)
            .Select(l => new SchoolLevelDto(l.Code, l.Name, l.Order, l.SchoolCycle!.Code, l.SchoolCycle.Name))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<LearningDomainDto>> GetDomainsAsync(CancellationToken cancellationToken) =>
        await db.LearningDomains.AsNoTracking()
            .OrderBy(d => d.Code)
            .Select(d => new LearningDomainDto(d.Code, d.Name))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ChapterDto>> GetChaptersAsync(string? schoolLevel, CancellationToken cancellationToken)
    {
        var query = db.Chapters.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(schoolLevel))
        {
            await EnsureSchoolLevelExistsAsync(schoolLevel, cancellationToken);
            query = query.Where(c => c.SchoolLevel!.Code == schoolLevel);
        }

        return await query
            .OrderBy(c => c.SchoolLevel!.Order).ThenBy(c => c.Order)
            .Select(c => new ChapterDto(c.Code, c.Name, c.SchoolLevel!.Code, c.LearningDomain!.Code, c.Order, c.Skills.Count))
            .ToListAsync(cancellationToken);
    }

    public async Task<PagedResult<SkillDto>> GetSkillsAsync(
        string? schoolLevel, string? domain, string? chapter, string? search, int? page, int? pageSize, CancellationToken cancellationToken)
    {
        var paging = Paging.Normalize(page, pageSize);
        var query = db.Skills.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(schoolLevel)) query = query.Where(s => s.Chapter!.SchoolLevel!.Code == schoolLevel);
        if (!string.IsNullOrWhiteSpace(domain)) query = query.Where(s => s.Chapter!.LearningDomain!.Code == domain);
        if (!string.IsNullOrWhiteSpace(chapter)) query = query.Where(s => s.Chapter!.Code == chapter);
        if (!string.IsNullOrWhiteSpace(search))
        {
            if (search.Length > 100) throw RequestValidationException.For("search", "100 caractères maximum.");
            query = query.Where(s => s.Name.Contains(search) || s.Code.Contains(search));
        }

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderBy(s => s.Chapter!.SchoolLevel!.Order).ThenBy(s => s.Chapter!.Order).ThenBy(s => s.Order)
            .Skip(paging.Skip).Take(paging.PageSize)
            .Select(s => new SkillDto(
                s.Code,
                s.Name,
                s.Description,
                s.Chapter!.SchoolLevel!.Code,
                s.Chapter.Code,
                s.Chapter.Name,
                s.Chapter.LearningDomain!.Code,
                s.OfficialReference,
                s.ReferenceVerified,
                s.Prerequisites.Select(p => p.PrerequisiteSkill!.Code).ToList()))
            .ToListAsync(cancellationToken);

        return new PagedResult<SkillDto>(items, paging.Page, paging.PageSize, total);
    }

    private async Task EnsureSchoolLevelExistsAsync(string code, CancellationToken cancellationToken)
    {
        if (!await db.SchoolLevels.AnyAsync(l => l.Code == code, cancellationToken))
        {
            throw new NotFoundException($"Niveau scolaire '{code}' inconnu.");
        }
    }
}
