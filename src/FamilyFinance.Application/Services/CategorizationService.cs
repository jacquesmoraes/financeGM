using FamilyFinance.Application.Abstractions;
using FamilyFinance.Core.Cards;
using FamilyFinance.Core.Categorization;
using FamilyFinance.Core.Entities;
using FamilyFinance.Core.Enums;
using FamilyFinance.Core.Import;
using Microsoft.EntityFrameworkCore;

namespace FamilyFinance.Application.Services;

public sealed class CategorizationService
{
    private readonly IAppDbContext _db;
    private readonly ITransactionCategorizationProvider _provider;

    public CategorizationService(IAppDbContext db, ITransactionCategorizationProvider provider)
    {
        _db = db;
        _provider = provider;
    }

    public async Task ApplyToBatchAsync(ImportBatch batch, CancellationToken cancellationToken)
    {
        var context = await LoadContextAsync(cancellationToken);
        foreach (var document in batch.Documents)
        {
            foreach (var record in document.Records.Where(x => x.Status != ImportRecordStatus.Invalid))
            {
                if (record.CategorizationSource == CategorizationSource.Manual)
                {
                    continue;
                }

                await ApplyAsync(record, document, context, cancellationToken);
            }
        }
    }

    public async Task ApplyToUncategorizedTransactionsAsync(CancellationToken cancellationToken)
    {
        var context = await LoadContextAsync(cancellationToken);
        var closedMonths = await ClosedMonthsAsync(cancellationToken);
        var transactions = await _db.Transactions
            .Where(x => !x.IsReversed && x.CategoryId == null && x.CategorizationSource != CategorizationSource.Manual)
            .ToListAsync(cancellationToken);
        transactions = transactions.Where(x => !closedMonths.Contains(x.CompetenceMonth)).ToList();
        var documents = await _db.ImportedDocuments
            .Where(x => transactions.Select(t => t.ImportedDocumentId).Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, cancellationToken);

        foreach (var transaction in transactions)
        {
            documents.TryGetValue(transaction.ImportedDocumentId ?? Guid.Empty, out var document);
            var result = await CategorizeAsync(
                transaction.OriginalDescription,
                transaction.NormalizedDescription,
                transaction.Kind,
                ResolveDocumentType(document?.DocumentType, transaction.AccountId, transaction.CreditCardId, context),
                document?.InstitutionId,
                transaction.AccountId,
                transaction.CreditCardId,
                context,
                cancellationToken);
            if (!transaction.ManualKind)
            {
                transaction.Kind = result.Kind;
            }
            transaction.CategoryId = result.CategoryId;
            transaction.CategoryConfidence = result.Confidence;
            transaction.CategorizationSource = result.Source;
            transaction.ReviewStatus = result.NeedsReview || transaction.Kind == TransactionKind.Other
                ? ReviewStatus.Pending
                : ReviewStatus.Confirmed;
            transaction.UpdatedAt = DateTimeOffset.UtcNow;
        }

        if (transactions.Count > 0)
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
    }

    public async Task AssignRecordAsync(ImportRecord record, Guid categoryId, CancellationToken cancellationToken)
    {
        record.CategoryId = categoryId;
        record.CategoryConfidence = 1m;
        record.CategorizationSource = CategorizationSource.Manual;
        record.NeedsCategoryReview = false;
        await Task.CompletedTask;
    }

    public async Task AssignTransactionAsync(
        Transaction transaction,
        Guid categoryId,
        bool createRule,
        CancellationToken cancellationToken)
    {
        transaction.CategoryId = categoryId;
        transaction.CategoryConfidence = 1m;
        transaction.CategorizationSource = CategorizationSource.Manual;
        transaction.ReviewStatus = transaction.Kind == TransactionKind.Other ? ReviewStatus.Pending : ReviewStatus.Confirmed;
        transaction.UpdatedAt = DateTimeOffset.UtcNow;

        var normalized = InstallmentParser.Stem(transaction.NormalizedDescription);
        if (!FamilyFinance.Core.Import.FinancialNatureRules.IsGenericLearningText(normalized))
        {
            var merchant = await _db.Merchants.FirstOrDefaultAsync(x => x.NormalizedName == normalized, cancellationToken);
            if (merchant is null)
            {
                _db.Merchants.Add(new Merchant
                {
                    Id = Guid.NewGuid(),
                    WorkspaceId = transaction.WorkspaceId,
                    Name = transaction.OriginalDescription,
                    NormalizedName = normalized,
                    CategoryId = categoryId,
                    Origin = MerchantOrigin.Manual,
                    CreatedAt = DateTimeOffset.UtcNow,
                    UpdatedAt = DateTimeOffset.UtcNow
                });
            }
            else
            {
                merchant.CategoryId = categoryId;
                merchant.Origin = MerchantOrigin.Manual;
                merchant.SourceRuleId = null;
                merchant.UpdatedAt = DateTimeOffset.UtcNow;
            }
        }

        if (createRule && !FinancialNatureRules.IsGenericLearningText(normalized))
        {
            _db.CategorizationRules.Add(new CategorizationRule
            {
                Id = Guid.NewGuid(),
                WorkspaceId = transaction.WorkspaceId,
                CategoryId = categoryId,
                Pattern = transaction.OriginalDescription,
                MatchType = RuleMatchType.Contains,
                Priority = 100,
                IsActive = true,
                AccountId = transaction.AccountId,
                CreditCardId = transaction.CreditCardId,
                CreatedAt = DateTimeOffset.UtcNow,
                UpdatedAt = DateTimeOffset.UtcNow
            });
        }
    }

    public async Task ApplyRuleRetroactivelyAsync(CategorizationRule rule, CancellationToken cancellationToken)
    {
        var closedMonths = await ClosedMonthsAsync(cancellationToken);
        var transactions = await _db.Transactions
            .Where(x => !x.IsReversed && x.CategorizationSource != CategorizationSource.Manual)
            .ToListAsync(cancellationToken);
        transactions = transactions.Where(x => !closedMonths.Contains(x.CompetenceMonth)).ToList();
        var spec = ToSpec(rule);
        foreach (var transaction in transactions)
        {
            var result = CategorizationEngine.Categorize(
                new CategorizationInput(
                    transaction.OriginalDescription,
                    transaction.NormalizedDescription,
                    transaction.Kind,
                    FinancialDocumentType.Unknown,
                    null,
                    transaction.AccountId,
                    transaction.CreditCardId),
                [spec],
                [],
                []);
            if (result.RuleId != rule.Id)
            {
                continue;
            }

            transaction.CategoryId = result.CategoryId;
            transaction.CategoryConfidence = result.Confidence;
            transaction.CategorizationSource = result.Source;
            if (!transaction.ManualKind)
            {
                transaction.Kind = result.Kind;
            }
            transaction.ReviewStatus = result.NeedsReview || transaction.Kind == TransactionKind.Other
                ? ReviewStatus.Pending
                : ReviewStatus.Confirmed;
            transaction.UpdatedAt = DateTimeOffset.UtcNow;
        }
    }

    private async Task ApplyAsync(
        ImportRecord record,
        ImportedDocument document,
        CategorizationContext context,
        CancellationToken cancellationToken)
    {
        var result = await CategorizeAsync(
            record.OriginalDescription,
            record.NormalizedDescription,
            record.Kind,
            ResolveDocumentType(document.DocumentType, record.AccountId ?? document.AccountId, record.CreditCardId ?? document.CreditCardId, context),
            document.InstitutionId,
            record.AccountId ?? document.AccountId,
            record.CreditCardId ?? document.CreditCardId,
            context,
            cancellationToken);
        record.Kind = document.DocumentType == FinancialDocumentType.InvestmentPosition ? TransactionKind.Investment : result.Kind;
        record.CategoryId = result.CategoryId;
        record.CategoryConfidence = result.Confidence;
        record.CategorizationSource = result.Source;
        record.NeedsCategoryReview = document.DocumentType != FinancialDocumentType.InvestmentPosition && result.NeedsReview;
    }

    private async Task<CategorizationResult> CategorizeAsync(
        string original,
        string normalized,
        TransactionKind kind,
        FinancialDocumentType documentType,
        Guid? institutionId,
        Guid? accountId,
        Guid? creditCardId,
        CategorizationContext context,
        CancellationToken cancellationToken)
    {
        var input = new CategorizationInput(original, normalized, kind, documentType, institutionId, accountId, creditCardId);
        var preliminary = CategorizationEngine.Categorize(input, context.Rules, context.Merchants, context.Learned);
        if (preliminary.CategoryId is not null)
        {
            return preliminary;
        }

        var external = await _provider.SuggestAsync(normalized, cancellationToken);
        return CategorizationEngine.Categorize(input, context.Rules, context.Merchants, context.Learned, external);
    }

    private async Task<CategorizationContext> LoadContextAsync(CancellationToken cancellationToken)
    {
        var accountKinds = await _db.Accounts.ToDictionaryAsync(x => x.Id, x => x.Kind, cancellationToken);
        var activeCategoryIds = await _db.Categories.Where(x => x.IsActive).Select(x => x.Id).ToListAsync(cancellationToken);
        var rules = await _db.CategorizationRules.Where(x => x.IsActive && activeCategoryIds.Contains(x.CategoryId)).ToListAsync(cancellationToken);
        var merchants = await _db.Merchants.Where(x => activeCategoryIds.Contains(x.CategoryId)).ToListAsync(cancellationToken);
        var learned = await _db.Transactions
            .Where(x => !x.IsReversed && x.CategoryId != null && x.CategorizationSource == CategorizationSource.Manual && activeCategoryIds.Contains(x.CategoryId.Value))
            .Select(x => new LearnedDescriptionSpec(x.NormalizedDescription, x.CategoryId!.Value))
            .ToListAsync(cancellationToken);
        learned = learned.Where(x => !FinancialNatureRules.IsGenericLearningText(InstallmentParser.Stem(x.NormalizedDescription))).ToList();

        return new CategorizationContext(
            rules.Select(ToSpec).ToList(),
            merchants.Select(x => new MerchantSpec(x.Id, x.NormalizedName, x.CategoryId, x.InstitutionId, x.AccountId, x.CreditCardId)).ToList(),
            learned,
            accountKinds);
    }

    private static CategorizationRuleSpec ToSpec(CategorizationRule rule)
        => new(
            rule.Id,
            rule.CategoryId,
            rule.Pattern,
            rule.MatchType,
            rule.Priority,
            rule.IsActive,
            rule.InstitutionId,
            rule.AccountId,
            rule.CreditCardId,
            rule.KindOverride);

    private async Task<HashSet<string>> ClosedMonthsAsync(CancellationToken cancellationToken)
        => (await _db.MonthlyCloses
            .Where(x => x.Status == MonthlyCloseStatus.Closed)
            .Select(x => x.CompetenceMonth)
            .ToListAsync(cancellationToken)).ToHashSet();

    private static FinancialDocumentType ResolveDocumentType(
        FinancialDocumentType? documentType,
        Guid? accountId,
        Guid? creditCardId,
        CategorizationContext context)
    {
        if (documentType is FinancialDocumentType.BankStatement
            or FinancialDocumentType.CreditCardInvoice
            or FinancialDocumentType.InvestmentMovements
            or FinancialDocumentType.InvestmentPosition)
        {
            return documentType.Value;
        }

        if (creditCardId is not null)
        {
            return FinancialDocumentType.CreditCardInvoice;
        }

        if (accountId is Guid id && context.AccountKinds.TryGetValue(id, out var kind) && kind == AccountKind.Investment)
        {
            return FinancialDocumentType.InvestmentMovements;
        }

        return accountId is not null ? FinancialDocumentType.BankStatement : documentType ?? FinancialDocumentType.Unknown;
    }

    private sealed record CategorizationContext(
        IReadOnlyList<CategorizationRuleSpec> Rules,
        IReadOnlyList<MerchantSpec> Merchants,
        IReadOnlyList<LearnedDescriptionSpec> Learned,
        IReadOnlyDictionary<Guid, AccountKind> AccountKinds);
}
