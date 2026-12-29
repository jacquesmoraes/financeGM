using FamilyFinance.Application.Abstractions;
using FamilyFinance.Application.Common;
using FamilyFinance.Application.Contracts;
using FamilyFinance.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace FamilyFinance.Application.Services;

public sealed class TransactionService
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly CategorizationService _categorization;
    private readonly IAuditService _audit;

    public TransactionService(
        IAppDbContext db,
        ICurrentUser currentUser,
        CategorizationService categorization,
        IAuditService audit)
    {
        _db = db;
        _currentUser = currentUser;
        _categorization = categorization;
        _audit = audit;
    }

    public async Task<IReadOnlyList<TransactionDto>> ListAsync(TransactionFilter filter, CancellationToken cancellationToken)
    {
        if (_currentUser.WorkspaceId is null)
        {
            throw new ForbiddenException("Workspace não selecionado.");
        }

        await CategoryCatalogSeeder.EnsureAsync(_db, _currentUser.WorkspaceId.Value, cancellationToken);
        await _categorization.ApplyToUncategorizedTransactionsAsync(cancellationToken);

        var query = _db.Transactions.Where(x => !x.IsReversed);
        if (filter.From is DateOnly from)
        {
            query = query.Where(x => x.TransactionDate >= from);
        }

        if (filter.To is DateOnly to)
        {
            query = query.Where(x => x.TransactionDate <= to);
        }

        if (filter.AccountId is Guid accountId)
        {
            query = query.Where(x => x.AccountId == accountId);
        }

        if (filter.CreditCardId is Guid cardId)
        {
            query = query.Where(x => x.CreditCardId == cardId);
        }

        if (filter.Kind is not null)
        {
            query = query.Where(x => x.Kind == filter.Kind);
        }

        if (filter.PendingOnly == true)
        {
            query = query.Where(x => x.ReviewStatus == ReviewStatus.Pending);
        }

        var transactions = await query
            .OrderByDescending(x => x.TransactionDate)
            .ThenBy(x => x.OriginalDescription)
            .ToListAsync(cancellationToken);

        var accountIds = transactions.Where(x => x.AccountId.HasValue).Select(x => x.AccountId!.Value).Distinct().ToList();
        var cardIds = transactions.Where(x => x.CreditCardId.HasValue).Select(x => x.CreditCardId!.Value).Distinct().ToList();
        var categoryIds = transactions.Where(x => x.CategoryId.HasValue).Select(x => x.CategoryId!.Value).Distinct().ToList();
        var documentIds = transactions.Where(x => x.ImportedDocumentId.HasValue).Select(x => x.ImportedDocumentId!.Value).Distinct().ToList();
        var accounts = await _db.Accounts.Where(x => accountIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Name, cancellationToken);
        var cards = await _db.CreditCards.Where(x => cardIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Name, cancellationToken);
        var categories = await _db.Categories.Where(x => categoryIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Name, cancellationToken);
        var documents = await _db.ImportedDocuments.Where(x => documentIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.OriginalFileName, cancellationToken);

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
            item.ImportedDocumentId is Guid documentId && documents.TryGetValue(documentId, out var fileName) ? fileName : null)).ToList();
    }

    public async Task<TransactionDto> AssignCategoryAsync(Guid id, AssignCategoryRequest request, CancellationToken cancellationToken)
    {
        if (_currentUser.WorkspaceId is null)
        {
            throw new ForbiddenException("Workspace não selecionado.");
        }

        var transaction = await _db.Transactions.FirstOrDefaultAsync(x => x.Id == id && !x.IsReversed, cancellationToken)
            ?? throw new NotFoundException("Lançamento não encontrado.");
        if (!await _db.Categories.AnyAsync(x => x.Id == request.CategoryId, cancellationToken))
        {
            throw new NotFoundException("Categoria não encontrada.");
        }

        await _categorization.AssignTransactionAsync(transaction, request.CategoryId, request.CreateRule, cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);
        await _audit.WriteAsync("transaction.categorized", nameof(FamilyFinance.Core.Entities.Transaction), transaction.Id, cancellationToken);
        return (await ListAsync(new TransactionFilter(null, null, null, null, null), cancellationToken))
            .First(x => x.Id == id);
    }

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
