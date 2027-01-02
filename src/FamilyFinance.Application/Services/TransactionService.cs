using FamilyFinance.Application.Abstractions;
using FamilyFinance.Application.Common;
using FamilyFinance.Application.Contracts;
using FamilyFinance.Core.Cards;
using FamilyFinance.Core.Categorization;
using FamilyFinance.Core.Entities;
using FamilyFinance.Core.Enums;
using FamilyFinance.Core.Import;
using FamilyFinance.Core.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FamilyFinance.Application.Services;

public sealed class TransactionService
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly CategorizationService _categorization;
    private readonly ExpenseLabelService _labels;
    private readonly IAuditService _audit;

    public TransactionService(
        IAppDbContext db,
        ICurrentUser currentUser,
        CategorizationService categorization,
        ExpenseLabelService labels,
        IAuditService audit)
    {
        _db = db;
        _currentUser = currentUser;
        _categorization = categorization;
        _labels = labels;
        _audit = audit;
    }

    public async Task<IReadOnlyList<TransactionDto>> ListAsync(TransactionFilter filter, CancellationToken cancellationToken)
    {
        if (_currentUser.WorkspaceId is null)
        {
            throw new ForbiddenException("Workspace não selecionado.");
        }

        await _categorization.ResolveStoredKindsAsync(cancellationToken);
        var accountsForFilter = await _db.Accounts.ToListAsync(cancellationToken);
        var cardsForFilter = await _db.CreditCards.ToListAsync(cancellationToken);
        var categoriesForFilter = await _db.Categories.ToListAsync(cancellationToken);
        var query = TransactionQuery.Apply(_db.Transactions, filter, accountsForFilter, cardsForFilter, categoriesForFilter);

        var transactions = await query
            .OrderByDescending(x => x.TransactionDate)
            .ThenBy(x => x.OriginalDescription)
            .ToListAsync(cancellationToken);
        transactions = await FilterContributionCashFlowAsync(transactions, filter, accountsForFilter, cancellationToken);

        var accountIds = transactions.Where(x => x.AccountId.HasValue).Select(x => x.AccountId!.Value).Distinct().ToList();
        var cardIds = transactions.Where(x => x.CreditCardId.HasValue).Select(x => x.CreditCardId!.Value).Distinct().ToList();
        var categoryIds = transactions.Where(x => x.CategoryId.HasValue).Select(x => x.CategoryId!.Value).Distinct().ToList();
        var documentIds = transactions.Where(x => x.ImportedDocumentId.HasValue).Select(x => x.ImportedDocumentId!.Value).Distinct().ToList();
        var accounts = await _db.Accounts.Where(x => accountIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Name, cancellationToken);
        var cards = await _db.CreditCards.Where(x => cardIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Name, cancellationToken);
        var categories = await _db.Categories.Where(x => categoryIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Name, cancellationToken);
        var documents = await _db.ImportedDocuments.Where(x => documentIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.OriginalFileName, cancellationToken);
        var labelsByTransaction = await _labels.MapByTransactionIdsAsync(
            transactions.Select(x => x.Id).ToList(),
            cancellationToken);

        return transactions.Select(item => new TransactionDto(
            item.Id,
            item.AccountId,
            item.AccountId is Guid id && accounts.TryGetValue(id, out var accountName) ? accountName : null,
            item.CreditCardId,
            item.CreditCardId is Guid card && cards.TryGetValue(card, out var cardName) ? cardName : null,
            item.TransactionDate,
            item.CompetenceMonth,
            item.OriginalDescription,
            item.Amount,
            item.Currency,
            item.Kind,
            item.Direction,
            item.ReviewStatus,
            item.ImportBatchId,
            item.CategoryId,
            item.CategoryId is Guid categoryId && categories.TryGetValue(categoryId, out var categoryName) ? categoryName : null,
            item.CategorizationSource,
            item.CategoryConfidence,
            item.ImportedDocumentId,
            item.ImportedDocumentId is Guid documentId && documents.TryGetValue(documentId, out var fileName) ? fileName : null,
            item.OriginalKind == default ? item.Kind : item.OriginalKind,
            item.IsManual,
            item.UserNote,
            item.AwaitingStatement,
            ExpenseLabelService.LabelsFor(labelsByTransaction, item.Id))).ToList();
    }

    public async Task<TransactionDto> CreateManualExpenseAsync(CreateManualExpenseRequest request, CancellationToken cancellationToken)
    {
        if (_currentUser.WorkspaceId is null)
        {
            throw new ForbiddenException("Workspace não selecionado.");
        }

        var errors = new Dictionary<string, string[]>();
        if (request.AccountId is null == request.CreditCardId is null)
        {
            errors["accountId"] = ["Informe a conta ou o cartão da despesa."];
        }

        if (request.Amount <= 0)
        {
            errors["amount"] = ["Informe um valor maior que zero."];
        }

        var description = request.Description?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(description))
        {
            errors["description"] = ["Informe a descrição da despesa."];
        }
        else if (description.Length > 500)
        {
            errors["description"] = ["A descrição pode ter no máximo 500 caracteres."];
        }

        if (errors.Count > 0)
        {
            throw new ValidationAppException(errors);
        }

        FinancialAccount? account = null;
        CreditCard? card = null;
        if (request.AccountId is Guid accountId)
        {
            account = await _db.Accounts.FirstOrDefaultAsync(x => x.Id == accountId && x.IsActive, cancellationToken)
                ?? throw new NotFoundException("Conta não encontrada.");
        }
        else
        {
            card = await _db.CreditCards.FirstOrDefaultAsync(x => x.Id == request.CreditCardId && x.IsActive, cancellationToken)
                ?? throw new NotFoundException("Cartão não encontrado.");
        }

        if (request.CategoryId is Guid categoryId)
        {
            var category = await _db.Categories.FirstOrDefaultAsync(x => x.Id == categoryId, cancellationToken)
                ?? throw new NotFoundException("Categoria não encontrada.");
            if (!category.IsActive)
            {
                throw new ConflictException("Não é possível usar uma categoria inativa.");
            }
        }

        var competence = card is null
            ? CompetenceMonth.From(request.TransactionDate).ToString()
            : InvoiceCompetence.ForPurchase(request.TransactionDate, card.ClosingDay).ToString();
        await EnsureMonthOpenAsync(competence, "Não é possível lançar uma despesa em mês fechado.", cancellationToken);

        var now = DateTimeOffset.UtcNow;
        var normalized = DescriptionNormalizer.Normalize(description);
        var transaction = new Transaction
        {
            Id = Guid.NewGuid(),
            WorkspaceId = _currentUser.WorkspaceId.Value,
            AccountId = account?.Id,
            CreditCardId = card?.Id,
            HolderUserId = card?.HolderUserId ?? account?.OwnerUserId,
            TransactionDate = request.TransactionDate,
            CompetenceMonth = competence,
            OriginalDescription = description,
            NormalizedDescription = normalized,
            Amount = decimal.Round(request.Amount, 2, MidpointRounding.AwayFromZero),
            Currency = "BRL",
            Kind = TransactionKind.Expense,
            OriginalKind = TransactionKind.Expense,
            ManualKind = true,
            Direction = CashDirection.Outflow,
            ReviewStatus = request.CategoryId is null ? ReviewStatus.Pending : ReviewStatus.Confirmed,
            CategoryId = request.CategoryId,
            CategorizationSource = request.CategoryId is null ? CategorizationSource.None : CategorizationSource.Manual,
            CategoryConfidence = request.CategoryId is null ? null : 1m,
            IsManual = true,
            UserNote = description,
            AwaitingStatement = true,
            CreatedAt = now,
            UpdatedAt = now
        };
        transaction.Fingerprint = ManualFingerprint(transaction);
        _db.Transactions.Add(transaction);
        await _db.SaveChangesAsync(cancellationToken);
        await _audit.WriteAsync("transaction.manual-created", nameof(Transaction), transaction.Id, cancellationToken);
        return (await ListAsync(new TransactionFilter(null, null, null, null, null), cancellationToken))
            .First(x => x.Id == transaction.Id);
    }

    public async Task DeleteManualExpenseAsync(Guid id, CancellationToken cancellationToken)
    {
        if (_currentUser.WorkspaceId is null)
        {
            throw new ForbiddenException("Workspace não selecionado.");
        }

        var transaction = await _db.Transactions.FirstOrDefaultAsync(x => x.Id == id && !x.IsReversed, cancellationToken)
            ?? throw new NotFoundException("Lançamento não encontrado.");
        if (!transaction.IsManual || !transaction.AwaitingStatement)
        {
            throw new ConflictException("Só é possível desfazer uma despesa manual que ainda aguarda extrato.");
        }

        await EnsureMonthOpenAsync(transaction.CompetenceMonth, "Não é possível excluir um lançamento em mês fechado.", cancellationToken);
        await _labels.ClearForTransactionsAsync([transaction.Id], cancellationToken);
        transaction.IsReversed = true;
        transaction.ReversedAt = DateTimeOffset.UtcNow;
        transaction.UpdatedAt = transaction.ReversedAt.Value;
        await _db.SaveChangesAsync(cancellationToken);
        await _audit.WriteAsync("transaction.manual-deleted", nameof(Transaction), transaction.Id, cancellationToken);
    }

    public static string ManualFingerprint(Transaction transaction) =>
        TransactionFingerprint.Create(
            transaction.WorkspaceId,
            transaction.AccountId,
            transaction.CreditCardId,
            transaction.TransactionDate,
            transaction.Amount,
            transaction.NormalizedDescription,
            $"manual:{transaction.Id:N}",
            transaction.Currency,
            transaction.Direction.ToString(),
            transaction.CompetenceMonth);

    private async Task EnsureMonthOpenAsync(string competenceMonth, string message, CancellationToken cancellationToken)
    {
        var closed = await _db.MonthlyCloses.AnyAsync(
            x => x.CompetenceMonth == competenceMonth && x.Status == MonthlyCloseStatus.Closed,
            cancellationToken);
        if (closed)
        {
            throw new ConflictException(message);
        }
    }

    public async Task<TransactionDto> AssignCategoryAsync(Guid id, AssignCategoryRequest request, CancellationToken cancellationToken)
    {
        if (_currentUser.WorkspaceId is null)
        {
            throw new ForbiddenException("Workspace não selecionado.");
        }

        var transaction = await _db.Transactions.FirstOrDefaultAsync(x => x.Id == id && !x.IsReversed, cancellationToken)
            ?? throw new NotFoundException("Lançamento não encontrado.");
        var category = await _db.Categories.FirstOrDefaultAsync(x => x.Id == request.CategoryId, cancellationToken)
            ?? throw new NotFoundException("Categoria não encontrada.");
        if (!category.IsActive)
        {
            throw new ConflictException("Não é possível usar uma categoria inativa.");
        }

        var closed = await _db.MonthlyCloses.AnyAsync(
            x => x.CompetenceMonth == transaction.CompetenceMonth && x.Status == MonthlyCloseStatus.Closed,
            cancellationToken);
        if (closed)
        {
            throw new ConflictException("Não é possível alterar um lançamento em mês fechado.");
        }

        var previousCategoryId = transaction.CategoryId;
        await _categorization.AssignTransactionAsync(
            transaction,
            request.CategoryId,
            request.CreateRule || request.ApplyToSimilar,
            cancellationToken);
        if (request.ApplyToSimilar)
        {
            await _categorization.ApplyCategoryToSimilarAsync(
                transaction,
                previousCategoryId,
                request.CategoryId,
                cancellationToken);
        }

        await _db.SaveChangesAsync(cancellationToken);
        await _categorization.ApplyToUncategorizedTransactionsAsync(cancellationToken);
        await _audit.WriteAsync("transaction.categorized", nameof(FamilyFinance.Core.Entities.Transaction), transaction.Id, cancellationToken);
        return (await ListAsync(new TransactionFilter(null, null, null, null, null), cancellationToken))
            .First(x => x.Id == id);
    }

    public async Task<SimilarTransactionsDto> CountSimilarAsync(Guid id, CancellationToken cancellationToken)
    {
        if (_currentUser.WorkspaceId is null)
        {
            throw new ForbiddenException("Workspace não selecionado.");
        }

        var transaction = await _db.Transactions.FirstOrDefaultAsync(x => x.Id == id && !x.IsReversed, cancellationToken)
            ?? throw new NotFoundException("Lançamento não encontrado.");
        return await _categorization.CountSimilarTransactionsAsync(transaction, cancellationToken);
    }

    public async Task<TransactionDto> AssignKindAsync(Guid id, AssignKindRequest request, CancellationToken cancellationToken)
    {
        if (_currentUser.WorkspaceId is null)
        {
            throw new ForbiddenException("Workspace não selecionado.");
        }

        var transaction = await _db.Transactions.FirstOrDefaultAsync(x => x.Id == id && !x.IsReversed, cancellationToken)
            ?? throw new NotFoundException("Lançamento não encontrado.");
        var closed = await _db.MonthlyCloses.AnyAsync(
            x => x.CompetenceMonth == transaction.CompetenceMonth && x.Status == MonthlyCloseStatus.Closed,
            cancellationToken);
        if (closed)
        {
            throw new ConflictException("Não é possível alterar a natureza de um lançamento em mês fechado.");
        }

        if (transaction.OriginalKind == default)
        {
            transaction.OriginalKind = transaction.Kind;
        }

        transaction.Kind = request.Kind;
        transaction.ManualKind = true;
        if (request.Kind == TransactionKind.Other)
        {
            transaction.ReviewStatus = ReviewStatus.Pending;
        }
        else if (transaction.CategoryId is not null || !CategorizationEngine.RequiresCategory(request.Kind))
        {
            transaction.ReviewStatus = ReviewStatus.Confirmed;
        }
        else
        {
            transaction.ReviewStatus = ReviewStatus.Pending;
        }

        transaction.UpdatedAt = DateTimeOffset.UtcNow;
        await _categorization.ApplyKindToMatchingRulesAsync(transaction, cancellationToken);
        await _categorization.SyncLinkedImportRecordsAsync([transaction], cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);
        await _categorization.ResolveStoredKindsAsync(cancellationToken);
        await _audit.WriteAsync("transaction.kind-assigned", nameof(FamilyFinance.Core.Entities.Transaction), transaction.Id, cancellationToken);
        return (await ListAsync(new TransactionFilter(null, null, null, null, null), cancellationToken))
            .First(x => x.Id == id);
    }

    private async Task<List<FamilyFinance.Core.Entities.Transaction>> FilterContributionCashFlowAsync(
        List<FamilyFinance.Core.Entities.Transaction> transactions,
        TransactionFilter filter,
        IReadOnlyList<FamilyFinance.Core.Entities.FinancialAccount> accounts,
        CancellationToken cancellationToken)
    {
        var cashFlow = filter.CashFlow;
        if (!IsContributionCashFlow(cashFlow) || transactions.Count == 0)
        {
            return transactions;
        }

        var ids = transactions.Select(x => x.Id).ToHashSet();
        var links = await _db.TransactionReconciliations
            .Where(x => x.Status == FamilyFinance.Core.Enums.ReconciliationStatus.Confirmed
                && x.Kind == FamilyFinance.Core.Enums.ReconciliationKind.InternalTransfer)
            .Where(x => ids.Contains(x.LeftTransactionId) || ids.Contains(x.RightTransactionId))
            .ToListAsync(cancellationToken);
        var relatedIds = links
            .SelectMany(x => new[] { x.LeftTransactionId, x.RightTransactionId })
            .Where(id => !ids.Contains(id))
            .Distinct()
            .ToList();
        var related = relatedIds.Count == 0
            ? []
            : await _db.Transactions.Where(x => relatedIds.Contains(x.Id)).ToListAsync(cancellationToken);
        var accountMap = accounts.ToDictionary(x => x.Id);
        var result = FamilyFinance.Core.Reporting.ExternalContributionCalculator.Calculate(
            transactions.Concat(related).Select(x => ContributionReviewService.ToMovement(x, accountMap)).ToList(),
            links.Select(x => new FamilyFinance.Core.Reporting.ContributionLink(
                x.LeftTransactionId,
                x.RightTransactionId,
                x.Kind,
                x.Status,
                x.Amount)).ToList(),
            filter.From,
            filter.To);

        var selected = cashFlow switch
        {
            "GrossContribution" => result.GrossIds,
            "ExternalRedemption" => result.RedemptionIds,
            _ => result.GrossIds.Concat(result.RedemptionIds).ToHashSet()
        };
        return transactions.Where(x => selected.Contains(x.Id)).ToList();
    }

    private static bool IsContributionCashFlow(string? cashFlow) =>
        string.Equals(cashFlow, "Contribution", StringComparison.OrdinalIgnoreCase)
        || string.Equals(cashFlow, "GrossContribution", StringComparison.OrdinalIgnoreCase)
        || string.Equals(cashFlow, "ExternalRedemption", StringComparison.OrdinalIgnoreCase);

    public async Task<TransactionTraceDto> TraceAsync(Guid id, CancellationToken cancellationToken)
    {
        if (_currentUser.WorkspaceId is null)
        {
            throw new ForbiddenException("Workspace não selecionado.");
        }

        var transaction = await _db.Transactions.FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
            ?? throw new NotFoundException("Lançamento não encontrado.");
        var document = transaction.ImportedDocumentId is Guid documentId
            ? await _db.ImportedDocuments.FirstOrDefaultAsync(x => x.Id == documentId, cancellationToken)
            : null;
        var category = transaction.CategoryId is Guid categoryId
            ? await _db.Categories.FirstOrDefaultAsync(x => x.Id == categoryId, cancellationToken)
            : null;

        return new TransactionTraceDto(
            transaction.Id,
            transaction.ImportBatchId,
            transaction.ImportedDocumentId,
            transaction.ImportRecordId,
            document?.OriginalFileName,
            document?.ParserId,
            transaction.CategoryId,
            category?.Name,
            transaction.CategorizationSource,
            transaction.CategoryConfidence);
    }
}
