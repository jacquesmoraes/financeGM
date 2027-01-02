using FamilyFinance.Application.Abstractions;
using FamilyFinance.Application.Common;
using FamilyFinance.Application.Contracts;
using FamilyFinance.Core.Entities;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace FamilyFinance.Application.Services;

public sealed class ExpenseLabelService
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IAuditService _audit;
    private readonly CategorizationService _categorization;
    private readonly IValidator<UpsertExpenseLabelRequest> _validator;

    public ExpenseLabelService(
        IAppDbContext db,
        ICurrentUser currentUser,
        IAuditService audit,
        CategorizationService categorization,
        IValidator<UpsertExpenseLabelRequest> validator)
    {
        _db = db;
        _currentUser = currentUser;
        _audit = audit;
        _categorization = categorization;
        _validator = validator;
    }

    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<ExpenseLabelDto>>> MapByTransactionIdsAsync(
        IReadOnlyCollection<Guid> transactionIds,
        CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        if (transactionIds.Count == 0)
        {
            return new Dictionary<Guid, IReadOnlyList<ExpenseLabelDto>>();
        }

        var ids = transactionIds.Distinct().ToList();
        var labelLinks = await _db.TransactionExpenseLabels
            .Where(x => ids.Contains(x.TransactionId))
            .ToListAsync(cancellationToken);
        var labelIds = labelLinks.Select(x => x.ExpenseLabelId).Distinct().ToList();
        var labels = await _db.ExpenseLabels.Where(x => labelIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, cancellationToken);
        return labelLinks
            .GroupBy(x => x.TransactionId)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<ExpenseLabelDto>)group
                    .Where(link => labels.ContainsKey(link.ExpenseLabelId))
                    .Select(link => labels[link.ExpenseLabelId])
                    .OrderBy(label => label.Name, StringComparer.Create(new System.Globalization.CultureInfo("pt-BR"), ignoreCase: true))
                    .Select(label => new ExpenseLabelDto(label.Id, label.Name, label.Description))
                    .ToList());
    }

    public async Task ClearForTransactionsAsync(IReadOnlyCollection<Guid> transactionIds, CancellationToken cancellationToken)
    {
        if (transactionIds.Count == 0)
        {
            return;
        }

        var links = await _db.TransactionExpenseLabels
            .Where(x => transactionIds.Contains(x.TransactionId))
            .ToListAsync(cancellationToken);
        _db.TransactionExpenseLabels.RemoveRange(links);
    }

    public static IReadOnlyList<ExpenseLabelDto> LabelsFor(
        IReadOnlyDictionary<Guid, IReadOnlyList<ExpenseLabelDto>> labelsByTransaction,
        Guid transactionId)
        => labelsByTransaction.TryGetValue(transactionId, out var labels) ? labels : [];

    public async Task<IReadOnlyList<ExpenseLabelDto>> ListAsync(CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        var labels = await _db.ExpenseLabels.ToListAsync(cancellationToken);
        var used = await UsedLabelIdsAsync(cancellationToken);
        return labels
            .Select(item => ToDto(item, !used.Contains(item.Id)))
            .OrderBy(item => item.Name, StringComparer.Create(new System.Globalization.CultureInfo("pt-BR"), ignoreCase: true))
            .ToList();
    }

    public async Task<ExpenseLabelDto> CreateAsync(UpsertExpenseLabelRequest request, CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        await ValidationHelper.ValidateAsync(_validator, request, cancellationToken);
        var name = request.Name.Trim();
        await EnsureUniqueNameAsync(name, null, cancellationToken);
        var now = DateTimeOffset.UtcNow;
        var entity = new ExpenseLabel
        {
            Id = Guid.NewGuid(),
            WorkspaceId = _currentUser.WorkspaceId!.Value,
            Name = name,
            Description = request.Description.Trim(),
            CreatedAt = now,
            UpdatedAt = now
        };
        _db.ExpenseLabels.Add(entity);
        await _db.SaveChangesAsync(cancellationToken);
        await _audit.WriteAsync("expense-label.created", nameof(ExpenseLabel), entity.Id, cancellationToken);
        return ToDto(entity, canDelete: true);
    }

    public async Task<ExpenseLabelDto> UpdateAsync(Guid id, UpsertExpenseLabelRequest request, CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        await ValidationHelper.ValidateAsync(_validator, request, cancellationToken);
        var entity = await _db.ExpenseLabels.FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
            ?? throw new NotFoundException("Etiqueta não encontrada.");
        var name = request.Name.Trim();
        await EnsureUniqueNameAsync(name, id, cancellationToken);
        entity.Name = name;
        entity.Description = request.Description.Trim();
        entity.UpdatedAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);
        await _audit.WriteAsync("expense-label.updated", nameof(ExpenseLabel), entity.Id, cancellationToken);
        var used = await IsLabelInUseAsync(id, cancellationToken);
        return ToDto(entity, !used);
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        var entity = await _db.ExpenseLabels.FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
            ?? throw new NotFoundException("Etiqueta não encontrada.");
        if (await IsLabelInUseAsync(id, cancellationToken))
        {
            throw new ConflictException("Só é possível excluir uma etiqueta que não esteja em uso.");
        }

        var leftoverLinks = await _db.TransactionExpenseLabels.Where(x => x.ExpenseLabelId == id).ToListAsync(cancellationToken);
        _db.TransactionExpenseLabels.RemoveRange(leftoverLinks);

        _db.ExpenseLabels.Remove(entity);
        await _db.SaveChangesAsync(cancellationToken);
        await _audit.WriteAsync("expense-label.deleted", nameof(ExpenseLabel), entity.Id, cancellationToken);
    }

    public async Task<int> CountSimilarAsync(Guid transactionId, CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        var transaction = await _db.Transactions.FirstOrDefaultAsync(x => x.Id == transactionId && !x.IsReversed, cancellationToken)
            ?? throw new NotFoundException("Lançamento não encontrado.");
        return await _categorization.CountSimilarByDescriptionAsync(transaction, cancellationToken);
    }

    public async Task AssignAsync(Guid transactionId, AssignTransactionLabelsRequest request, CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        var transaction = await _db.Transactions.FirstOrDefaultAsync(x => x.Id == transactionId && !x.IsReversed, cancellationToken)
            ?? throw new NotFoundException("Lançamento não encontrado.");
        var labelIds = (request.LabelIds ?? []).Distinct().ToList();
        if (labelIds.Count > 0)
        {
            var existingCount = await _db.ExpenseLabels.CountAsync(x => labelIds.Contains(x.Id), cancellationToken);
            if (existingCount != labelIds.Count)
            {
                throw new NotFoundException("Etiqueta não encontrada.");
            }
        }

        await ReplaceLabelsAsync(transaction, labelIds, cancellationToken);
        if (request.ApplyToSimilar)
        {
            var similar = await _categorization.FindSimilarByDescriptionAsync(transaction, cancellationToken);
            foreach (var match in similar)
            {
                await AddLabelsAsync(match, labelIds, cancellationToken);
            }
        }

        await _db.SaveChangesAsync(cancellationToken);
        await _audit.WriteAsync("transaction.labels-updated", nameof(Transaction), transaction.Id, cancellationToken);
    }

    private async Task ReplaceLabelsAsync(Transaction transaction, IReadOnlyList<Guid> labelIds, CancellationToken cancellationToken)
    {
        var current = await _db.TransactionExpenseLabels
            .Where(x => x.TransactionId == transaction.Id)
            .ToListAsync(cancellationToken);
        _db.TransactionExpenseLabels.RemoveRange(current);
        foreach (var labelId in labelIds)
        {
            _db.TransactionExpenseLabels.Add(new TransactionExpenseLabel
            {
                TransactionId = transaction.Id,
                ExpenseLabelId = labelId,
                WorkspaceId = transaction.WorkspaceId
            });
        }
    }

    private async Task AddLabelsAsync(Transaction transaction, IReadOnlyList<Guid> labelIds, CancellationToken cancellationToken)
    {
        var current = await _db.TransactionExpenseLabels
            .Where(x => x.TransactionId == transaction.Id)
            .Select(x => x.ExpenseLabelId)
            .ToListAsync(cancellationToken);
        var existing = current.ToHashSet();
        foreach (var labelId in labelIds.Where(id => !existing.Contains(id)))
        {
            _db.TransactionExpenseLabels.Add(new TransactionExpenseLabel
            {
                TransactionId = transaction.Id,
                ExpenseLabelId = labelId,
                WorkspaceId = transaction.WorkspaceId
            });
        }
    }

    private async Task EnsureUniqueNameAsync(string name, Guid? excludeId, CancellationToken cancellationToken)
    {
        var labels = await _db.ExpenseLabels.ToListAsync(cancellationToken);
        if (labels.Any(item => item.Id != excludeId && string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            throw new ConflictException("Já existe uma etiqueta com este nome.");
        }
    }

    private async Task<HashSet<Guid>> UsedLabelIdsAsync(CancellationToken cancellationToken)
    {
        var usedIds = await _db.TransactionExpenseLabels
            .Where(link => _db.Transactions.Any(transaction => transaction.Id == link.TransactionId && !transaction.IsReversed))
            .Select(link => link.ExpenseLabelId)
            .Distinct()
            .ToListAsync(cancellationToken);
        return usedIds.ToHashSet();
    }

    private Task<bool> IsLabelInUseAsync(Guid labelId, CancellationToken cancellationToken)
        => _db.TransactionExpenseLabels.AnyAsync(
            link => link.ExpenseLabelId == labelId
                && _db.Transactions.Any(transaction => transaction.Id == link.TransactionId && !transaction.IsReversed),
            cancellationToken);

    private static ExpenseLabelDto ToDto(ExpenseLabel entity, bool canDelete)
        => new(entity.Id, entity.Name, entity.Description, canDelete);

    private void EnsureWorkspace()
    {
        if (_currentUser.WorkspaceId is null)
        {
            throw new ForbiddenException("Workspace não selecionado.");
        }
    }
}
