using FamilyFinance.Application.Abstractions;
using FamilyFinance.Application.Common;
using FamilyFinance.Application.Contracts;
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

    public async Task ApplyKindToMatchingRulesAsync(Transaction transaction, CancellationToken cancellationToken)
    {
        var kind = ResolvedKind(transaction.Kind);
        if (kind is null)
        {
            return;
        }

        var learningKey = DescriptionNormalizer.StableKey(InstallmentParser.Stem(transaction.NormalizedDescription));
        if (!DescriptionNormalizer.IsUsableLearningKey(learningKey))
        {
            return;
        }

        var rules = await _db.CategorizationRules.Where(x => x.IsActive && x.KindOverride == null).ToListAsync(cancellationToken);
        foreach (var rule in rules)
        {
            if (!RuleMatches(rule, transaction))
            {
                continue;
            }

            rule.KindOverride = kind;
            rule.UpdatedAt = DateTimeOffset.UtcNow;
        }
    }

    public Task InferMissingKindOverridesForListingAsync(CancellationToken cancellationToken)
        => ResolveStoredKindsAsync(cancellationToken);

    public async Task ResolveStoredKindsAsync(CancellationToken cancellationToken)
    {
        await InferMissingKindOverridesAsync(cancellationToken);
        await ApplyStoredKindOverridesAsync(cancellationToken);
        await RepairInvoiceCreditKindsAsync(cancellationToken);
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
            await SyncLinkedImportRecordsAsync(transactions, cancellationToken);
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
        await SyncLinkedImportRecordsAsync([transaction], cancellationToken);

        var learningKey = DescriptionNormalizer.StableKey(InstallmentParser.Stem(transaction.NormalizedDescription));
        if (DescriptionNormalizer.IsUsableLearningKey(learningKey))
        {
            var merchants = await _db.Merchants.ToListAsync(cancellationToken);
            var (merchant, duplicates) = MerchantLearning.Resolve(merchants, learningKey);
            foreach (var duplicate in duplicates)
            {
                _db.Merchants.Remove(duplicate);
            }

            if (merchant is null)
            {
                _db.Merchants.Add(new Merchant
                {
                    Id = Guid.NewGuid(),
                    WorkspaceId = transaction.WorkspaceId,
                    Name = learningKey,
                    NormalizedName = learningKey,
                    CategoryId = categoryId,
                    Origin = MerchantOrigin.Manual,
                    CreatedAt = DateTimeOffset.UtcNow,
                    UpdatedAt = DateTimeOffset.UtcNow
                });
            }
            else
            {
                merchant.Name = learningKey;
                merchant.NormalizedName = learningKey;
                merchant.CategoryId = categoryId;
                merchant.Origin = MerchantOrigin.Manual;
                merchant.SourceRuleId = null;
                merchant.UpdatedAt = DateTimeOffset.UtcNow;
            }
        }

        if (createRule && DescriptionNormalizer.IsUsableLearningKey(learningKey))
        {
            var rules = await _db.CategorizationRules.ToListAsync(cancellationToken);
            var existing = rules.FirstOrDefault(rule =>
                rule.IsActive
                && rule.CategoryId == categoryId
                && rule.AccountId == transaction.AccountId
                && rule.CreditCardId == transaction.CreditCardId
                && DescriptionNormalizer.StableKey(rule.Pattern) == learningKey);
            if (existing is null)
            {
                _db.CategorizationRules.Add(new CategorizationRule
                {
                    Id = Guid.NewGuid(),
                    WorkspaceId = transaction.WorkspaceId,
                    CategoryId = categoryId,
                    Pattern = learningKey,
                    MatchType = RuleMatchType.Contains,
                    Priority = 100,
                    IsActive = true,
                    AccountId = transaction.AccountId,
                    CreditCardId = transaction.CreditCardId,
                    KindOverride = ResolvedKind(transaction.Kind),
                    CreatedAt = DateTimeOffset.UtcNow,
                    UpdatedAt = DateTimeOffset.UtcNow
                });
            }
            else if (existing.KindOverride is null)
            {
                existing.KindOverride = ResolvedKind(transaction.Kind);
                existing.UpdatedAt = DateTimeOffset.UtcNow;
            }
        }
    }

    public async Task<SimilarTransactionsDto> CountSimilarTransactionsAsync(
        Transaction transaction,
        CancellationToken cancellationToken)
    {
        var matches = await FindSimilarTransactionsAsync(transaction, transaction.CategoryId, cancellationToken);
        var closedMonths = await ClosedMonthsAsync(cancellationToken);
        return new SimilarTransactionsDto(
            matches.Count(item => !closedMonths.Contains(item.CompetenceMonth)),
            matches.Count(item => closedMonths.Contains(item.CompetenceMonth)));
    }

    public async Task<int> CountSimilarByDescriptionAsync(Transaction transaction, CancellationToken cancellationToken)
        => (await FindSimilarByDescriptionAsync(transaction, cancellationToken)).Count;

    public async Task<List<Transaction>> FindSimilarByDescriptionAsync(
        Transaction transaction,
        CancellationToken cancellationToken)
    {
        var learningKey = LearningKey(transaction);
        if (!DescriptionNormalizer.IsUsableLearningKey(learningKey))
        {
            return [];
        }

        var candidates = await _db.Transactions
            .Where(x => !x.IsReversed && x.Id != transaction.Id)
            .ToListAsync(cancellationToken);
        return candidates.Where(item => LearningKey(item) == learningKey).ToList();
    }

    public async Task ApplyCategoryToSimilarAsync(
        Transaction transaction,
        Guid? previousCategoryId,
        Guid categoryId,
        CancellationToken cancellationToken)
    {
        var closedMonths = await ClosedMonthsAsync(cancellationToken);
        var matches = (await FindSimilarTransactionsAsync(transaction, previousCategoryId, cancellationToken))
            .Where(item => !closedMonths.Contains(item.CompetenceMonth))
            .ToList();
        foreach (var match in matches)
        {
            match.CategoryId = categoryId;
            match.CategoryConfidence = 1m;
            match.CategorizationSource = CategorizationSource.Manual;
            match.ReviewStatus = match.Kind == TransactionKind.Other ? ReviewStatus.Pending : ReviewStatus.Confirmed;
            match.UpdatedAt = DateTimeOffset.UtcNow;
        }

        if (matches.Count > 0)
        {
            await SyncLinkedImportRecordsAsync(matches, cancellationToken);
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
            await SyncLinkedImportRecordsAsync([transaction], cancellationToken);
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
        await ResolveStoredKindsAsync(cancellationToken);
        var rules = await _db.CategorizationRules.Where(x => x.IsActive && activeCategoryIds.Contains(x.CategoryId)).ToListAsync(cancellationToken);
        var merchants = await _db.Merchants.Where(x => activeCategoryIds.Contains(x.CategoryId)).ToListAsync(cancellationToken);
        var learned = await _db.Transactions
            .Where(x => !x.IsReversed && x.CategoryId != null && x.CategorizationSource == CategorizationSource.Manual && activeCategoryIds.Contains(x.CategoryId.Value))
            .Select(x => new LearnedDescriptionSpec(x.NormalizedDescription, x.CategoryId!.Value))
            .ToListAsync(cancellationToken);
        learned = learned.Where(x => DescriptionNormalizer.IsUsableLearningKey(x.NormalizedDescription)).ToList();

        return new CategorizationContext(
            rules.Select(ToSpec).ToList(),
            merchants.Select(x => new MerchantSpec(x.Id, x.NormalizedName, x.CategoryId, x.InstitutionId, x.AccountId, x.CreditCardId)).ToList(),
            learned,
            accountKinds);
    }

    private async Task InferMissingKindOverridesAsync(CancellationToken cancellationToken)
    {
        var rules = await _db.CategorizationRules.Where(x => x.IsActive && x.KindOverride == null).ToListAsync(cancellationToken);
        if (rules.Count == 0)
        {
            return;
        }

        var transactions = await _db.Transactions.Where(x => !x.IsReversed && x.Kind != TransactionKind.Other).ToListAsync(cancellationToken);
        var changed = false;
        foreach (var rule in rules)
        {
            var spec = ToSpec(rule);
            var kinds = transactions
                .Where(transaction =>
                    CategorizationEngine.Categorize(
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
                        []).RuleId == rule.Id)
                .Select(transaction => transaction.Kind)
                .Distinct()
                .ToList();
            if (kinds.Count != 1)
            {
                continue;
            }

            rule.KindOverride = kinds[0];
            rule.UpdatedAt = DateTimeOffset.UtcNow;
            changed = true;
        }

        if (changed)
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
    }

    private async Task RepairInvoiceCreditKindsAsync(CancellationToken cancellationToken)
    {
        var closedMonths = await ClosedMonthsAsync(cancellationToken);
        var transactions = await _db.Transactions
            .Where(x => !x.IsReversed && !x.ManualKind && x.CreditCardId != null && x.Kind == TransactionKind.Other)
            .ToListAsync(cancellationToken);
        var changed = false;
        foreach (var transaction in transactions)
        {
            if (closedMonths.Contains(transaction.CompetenceMonth))
            {
                continue;
            }

            var text = InstallmentParser.Stem(string.IsNullOrWhiteSpace(transaction.NormalizedDescription)
                ? transaction.OriginalDescription
                : transaction.NormalizedDescription);
            if (transaction.OriginalKind != TransactionKind.InvoicePayment
                || !FinancialNatureRules.LooksLikeInvoiceCreditPayment(text))
            {
                continue;
            }

            transaction.Kind = TransactionKind.InvoicePayment;
            transaction.ReviewStatus = CategorizationEngine.EffectiveNeedsCategoryReview(
                transaction.Kind,
                transaction.CategoryId,
                false)
                ? ReviewStatus.Pending
                : ReviewStatus.Confirmed;
            transaction.UpdatedAt = DateTimeOffset.UtcNow;
            await SyncLinkedImportRecordsAsync([transaction], cancellationToken);
            changed = true;
        }

        if (changed)
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
    }

    private async Task ApplyStoredKindOverridesAsync(CancellationToken cancellationToken)
    {
        var rules = await _db.CategorizationRules.Where(x => x.IsActive && x.KindOverride != null).ToListAsync(cancellationToken);
        if (rules.Count == 0)
        {
            return;
        }

        var closedMonths = await ClosedMonthsAsync(cancellationToken);
        var transactions = await _db.Transactions.Where(x => !x.IsReversed && !x.ManualKind).ToListAsync(cancellationToken);
        var changed = false;
        foreach (var transaction in transactions)
        {
            if (closedMonths.Contains(transaction.CompetenceMonth))
            {
                continue;
            }

            var match = rules
                .Where(rule => RuleMatches(rule, transaction))
                .OrderByDescending(rule => rule.Priority)
                .ThenBy(rule => rule.Pattern)
                .FirstOrDefault();
            if (match?.KindOverride is not TransactionKind kind || transaction.Kind == kind)
            {
                continue;
            }

            transaction.Kind = kind;
            transaction.ReviewStatus = CategorizationEngine.EffectiveNeedsCategoryReview(kind, transaction.CategoryId, false)
                ? ReviewStatus.Pending
                : ReviewStatus.Confirmed;
            transaction.UpdatedAt = DateTimeOffset.UtcNow;
            await SyncLinkedImportRecordsAsync([transaction], cancellationToken);
            changed = true;
        }

        if (changed)
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
    }

    public async Task SyncLinkedImportRecordsAsync(
        IEnumerable<Transaction> transactions,
        CancellationToken cancellationToken)
    {
        var linked = transactions.Where(x => x.ImportRecordId is not null).ToList();
        if (linked.Count == 0)
        {
            return;
        }

        var ids = linked.Select(x => x.ImportRecordId!.Value).Distinct().ToList();
        var records = await _db.ImportRecords
            .Where(x => ids.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, cancellationToken);
        foreach (var transaction in linked)
        {
            if (!records.TryGetValue(transaction.ImportRecordId!.Value, out var record))
            {
                continue;
            }

            record.Kind = transaction.Kind;
            record.CategoryId = transaction.CategoryId;
            record.CategoryConfidence = transaction.CategoryConfidence;
            record.CategorizationSource = transaction.CategorizationSource;
            record.NeedsCategoryReview = CategorizationEngine.EffectiveNeedsCategoryReview(
                transaction.Kind,
                transaction.CategoryId,
                transaction.ReviewStatus == ReviewStatus.Pending);
        }
    }

    private static bool RuleMatches(CategorizationRule rule, Transaction transaction)
        => CategorizationEngine.Categorize(
            new CategorizationInput(
                transaction.OriginalDescription,
                transaction.NormalizedDescription,
                transaction.Kind,
                FinancialDocumentType.Unknown,
                null,
                transaction.AccountId,
                transaction.CreditCardId),
            [ToSpec(rule)],
            [],
            []).RuleId == rule.Id;

    private static TransactionKind? ResolvedKind(TransactionKind kind)
        => kind == TransactionKind.Other ? null : kind;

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

    private async Task<List<Transaction>> FindSimilarTransactionsAsync(
        Transaction transaction,
        Guid? previousCategoryId,
        CancellationToken cancellationToken)
    {
        var learningKey = LearningKey(transaction);
        if (!DescriptionNormalizer.IsUsableLearningKey(learningKey))
        {
            return [];
        }

        var candidates = await _db.Transactions
            .Where(x => !x.IsReversed && x.Id != transaction.Id)
            .ToListAsync(cancellationToken);
        return candidates
            .Where(item => LearningKey(item) == learningKey)
            .Where(item => item.CategoryId == previousCategoryId || item.CategoryId is null)
            .ToList();
    }

    private static string LearningKey(Transaction transaction)
        => DescriptionNormalizer.StableKey(InstallmentParser.Stem(transaction.NormalizedDescription));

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
