using System.Globalization;
using FamilyFinance.Application.Abstractions;
using FamilyFinance.Application.Common;
using FamilyFinance.Application.Contracts;
using FamilyFinance.Core.Entities;
using FamilyFinance.Core.Enums;
using FamilyFinance.Core.Import;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace FamilyFinance.Application.Services;

public sealed class CategoryService
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IAuditService _audit;
    private readonly CategorizationService _categorization;
    private readonly IValidator<UpsertCategoryRequest> _categoryValidator;
    private readonly IValidator<UpsertCategorizationRuleRequest> _ruleValidator;

    public CategoryService(
        IAppDbContext db,
        ICurrentUser currentUser,
        IAuditService audit,
        CategorizationService categorization,
        IValidator<UpsertCategoryRequest> categoryValidator,
        IValidator<UpsertCategorizationRuleRequest> ruleValidator)
    {
        _db = db;
        _currentUser = currentUser;
        _audit = audit;
        _categorization = categorization;
        _categoryValidator = categoryValidator;
        _ruleValidator = ruleValidator;
    }

    public async Task<IReadOnlyList<CategoryDto>> ListCategoriesAsync(CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        var categories = await _db.Categories.ToListAsync(cancellationToken);
        var culture = CultureInfo.GetCultureInfo("pt-BR");
        return categories
            .Select(item => ToDto(item, categories))
            .OrderBy(item => item.DisplayName, StringComparer.Create(culture, ignoreCase: true))
            .ToList();
    }

    public async Task<CategoryDto> CreateCategoryAsync(UpsertCategoryRequest request, CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        await ValidationHelper.ValidateAsync(_categoryValidator, request, cancellationToken);
        await EnsureParentAsync(request.ParentId, cancellationToken);
        var now = DateTimeOffset.UtcNow;
        var entity = new Category
        {
            Id = Guid.NewGuid(),
            WorkspaceId = _currentUser.WorkspaceId!.Value,
            ParentId = request.ParentId,
            Name = request.Name.Trim(),
            IsActive = request.IsActive,
            CreatedAt = now,
            UpdatedAt = now
        };
        _db.Categories.Add(entity);
        await _db.SaveChangesAsync(cancellationToken);
        await _audit.WriteAsync("category.created", nameof(Category), entity.Id, cancellationToken);
        var categories = await _db.Categories.ToListAsync(cancellationToken);
        return ToDto(entity, categories);
    }

    public async Task<CategoryDto> UpdateCategoryAsync(Guid id, UpsertCategoryRequest request, CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        await ValidationHelper.ValidateAsync(_categoryValidator, request, cancellationToken);
        var entity = await _db.Categories.FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
            ?? throw new NotFoundException("Categoria não encontrada.");
        if (request.ParentId == id)
        {
            throw new ConflictException("Uma categoria não pode ser pai dela mesma.");
        }

        await EnsureParentAsync(request.ParentId, cancellationToken);
        entity.Name = request.Name.Trim();
        entity.ParentId = request.ParentId;
        entity.IsActive = request.IsActive;
        entity.UpdatedAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);
        await _audit.WriteAsync("category.updated", nameof(Category), entity.Id, cancellationToken);
        var categories = await _db.Categories.ToListAsync(cancellationToken);
        return ToDto(entity, categories);
    }

    public async Task<IReadOnlyList<CategorizationRuleDto>> ListRulesAsync(CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        await _categorization.InferMissingKindOverridesForListingAsync(cancellationToken);
        var rules = await _db.CategorizationRules.Include(x => x.Category).OrderByDescending(x => x.Priority).ThenBy(x => x.Pattern).ToListAsync(cancellationToken);
        return rules.Select(ToRuleDto).ToList();
    }

    public async Task<CategorizationRuleDto> CreateRuleAsync(UpsertCategorizationRuleRequest request, CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        await ValidationHelper.ValidateAsync(_ruleValidator, request, cancellationToken);
        await EnsureCategoryAsync(request.CategoryId, cancellationToken);
        var now = DateTimeOffset.UtcNow;
        var entity = new CategorizationRule
        {
            Id = Guid.NewGuid(),
            WorkspaceId = _currentUser.WorkspaceId!.Value,
            CategoryId = request.CategoryId,
            Pattern = request.Pattern.Trim(),
            MatchType = request.MatchType,
            Priority = request.Priority,
            IsActive = request.IsActive,
            InstitutionId = request.InstitutionId,
            AccountId = request.AccountId,
            CreditCardId = request.CreditCardId,
            KindOverride = request.KindOverride,
            CreatedAt = now,
            UpdatedAt = now
        };
        _db.CategorizationRules.Add(entity);
        await UpsertMerchantAsync(entity, cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);
        await _audit.WriteAsync("categorization-rule.created", nameof(CategorizationRule), entity.Id, cancellationToken);
        entity.Category = await _db.Categories.FirstAsync(x => x.Id == entity.CategoryId, cancellationToken);
        return ToRuleDto(entity);
    }

    public async Task<CategorizationRuleDto> UpdateRuleAsync(Guid id, UpsertCategorizationRuleRequest request, CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        await ValidationHelper.ValidateAsync(_ruleValidator, request, cancellationToken);
        var entity = await _db.CategorizationRules.Include(x => x.Category).FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
            ?? throw new NotFoundException("Regra não encontrada.");
        await EnsureCategoryAsync(request.CategoryId, cancellationToken);
        entity.CategoryId = request.CategoryId;
        entity.Pattern = request.Pattern.Trim();
        entity.MatchType = request.MatchType;
        entity.Priority = request.Priority;
        entity.IsActive = request.IsActive;
        entity.InstitutionId = request.InstitutionId;
        entity.AccountId = request.AccountId;
        entity.CreditCardId = request.CreditCardId;
        entity.KindOverride = request.KindOverride;
        entity.UpdatedAt = DateTimeOffset.UtcNow;
        await SyncRuleMerchantAsync(entity, cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);
        await _audit.WriteAsync("categorization-rule.updated", nameof(CategorizationRule), entity.Id, cancellationToken);
        entity.Category = await _db.Categories.FirstAsync(x => x.Id == entity.CategoryId, cancellationToken);
        return ToRuleDto(entity);
    }

    public async Task ApplyRuleAsync(Guid id, CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        var rule = await _db.CategorizationRules.FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
            ?? throw new NotFoundException("Regra não encontrada.");
        if (!rule.IsActive)
        {
            throw new ConflictException("Não é possível aplicar uma regra inativa.");
        }

        await _categorization.ApplyRuleRetroactivelyAsync(rule, cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);
        await _audit.WriteAsync("categorization-rule.applied", nameof(CategorizationRule), rule.Id, cancellationToken);
    }

    private async Task UpsertMerchantAsync(CategorizationRule rule, CancellationToken cancellationToken)
    {
        var normalized = DescriptionNormalizer.StableKey(rule.Pattern);
        if (!DescriptionNormalizer.IsUsableLearningKey(normalized) || !rule.IsActive)
        {
            return;
        }

        var merchants = await _db.Merchants.ToListAsync(cancellationToken);
        var merchant = merchants.FirstOrDefault(x => DescriptionNormalizer.StableKey(x.NormalizedName) == normalized);
        if (merchant is null)
        {
            _db.Merchants.Add(new Merchant
            {
                Id = Guid.NewGuid(),
                WorkspaceId = rule.WorkspaceId,
                Name = rule.Pattern,
                NormalizedName = normalized,
                CategoryId = rule.CategoryId,
                Origin = MerchantOrigin.Rule,
                SourceRuleId = rule.Id,
                InstitutionId = rule.InstitutionId,
                AccountId = rule.AccountId,
                CreditCardId = rule.CreditCardId,
                CreatedAt = DateTimeOffset.UtcNow,
                UpdatedAt = DateTimeOffset.UtcNow
            });
            return;
        }

        if (merchant.Origin == MerchantOrigin.Manual)
        {
            return;
        }

        merchant.CategoryId = rule.CategoryId;
        merchant.Origin = MerchantOrigin.Rule;
        merchant.SourceRuleId = rule.Id;
        merchant.InstitutionId = rule.InstitutionId;
        merchant.AccountId = rule.AccountId;
        merchant.CreditCardId = rule.CreditCardId;
        merchant.UpdatedAt = DateTimeOffset.UtcNow;
    }

    private async Task SyncRuleMerchantAsync(CategorizationRule rule, CancellationToken cancellationToken)
    {
        var merchants = await _db.Merchants.Where(x => x.SourceRuleId == rule.Id && x.Origin == MerchantOrigin.Rule).ToListAsync(cancellationToken);
        if (!rule.IsActive)
        {
            _db.Merchants.RemoveRange(merchants);
            var normalized = DescriptionNormalizer.StableKey(rule.Pattern);
            var leftoverMerchants = await _db.Merchants.ToListAsync(cancellationToken);
            var leftover = leftoverMerchants.FirstOrDefault(x => DescriptionNormalizer.StableKey(x.NormalizedName) == normalized);
            if (leftover is not null && merchants.Any(x => x.Id == leftover.Id))
            {
                leftover = null;
            }

            if (leftover is not null && leftover.Origin != MerchantOrigin.Manual)
            {
                _db.Merchants.Remove(leftover);
            }
            else if (leftover is not null)
            {
                var leftoverKey = DescriptionNormalizer.StableKey(leftover.NormalizedName);
                var manualDescriptions = await _db.Transactions
                    .Where(x => !x.IsReversed && x.CategorizationSource == CategorizationSource.Manual)
                    .Select(x => x.NormalizedDescription)
                    .ToListAsync(cancellationToken);
                var independentlyLearned = manualDescriptions.Any(description => DescriptionNormalizer.StableKey(description) == leftoverKey);
                if (!independentlyLearned)
                {
                    _db.Merchants.Remove(leftover);
                }
            }

            return;
        }

        if (merchants.Count == 0)
        {
            await UpsertMerchantAsync(rule, cancellationToken);
            return;
        }

        foreach (var merchant in merchants)
        {
            merchant.CategoryId = rule.CategoryId;
            merchant.Name = rule.Pattern;
            merchant.NormalizedName = DescriptionNormalizer.StableKey(rule.Pattern);
            merchant.InstitutionId = rule.InstitutionId;
            merchant.AccountId = rule.AccountId;
            merchant.CreditCardId = rule.CreditCardId;
            merchant.UpdatedAt = DateTimeOffset.UtcNow;
        }
    }

    private async Task EnsureParentAsync(Guid? parentId, CancellationToken cancellationToken)
    {
        if (parentId is null)
        {
            return;
        }

        var parent = await _db.Categories.FirstOrDefaultAsync(x => x.Id == parentId, cancellationToken)
            ?? throw new NotFoundException("Categoria pai não encontrada.");
        if (parent.ParentId is not null)
        {
            throw new ConflictException("Use apenas um nível de subcategoria.");
        }
    }

    private async Task EnsureCategoryAsync(Guid categoryId, CancellationToken cancellationToken)
    {
        var category = await _db.Categories.FirstOrDefaultAsync(x => x.Id == categoryId, cancellationToken)
            ?? throw new NotFoundException("Categoria não encontrada.");
        if (!category.IsActive)
        {
            throw new ConflictException("Não é possível usar uma categoria inativa.");
        }
    }

    private static CategoryDto ToDto(Category category, IReadOnlyCollection<Category> all)
    {
        var parent = category.ParentId is Guid parentId ? all.FirstOrDefault(x => x.Id == parentId) : null;
        var display = parent is null ? category.Name : $"{parent.Name} / {category.Name}";
        return new CategoryDto(category.Id, category.ParentId, category.Name, display, category.IsActive);
    }

    private static CategorizationRuleDto ToRuleDto(CategorizationRule rule)
        => new(
            rule.Id,
            rule.CategoryId,
            rule.Category.Name,
            rule.Pattern,
            rule.MatchType,
            rule.Priority,
            rule.IsActive,
            rule.InstitutionId,
            rule.AccountId,
            rule.CreditCardId,
            rule.KindOverride);

    private void EnsureWorkspace()
    {
        if (_currentUser.WorkspaceId is null)
        {
            throw new ForbiddenException("Workspace não selecionado.");
        }
    }
}
