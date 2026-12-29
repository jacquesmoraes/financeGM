using FamilyFinance.Application.Abstractions;
using FamilyFinance.Core.Entities;
using FamilyFinance.Core.Import;
using FamilyFinance.Core.Seed;
using Microsoft.EntityFrameworkCore;

namespace FamilyFinance.Application.Services;

public static class CategoryCatalogSeeder
{
    public static async Task EnsureAsync(IAppDbContext db, Guid workspaceId, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var existing = await db.Categories.IgnoreQueryFilters()
            .Where(x => x.WorkspaceId == workspaceId)
            .ToListAsync(cancellationToken);

        foreach (var item in PersonalCategoryCatalog.Categories)
        {
            if (existing.Any(x => x.Name == item.Name && ParentName(existing, x.ParentId) == item.Parent))
            {
                continue;
            }

            Guid? parentId = null;
            if (item.Parent is not null)
            {
                parentId = existing.FirstOrDefault(x => x.Name == item.Parent && x.ParentId is null)?.Id;
            }

            var category = new Category
            {
                Id = Guid.NewGuid(),
                WorkspaceId = workspaceId,
                ParentId = parentId,
                Name = item.Name,
                IsActive = true,
                CreatedAt = now,
                UpdatedAt = now
            };
            db.Categories.Add(category);
            existing.Add(category);
        }

        await db.SaveChangesAsync(cancellationToken);

        var categories = await db.Categories.IgnoreQueryFilters()
            .Where(x => x.WorkspaceId == workspaceId)
            .ToListAsync(cancellationToken);
        var rules = await db.CategorizationRules.IgnoreQueryFilters()
            .Where(x => x.WorkspaceId == workspaceId)
            .Select(x => x.Pattern)
            .ToListAsync(cancellationToken);
        var merchants = await db.Merchants.IgnoreQueryFilters()
            .Where(x => x.WorkspaceId == workspaceId)
            .Select(x => x.NormalizedName)
            .ToListAsync(cancellationToken);

        foreach (var rule in PersonalCategoryCatalog.Rules)
        {
            var category = categories.FirstOrDefault(x => x.Name == rule.Category && ParentName(categories, x.ParentId) == rule.Parent);
            if (category is null)
            {
                continue;
            }

            var normalized = DescriptionNormalizer.Normalize(rule.Pattern);
            if (!rules.Contains(rule.Pattern))
            {
                db.CategorizationRules.Add(new CategorizationRule
                {
                    Id = Guid.NewGuid(),
                    WorkspaceId = workspaceId,
                    CategoryId = category.Id,
                    Pattern = rule.Pattern,
                    MatchType = rule.MatchType,
                    Priority = rule.Priority,
                    IsActive = true,
                    CreatedAt = now,
                    UpdatedAt = now
                });
            }

            if (!merchants.Contains(normalized))
            {
                db.Merchants.Add(new Merchant
                {
                    Id = Guid.NewGuid(),
                    WorkspaceId = workspaceId,
                    Name = rule.Pattern,
                    NormalizedName = normalized,
                    CategoryId = category.Id,
                    CreatedAt = now,
                    UpdatedAt = now
                });
            }
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private static string? ParentName(IReadOnlyCollection<Category> categories, Guid? parentId)
        => parentId is Guid id ? categories.FirstOrDefault(x => x.Id == id)?.Name : null;
}
