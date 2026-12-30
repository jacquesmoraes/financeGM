using FamilyFinance.Application.Abstractions;
using FamilyFinance.Application.Common;
using FamilyFinance.Application.Contracts;
using FamilyFinance.Core.Cards;
using FamilyFinance.Core.Entities;
using FamilyFinance.Core.Enums;
using FamilyFinance.Core.Reporting;
using Microsoft.EntityFrameworkCore;

namespace FamilyFinance.Application.Services;

public sealed class InvoiceService
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly TransactionService _transactions;
    private readonly CreditCardService _cards;

    public InvoiceService(IAppDbContext db, ICurrentUser currentUser, TransactionService transactions, CreditCardService cards)
    {
        _db = db;
        _currentUser = currentUser;
        _transactions = transactions;
        _cards = cards;
    }

    public async Task ApplyCardRulesAsync(ImportedDocument document, CancellationToken cancellationToken)
    {
        if (document.CreditCardId is not Guid cardId)
        {
            return;
        }

        var card = await _db.CreditCards.FirstOrDefaultAsync(x => x.Id == cardId, cancellationToken);
        if (card is null)
        {
            return;
        }

        var records = document.Records.Count > 0
            ? document.Records
            : await _db.ImportRecords.Where(x => x.ImportedDocumentId == document.Id).ToListAsync(cancellationToken);
        foreach (var record in records)
        {
            ApplyCardRules(record, card, document);
        }
    }

    public async Task RebuildAsync(CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        var cards = await _db.CreditCards.ToListAsync(cancellationToken);
        var transactions = await _db.Transactions
            .Where(x => !x.IsReversed && x.CreditCardId != null)
            .ToListAsync(cancellationToken);
        var documentIds = transactions
            .Where(x => x.ImportedDocumentId.HasValue)
            .Select(x => x.ImportedDocumentId!.Value)
            .Distinct()
            .ToList();
        var documents = await _db.ImportedDocuments
            .Where(x => documentIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, cancellationToken);

        foreach (var transaction in transactions)
        {
            var card = cards.FirstOrDefault(x => x.Id == transaction.CreditCardId);
            if (card is null)
            {
                continue;
            }

            documents.TryGetValue(transaction.ImportedDocumentId ?? Guid.Empty, out var document);
            ApplyCardRules(transaction, card, document);
        }

        await RebuildInvoicesAsync(cards, transactions, cancellationToken);
        await RebuildInstallmentsAsync(cards, transactions, cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<CardOverviewDto>> ListCardsAsync(CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        var cards = await _cards.ListAsync(new CreditCardFilter(null, null), cancellationToken);
        var invoices = await _db.CreditCardInvoices.ToListAsync(cancellationToken);
        var projections = await ListProjectionsAsync(cancellationToken);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        return cards.Select(card =>
        {
            var cardInvoices = invoices
                .Where(x => x.CreditCardId == card.Id)
                .OrderByDescending(x => x.CompetenceMonth)
                .Select(invoice => ToSummary(invoice, today))
                .ToList();
            var currentCompetence = InvoiceCompetence.ForPurchase(today, card.ClosingDay).ToString();
            var current = cardInvoices.FirstOrDefault(x => x.CompetenceMonth == currentCompetence)
                ?? cardInvoices.FirstOrDefault();
            var previous = cardInvoices.Where(x => current is null || x.Id != current.Id).ToList();
            var future = projections.Where(x => x.CreditCardId == card.Id && x.Status == InstallmentStatus.Projected).ToList();
            decimal? available = card.CreditLimit is decimal limit
                ? limit - (current?.TotalAmount ?? 0) - future.Sum(x => x.Amount)
                : null;
            return new CardOverviewDto(
                card,
                current,
                previous,
                future,
                future.Sum(x => x.Amount),
                available);
        }).ToList();
    }

    public async Task<CreditCardInvoiceDto> GetInvoiceAsync(Guid id, CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        var invoice = await _db.CreditCardInvoices.FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
            ?? throw new NotFoundException("Fatura não encontrada.");
        var card = await _db.CreditCards.FirstAsync(x => x.Id == invoice.CreditCardId, cancellationToken);
        var items = await _transactions.ListAsync(
            new TransactionFilter(null, null, null, invoice.CreditCardId, null, null, null, null, null, null, invoice.CompetenceMonth),
            cancellationToken);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        return new CreditCardInvoiceDto(
            invoice.Id,
            invoice.CreditCardId,
            card.Name,
            invoice.CompetenceMonth,
            invoice.ClosingDate,
            invoice.DueDate,
            invoice.TotalAmount,
            invoice.PaidAmount,
            ResolveStatus(invoice, today),
            items.Where(x => x.Kind is TransactionKind.Expense or TransactionKind.Fee).ToList(),
            items.Where(x => x.Kind == TransactionKind.Refund).ToList(),
            items.Where(x => x.Kind == TransactionKind.InvoicePayment).ToList());
    }

    public async Task<IReadOnlyList<InstallmentProjectionDto>> ListProjectionsAsync(CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        var plans = await _db.InstallmentPlans.ToListAsync(cancellationToken);
        var installments = await _db.Installments.ToListAsync(cancellationToken);
        var cards = await _db.CreditCards.ToDictionaryAsync(x => x.Id, x => x.Name, cancellationToken);
        return installments
            .Join(plans, installment => installment.InstallmentPlanId, plan => plan.Id, (installment, plan) => new { installment, plan })
            .OrderBy(x => x.installment.CompetenceMonth)
            .ThenBy(x => x.plan.Description)
            .Select(x => new InstallmentProjectionDto(
                x.plan.Id,
                x.plan.CreditCardId,
                cards.GetValueOrDefault(x.plan.CreditCardId, "Cartão"),
                x.plan.Description,
                x.installment.Number,
                x.plan.TotalInstallments,
                x.installment.CompetenceMonth,
                x.installment.Amount,
                x.installment.Status))
            .ToList();
    }

    public async Task<decimal> FutureCommitmentAsync(Guid? creditCardId, CancellationToken cancellationToken)
    {
        var query = _db.Installments.Where(x => x.Status == InstallmentStatus.Projected);
        if (creditCardId is Guid cardId)
        {
            var planIds = await _db.InstallmentPlans.Where(x => x.CreditCardId == cardId).Select(x => x.Id).ToListAsync(cancellationToken);
            query = query.Where(x => planIds.Contains(x.InstallmentPlanId));
        }

        return await query.SumAsync(x => x.Amount, cancellationToken);
    }

    public async Task<decimal> InvoiceTotalAsync(string competenceMonth, Guid? creditCardId, CancellationToken cancellationToken)
    {
        var query = _db.CreditCardInvoices.Where(x => x.CompetenceMonth == competenceMonth);
        if (creditCardId is Guid cardId)
        {
            query = query.Where(x => x.CreditCardId == cardId);
        }

        return await query.SumAsync(x => x.TotalAmount, cancellationToken);
    }

    private async Task RebuildInvoicesAsync(
        IReadOnlyList<CreditCard> cards,
        IReadOnlyList<Transaction> transactions,
        CancellationToken cancellationToken)
    {
        var existing = await _db.CreditCardInvoices.ToListAsync(cancellationToken);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var keep = new HashSet<Guid>();

        foreach (var group in transactions.GroupBy(x => new { CardId = x.CreditCardId!.Value, x.CompetenceMonth }))
        {
            var card = cards.First(x => x.Id == group.Key.CardId);
            var invoice = existing.FirstOrDefault(x => x.CreditCardId == card.Id && x.CompetenceMonth == group.Key.CompetenceMonth);
            if (invoice is null)
            {
                invoice = new CreditCardInvoice
                {
                    Id = Guid.NewGuid(),
                    WorkspaceId = card.WorkspaceId,
                    CreditCardId = card.Id,
                    CompetenceMonth = group.Key.CompetenceMonth,
                    CreatedAt = DateTimeOffset.UtcNow
                };
                _db.CreditCardInvoices.Add(invoice);
            }

            invoice.ClosingDate = InvoiceCompetence.ClosingDate(group.Key.CompetenceMonth, card.ClosingDay);
            invoice.DueDate = InvoiceCompetence.DueDate(group.Key.CompetenceMonth, card.ClosingDay, card.DueDay);
            invoice.TotalAmount = group.Sum(x => FinancialTotals.SignedExpense(x.Kind, x.Amount));
            invoice.PaidAmount = group.Where(x => x.Kind == TransactionKind.InvoicePayment).Sum(x => x.Amount);
            invoice.Status = ResolveStatus(invoice, today);
            invoice.UpdatedAt = DateTimeOffset.UtcNow;
            keep.Add(invoice.Id);
        }

        foreach (var leftover in existing.Where(x => !keep.Contains(x.Id)))
        {
            _db.CreditCardInvoices.Remove(leftover);
        }
    }

    private async Task RebuildInstallmentsAsync(
        IReadOnlyList<CreditCard> cards,
        IReadOnlyList<Transaction> transactions,
        CancellationToken cancellationToken)
    {
        var existingPlans = await _db.InstallmentPlans.Include(x => x.Installments).ToListAsync(cancellationToken);
        foreach (var plan in existingPlans)
        {
            _db.Installments.RemoveRange(plan.Installments);
            _db.InstallmentPlans.Remove(plan);
        }

        var posted = transactions
            .Where(x => x.CreditCardId is not null && x.InstallmentNumber is not null && x.InstallmentTotal is >= 2)
            .GroupBy(x => new
            {
                CardId = x.CreditCardId!.Value,
                Stem = InstallmentParser.Stem(x.OriginalDescription),
                Total = x.InstallmentTotal!.Value,
                Amount = x.Amount
            });

        foreach (var group in posted)
        {
            var first = group.OrderBy(x => x.InstallmentNumber).First();
            var card = cards.First(x => x.Id == group.Key.CardId);
            var plan = new InstallmentPlan
            {
                Id = Guid.NewGuid(),
                WorkspaceId = card.WorkspaceId,
                CreditCardId = card.Id,
                Description = first.OriginalDescription,
                NormalizedDescription = group.Key.Stem,
                TotalInstallments = group.Key.Total,
                InstallmentAmount = group.Key.Amount,
                PurchaseDate = first.TransactionDate,
                CreatedAt = DateTimeOffset.UtcNow,
                UpdatedAt = DateTimeOffset.UtcNow
            };
            _db.InstallmentPlans.Add(plan);

            var postedByNumber = group
                .GroupBy(x => x.InstallmentNumber!.Value)
                .ToDictionary(x => x.Key, x => x.OrderBy(item => item.TransactionDate).First());
            var lastPosted = postedByNumber.Keys.Max();
            var lastCompetence = postedByNumber[lastPosted].CompetenceMonth;

            for (var number = 1; number <= group.Key.Total; number++)
            {
                if (postedByNumber.TryGetValue(number, out var postedTransaction))
                {
                    _db.Installments.Add(new Installment
                    {
                        Id = Guid.NewGuid(),
                        WorkspaceId = card.WorkspaceId,
                        InstallmentPlanId = plan.Id,
                        Number = number,
                        CompetenceMonth = postedTransaction.CompetenceMonth,
                        Amount = postedTransaction.Amount,
                        Status = InstallmentStatus.Posted,
                        PostedTransactionId = postedTransaction.Id
                    });
                    continue;
                }

                if (number < lastPosted)
                {
                    continue;
                }

                var offset = number - lastPosted;
                _db.Installments.Add(new Installment
                {
                    Id = Guid.NewGuid(),
                    WorkspaceId = card.WorkspaceId,
                    InstallmentPlanId = plan.Id,
                    Number = number,
                    CompetenceMonth = InvoiceCompetence.AddMonths(lastCompetence, offset),
                    Amount = group.Key.Amount,
                    Status = InstallmentStatus.Projected
                });
            }
        }
    }

    private static void ApplyCardRules(ImportRecord record, CreditCard card, ImportedDocument document)
    {
        ApplyInstallment(record.OriginalDescription, record.InstallmentNumber, record.InstallmentTotal, out var number, out var total);
        record.InstallmentNumber = number;
        record.InstallmentTotal = total;

        if (record.TransactionDate is DateOnly date)
        {
            record.CompetenceMonth = ResolveCompetence(date, card, document).ToString();
        }
    }

    private static void ApplyCardRules(Transaction transaction, CreditCard card, ImportedDocument? document)
    {
        ApplyInstallment(transaction.OriginalDescription, transaction.InstallmentNumber, transaction.InstallmentTotal, out var number, out var total);
        transaction.InstallmentNumber = number;
        transaction.InstallmentTotal = total;
        transaction.CompetenceMonth = ResolveCompetence(transaction.TransactionDate, card, document).ToString();
    }

    private static void ApplyInstallment(
        string description,
        int? currentNumber,
        int? currentTotal,
        out int? number,
        out int? total)
    {
        number = currentNumber;
        total = currentTotal;
        if (number is not null && total is not null)
        {
            return;
        }

        var match = InstallmentParser.Parse(description);
        if (match is null)
        {
            return;
        }

        number = match.Number;
        total = match.Total;
    }

    private static Core.ValueObjects.CompetenceMonth ResolveCompetence(
        DateOnly purchaseDate,
        CreditCard card,
        ImportedDocument? document)
    {
        if (document?.DocumentType == FinancialDocumentType.CreditCardInvoice
            && document.ClosingBalanceDate is DateOnly invoiceDate)
        {
            return InvoiceCompetence.ForInvoice(invoiceDate, card.ClosingDay, card.DueDay);
        }

        return InvoiceCompetence.ForPurchase(purchaseDate, card.ClosingDay);
    }

    private static InvoiceStatus ResolveStatus(CreditCardInvoice invoice, DateOnly today)
    {
        if (invoice.TotalAmount > 0 && invoice.PaidAmount >= invoice.TotalAmount)
        {
            return InvoiceStatus.Paid;
        }

        if (invoice.ClosingDate is DateOnly closing && today > closing)
        {
            return InvoiceStatus.Closed;
        }

        return InvoiceStatus.Open;
    }

    private static CreditCardInvoiceSummaryDto ToSummary(CreditCardInvoice invoice, DateOnly today) =>
        new(invoice.Id, invoice.CreditCardId, invoice.CompetenceMonth, invoice.ClosingDate, invoice.DueDate, invoice.TotalAmount, invoice.PaidAmount, ResolveStatus(invoice, today));

    private void EnsureWorkspace()
    {
        if (_currentUser.WorkspaceId is null)
        {
            throw new ForbiddenException("Workspace não selecionado.");
        }
    }
}
