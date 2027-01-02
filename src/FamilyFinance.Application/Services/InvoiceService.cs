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
            ApplyInstallment(transaction.OriginalDescription, transaction.InstallmentNumber, transaction.InstallmentTotal, out var number, out var total);
            transaction.InstallmentNumber = number;
            transaction.InstallmentTotal = total;
            if (string.IsNullOrWhiteSpace(transaction.CompetenceMonth))
            {
                transaction.CompetenceMonth = ResolveCompetence(transaction.TransactionDate, card, document).ToString();
            }
        }

        await RebuildInvoicesAsync(cards, transactions, documents, cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);
        await AllocatePaymentsAsync(cancellationToken);
        await RebuildInstallmentsAsync(cards, transactions, cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<CardOverviewDto>> ListCardsAsync(CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        var cards = await _cards.ListAsync(new CreditCardFilter(null, null), cancellationToken);
        var invoices = await _db.CreditCardInvoices.ToListAsync(cancellationToken);
        var projections = await ListProjectionsAsync(cancellationToken);
        var today = BrazilToday();

        return cards.Select(card =>
        {
            var cardInvoices = invoices
                .Where(x => x.CreditCardId == card.Id)
                .OrderByDescending(x => x.CompetenceMonth)
                .Select(invoice => ToSummary(invoice, today))
                .ToList();
            var currentCompetence = InvoiceCompetence.ForPurchase(today, card.ClosingDay).ToString();
            var current = cardInvoices.FirstOrDefault(x => x.CompetenceMonth == currentCompetence);
            var previous = cardInvoices.Where(x => current is null || x.Id != current.Id).ToList();
            var future = projections.Where(x => x.CreditCardId == card.Id && x.Status == InstallmentStatus.Projected).ToList();
            var unpaid = cardInvoices
                .Where(x => x.Status != InvoiceStatus.Paid)
                .Sum(x => Math.Max(0, x.TotalAmount - x.PaidAmount));
            var futureTotal = future.Sum(x => x.Amount);
            decimal? estimatedUsed = card.CreditLimit is null ? null : unpaid + futureTotal;
            decimal? available = card.CreditLimit is decimal limit
                ? limit - unpaid - futureTotal
                : null;
            return new CardOverviewDto(
                card,
                current,
                previous,
                future,
                futureTotal,
                available,
                current is null,
                available is not null,
                card.CreditLimit,
                null,
                estimatedUsed,
                today);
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
        var allocations = await _db.InvoicePaymentAllocations.ToListAsync(cancellationToken);
        var allocatedByPayment = allocations
            .GroupBy(x => x.TransactionId)
            .ToDictionary(group => group.Key, group => group.Sum(x => x.Amount));
        var allocatedToInvoice = allocations
            .Where(x => x.InvoiceId == invoice.Id)
            .GroupBy(x => x.TransactionId)
            .ToDictionary(group => group.Key, group => group.Sum(x => x.Amount));
        var cardPayments = await _db.Transactions
            .Where(x => !x.IsReversed && x.Kind == TransactionKind.InvoicePayment && x.CreditCardId == invoice.CreditCardId)
            .ToListAsync(cancellationToken);
        var invoicePayments = await _transactions.ListAsync(new TransactionFilter(null, null, null, null, TransactionKind.InvoicePayment), cancellationToken);
        var paymentDtos = invoicePayments
            .Where(x => allocatedToInvoice.ContainsKey(x.Id))
            .Select(x => ToPaymentView(x, allocatedToInvoice[x.Id], allocatedByPayment.GetValueOrDefault(x.Id)))
            .ToList();
        var unallocated = cardPayments
            .Where(x => !allocatedByPayment.TryGetValue(x.Id, out var allocated) || allocated < x.Amount)
            .Select(x =>
            {
                var dto = invoicePayments.FirstOrDefault(item => item.Id == x.Id);
                return dto is null
                    ? null
                    : ToPaymentView(dto, allocatedToInvoice.GetValueOrDefault(x.Id), allocatedByPayment.GetValueOrDefault(x.Id));
            })
            .Where(x => x is not null)
            .Cast<InvoicePaymentViewDto>()
            .ToList();
        var today = BrazilToday();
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
            paymentDtos,
            invoice.DeclaredTotal,
            invoice.TotalAmount,
            Math.Max(0, invoice.TotalAmount - invoice.PaidAmount),
            invoice.PreviousBalance,
            invoice.SourceDocumentId,
            unallocated);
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
                x.installment.Status,
                x.plan.NeedsReview))
            .ToList();
    }

    public Task<decimal> FutureCommitmentAsync(Guid? creditCardId, CancellationToken cancellationToken) =>
        FutureCommitmentAsync(new DashboardFilter(null, null, null, null, null, null, null, creditCardId, null), cancellationToken);

    public async Task<decimal> FutureCommitmentAsync(DashboardFilter filter, CancellationToken cancellationToken)
    {
        var cardIds = await EligibleCardIdsAsync(filter, cancellationToken);
        if (cardIds.Count == 0)
        {
            return 0m;
        }

        var planIds = await _db.InstallmentPlans
            .Where(x => cardIds.Contains(x.CreditCardId))
            .Select(x => x.Id)
            .ToListAsync(cancellationToken);
        return await _db.Installments
            .Where(x => x.Status == InstallmentStatus.Projected && planIds.Contains(x.InstallmentPlanId))
            .SumAsync(x => x.Amount, cancellationToken);
    }

    public Task<decimal> InvoiceTotalAsync(string competenceMonth, Guid? creditCardId, CancellationToken cancellationToken) =>
        InvoiceTotalAsync([competenceMonth], new DashboardFilter(null, null, null, null, null, null, null, creditCardId, null), cancellationToken);

    public async Task<decimal> InvoiceTotalAsync(
        IReadOnlyList<string> competenceMonths,
        DashboardFilter filter,
        CancellationToken cancellationToken)
    {
        if (competenceMonths.Count == 0)
        {
            return 0m;
        }

        var cardIds = await EligibleCardIdsAsync(filter, cancellationToken);
        if (cardIds.Count == 0)
        {
            return 0m;
        }

        return await _db.CreditCardInvoices
            .Where(x => competenceMonths.Contains(x.CompetenceMonth) && cardIds.Contains(x.CreditCardId))
            .SumAsync(x => x.TotalAmount, cancellationToken);
    }

    public bool InvoiceTotalApplies(DashboardFilter filter) => filter.AccountId is null;

    private async Task<List<Guid>> EligibleCardIdsAsync(DashboardFilter filter, CancellationToken cancellationToken)
    {
        if (filter.AccountId is not null)
        {
            return [];
        }

        var query = _db.CreditCards.Where(x => x.IsActive);
        if (filter.CreditCardId is Guid cardId)
        {
            query = query.Where(x => x.Id == cardId);
        }

        if (filter.InstitutionId is Guid institutionId)
        {
            query = query.Where(x => x.InstitutionId == institutionId);
        }

        if (filter.HolderUserId is Guid holderId)
        {
            query = query.Where(x => x.HolderUserId == holderId);
        }

        return await query.Select(x => x.Id).ToListAsync(cancellationToken);
    }

    private async Task RebuildInvoicesAsync(
        IReadOnlyList<CreditCard> cards,
        IReadOnlyList<Transaction> transactions,
        IReadOnlyDictionary<Guid, ImportedDocument> documents,
        CancellationToken cancellationToken)
    {
        var existing = await _db.CreditCardInvoices.ToListAsync(cancellationToken);
        var today = BrazilToday();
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
                var sourceForNew = group
                    .Select(x => x.ImportedDocumentId)
                    .Where(x => x.HasValue)
                    .Select(x => documents.GetValueOrDefault(x!.Value))
                    .FirstOrDefault(x => x?.DocumentType == FinancialDocumentType.CreditCardInvoice);
                invoice.ClosingDate = InvoiceCompetence.ClosingDate(group.Key.CompetenceMonth, card.ClosingDay);
                invoice.DueDate = sourceForNew?.ClosingBalanceDate
                    ?? InvoiceCompetence.DueDate(group.Key.CompetenceMonth, card.ClosingDay, card.DueDay);
            }

            var source = group
                .Select(x => x.ImportedDocumentId)
                .Where(x => x.HasValue)
                .Select(x => documents.GetValueOrDefault(x!.Value))
                .FirstOrDefault(x => x?.DocumentType == FinancialDocumentType.CreditCardInvoice || x?.CreditCardId == card.Id);
            invoice.TotalAmount = group.Sum(x => FinancialTotals.SignedExpense(x.Kind, x.Amount));
            invoice.DeclaredTotal = source?.DocumentType == FinancialDocumentType.CreditCardInvoice && source.ClosingBalance is decimal declared
                ? Math.Abs(declared)
                : source?.ClosingBalance;
            invoice.SourceDocumentId = source?.Id;
            invoice.UpdatedAt = DateTimeOffset.UtcNow;
            keep.Add(invoice.Id);
        }

        foreach (var leftover in existing.Where(x => !keep.Contains(x.Id)))
        {
            _db.CreditCardInvoices.Remove(leftover);
        }

        foreach (var invoice in existing.Concat(_db.CreditCardInvoices.Local).Where(x => keep.Contains(x.Id)).DistinctBy(x => x.Id))
        {
            invoice.PaidAmount = 0;
            invoice.Status = ResolveStatus(invoice, today);
        }
    }

    private async Task AllocatePaymentsAsync(CancellationToken cancellationToken)
    {
        var invoices = await _db.CreditCardInvoices.ToListAsync(cancellationToken);
        var payments = await _db.Transactions
            .Where(x => !x.IsReversed && x.Kind == TransactionKind.InvoicePayment)
            .ToListAsync(cancellationToken);
        var documents = await _db.ImportedDocuments.ToDictionaryAsync(x => x.Id, cancellationToken);
        var reconciliations = await _db.TransactionReconciliations
            .Where(x => x.Status == ReconciliationStatus.Confirmed && x.Kind == ReconciliationKind.InvoicePayment)
            .ToListAsync(cancellationToken);

        var existingAllocations = await _db.InvoicePaymentAllocations.ToListAsync(cancellationToken);
        _db.InvoicePaymentAllocations.RemoveRange(existingAllocations);

        foreach (var payment in payments)
        {
            payment.SettledInvoiceId = null;
        }

        var resolvedCards = payments.ToDictionary(x => x.Id, x => x.CreditCardId);
        foreach (var payment in payments.Where(x => x.CreditCardId is null))
        {
            var pair = reconciliations.FirstOrDefault(x => x.LeftTransactionId == payment.Id || x.RightTransactionId == payment.Id);
            if (pair is null)
            {
                continue;
            }

            var otherId = pair.LeftTransactionId == payment.Id ? pair.RightTransactionId : pair.LeftTransactionId;
            var other = payments.FirstOrDefault(x => x.Id == otherId);
            resolvedCards[payment.Id] = other?.CreditCardId;
        }

        var cardCredits = payments.Where(x => x.CreditCardId is not null).ToList();
        var bankOnly = payments
            .Where(x => x.AccountId is not null && x.CreditCardId is null)
            .Where(payment => !reconciliations.Any(link =>
                (link.LeftTransactionId == payment.Id && cardCredits.Any(card => card.Id == link.RightTransactionId))
                || (link.RightTransactionId == payment.Id && cardCredits.Any(card => card.Id == link.LeftTransactionId))))
            .ToList();

        var candidates = cardCredits.Concat(bankOnly).Select(payment =>
        {
            documents.TryGetValue(payment.ImportedDocumentId ?? Guid.Empty, out var document);
            return new InvoicePaymentCandidate(
                payment.Id,
                resolvedCards[payment.Id],
                payment.Amount,
                payment.TransactionDate,
                document?.DocumentType == FinancialDocumentType.CreditCardInvoice ? payment.CompetenceMonth : null,
                document?.DocumentType == FinancialDocumentType.CreditCardInvoice);
        }).ToList();

        var shares = InvoicePaymentAllocator.Allocate(
            invoices.Select(x => new InvoiceObligation(x.Id, x.CreditCardId, x.CompetenceMonth, x.TotalAmount, 0, x.DueDate)).ToList(),
            candidates);
        var now = DateTimeOffset.UtcNow;
        foreach (var group in shares.GroupBy(x => x.TransactionId))
        {
            var payment = payments.First(x => x.Id == group.Key);
            var allocated = group.Where(x => x.InvoiceId is not null).ToList();
            payment.SettledInvoiceId = allocated.Count == 1 ? allocated[0].InvoiceId : allocated.OrderByDescending(x => x.Amount).FirstOrDefault()?.InvoiceId;
            foreach (var share in allocated)
            {
                _db.InvoicePaymentAllocations.Add(new InvoicePaymentAllocation
                {
                    Id = Guid.NewGuid(),
                    WorkspaceId = payment.WorkspaceId,
                    TransactionId = payment.Id,
                    InvoiceId = share.InvoiceId!.Value,
                    Amount = share.Amount,
                    CreatedAt = now
                });
            }
        }

        var today = BrazilToday();
        foreach (var invoice in invoices)
        {
            invoice.PaidAmount = shares.Where(x => x.InvoiceId == invoice.Id).Sum(x => x.Amount);
            invoice.Status = ResolveStatus(invoice, today);
            invoice.UpdatedAt = DateTimeOffset.UtcNow;
        }
    }

    private static InvoicePaymentViewDto ToPaymentView(TransactionDto payment, decimal allocatedToInvoice, decimal allocatedTotal)
        => new(
            payment.Id,
            payment.TransactionDate,
            payment.OriginalDescription,
            payment.Amount,
            allocatedToInvoice,
            Math.Max(0, payment.Amount - allocatedTotal),
            payment.Labels);

    private async Task RebuildInstallmentsAsync(
        IReadOnlyList<CreditCard> cards,
        IReadOnlyList<Transaction> transactions,
        CancellationToken cancellationToken)
    {
        var existingPlans = await _db.InstallmentPlans.Include(x => x.Installments).ToListAsync(cancellationToken);
        var drafts = InstallmentPlanGrouper.Group(transactions
            .Where(x => x.CreditCardId is not null && x.InstallmentNumber is not null && x.InstallmentTotal is >= 2)
            .Select(x => new InstallmentCandidate(
                x.Id,
                x.CreditCardId!.Value,
                InstallmentParser.Stem(x.OriginalDescription),
                x.InstallmentNumber!.Value,
                x.InstallmentTotal!.Value,
                x.Amount,
                x.TransactionDate,
                x.CompetenceMonth,
                x.ExternalId,
                x.ImportedDocumentId))
            .ToList());

        var keep = new HashSet<Guid>();
        foreach (var draft in drafts)
        {
            var postedIds = draft.Posted.Select(x => x.TransactionId).ToHashSet();
            var plan = existingPlans.FirstOrDefault(existing =>
                existing.CreditCardId == draft.CreditCardId
                && existing.Installments.Any(item => item.PostedTransactionId is Guid posted && postedIds.Contains(posted)));
            plan ??= existingPlans.FirstOrDefault(existing =>
                existing.CreditCardId == draft.CreditCardId
                && existing.NormalizedDescription == draft.Stem
                && existing.TotalInstallments == draft.Total
                && existing.PurchaseDate == draft.PurchaseDate
                && !keep.Contains(existing.Id));

            var card = cards.First(x => x.Id == draft.CreditCardId);
            if (plan is null)
            {
                plan = new InstallmentPlan
                {
                    Id = Guid.NewGuid(),
                    WorkspaceId = card.WorkspaceId,
                    CreditCardId = card.Id,
                    CreatedAt = DateTimeOffset.UtcNow
                };
                _db.InstallmentPlans.Add(plan);
            }

            var firstPosted = draft.Posted.OrderBy(x => x.Number).ThenBy(x => x.Date).First();
            var purchase = draft.Posted.FirstOrDefault(x => x.Number == 1);
            plan.NormalizedDescription = draft.Stem;
            plan.TotalInstallments = draft.Total;
            plan.InstallmentAmount = draft.TypicalAmount;
            plan.PurchaseDate = purchase?.Date ?? draft.PurchaseDate;
            plan.FirstCompetenceMonth = InvoiceCompetence.AddMonths(firstPosted.CompetenceMonth, 1 - firstPosted.Number);
            plan.NeedsReview = draft.NeedsReview;
            plan.UpdatedAt = DateTimeOffset.UtcNow;
            keep.Add(plan.Id);

            var original = transactions.First(x => x.Id == firstPosted.TransactionId);
            plan.Description = original.OriginalDescription;

            var existingInstallments = plan.Installments.ToList();
            var postedByNumber = draft.Posted
                .GroupBy(x => x.Number)
                .ToDictionary(x => x.Key, x => x.OrderBy(item => item.Date).First());
            var lastPosted = postedByNumber.Keys.Max();
            var lastCompetence = postedByNumber[lastPosted].CompetenceMonth;

            for (var number = 1; number <= draft.Total; number++)
            {
                var installment = existingInstallments.FirstOrDefault(x => x.Number == number);
                if (postedByNumber.TryGetValue(number, out var postedTransaction))
                {
                    if (installment is null)
                    {
                        installment = new Installment
                        {
                            Id = Guid.NewGuid(),
                            WorkspaceId = card.WorkspaceId,
                            InstallmentPlanId = plan.Id,
                            Number = number
                        };
                        _db.Installments.Add(installment);
                    }

                    installment.CompetenceMonth = postedTransaction.CompetenceMonth;
                    installment.Amount = postedTransaction.Amount;
                    installment.Status = InstallmentStatus.Posted;
                    installment.PostedTransactionId = postedTransaction.TransactionId;
                    continue;
                }

                if (number < lastPosted)
                {
                    if (installment is not null)
                    {
                        _db.Installments.Remove(installment);
                    }

                    continue;
                }

                if (installment is null)
                {
                    installment = new Installment
                    {
                        Id = Guid.NewGuid(),
                        WorkspaceId = card.WorkspaceId,
                        InstallmentPlanId = plan.Id,
                        Number = number
                    };
                    _db.Installments.Add(installment);
                }

                installment.CompetenceMonth = InvoiceCompetence.AddMonths(lastCompetence, number - lastPosted);
                installment.Amount = draft.TypicalAmount;
                installment.Status = InstallmentStatus.Projected;
                installment.PostedTransactionId = null;
            }

            foreach (var leftover in existingInstallments.Where(x => x.Number > draft.Total))
            {
                _db.Installments.Remove(leftover);
            }
        }

        foreach (var leftover in existingPlans.Where(x => !keep.Contains(x.Id)))
        {
            _db.Installments.RemoveRange(leftover.Installments);
            _db.InstallmentPlans.Remove(leftover);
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

        if (invoice.DueDate is DateOnly due && today > due && invoice.PaidAmount < invoice.TotalAmount)
        {
            return InvoiceStatus.Overdue;
        }

        if (invoice.PaidAmount > 0)
        {
            return InvoiceStatus.PartiallyPaid;
        }

        if (invoice.ClosingDate is DateOnly closing && today > closing)
        {
            return InvoiceStatus.Closed;
        }

        return InvoiceStatus.Open;
    }

    private static CreditCardInvoiceSummaryDto ToSummary(CreditCardInvoice invoice, DateOnly today) =>
        new(
            invoice.Id,
            invoice.CreditCardId,
            invoice.CompetenceMonth,
            invoice.ClosingDate,
            invoice.DueDate,
            invoice.TotalAmount,
            invoice.PaidAmount,
            ResolveStatus(invoice, today),
            invoice.DeclaredTotal,
            Math.Max(0, invoice.TotalAmount - invoice.PaidAmount));

    private static DateOnly BrazilToday()
    {
        TimeZoneInfo zone;
        try
        {
            zone = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
        }
        catch (TimeZoneNotFoundException)
        {
            zone = TimeZoneInfo.FindSystemTimeZoneById("E. South America Standard Time");
        }

        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, zone));
    }

    private void EnsureWorkspace()
    {
        if (_currentUser.WorkspaceId is null)
        {
            throw new ForbiddenException("Workspace não selecionado.");
        }
    }
}
