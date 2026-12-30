using FamilyFinance.Application.Abstractions;
using FamilyFinance.Application.Common;
using FamilyFinance.Application.Contracts;
using FamilyFinance.Core.Entities;
using FamilyFinance.Core.Enums;
using FamilyFinance.Core.Reporting;
using Microsoft.EntityFrameworkCore;

namespace FamilyFinance.Application.Services;

public sealed class DashboardService
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly TransactionService _transactions;
    private readonly InvoiceService _invoices;

    public DashboardService(
        IAppDbContext db,
        ICurrentUser currentUser,
        TransactionService transactions,
        InvoiceService invoices)
    {
        _db = db;
        _currentUser = currentUser;
        _transactions = transactions;
        _invoices = invoices;
    }

    public async Task<DashboardDto> GetAsync(DashboardFilter filter, CancellationToken cancellationToken)
    {
        EnsureWorkspace();

        var today = BrazilToday();
        var period = PeriodRange.Resolve(filter.Year, filter.Month, filter.From, filter.To, today);
        var previous = period.Previous();
        var accounts = await _db.Accounts.ToListAsync(cancellationToken);
        var cards = await _db.CreditCards.ToListAsync(cancellationToken);
        var categories = await _db.Categories.ToListAsync(cancellationToken);

        var currentItems = await LoadSlicesAsync(period, filter, accounts, cards, cancellationToken);
        var previousItems = await LoadSlicesAsync(previous, filter, accounts, cards, cancellationToken);
        var historyStart = period.From.AddMonths(-5);
        var history = PeriodRange.Resolve(null, null, new DateOnly(historyStart.Year, historyStart.Month, 1), period.To, today);
        var historyItems = await LoadSlicesAsync(history, filter, accounts, cards, cancellationToken);

        var income = FinancialTotals.Income(currentItems);
        var expenses = FinancialTotals.Expenses(currentItems);
        var previousIncome = FinancialTotals.Income(previousItems);
        var previousExpenses = FinancialTotals.Expenses(previousItems);
        var pending = await CountPendingAsync(period, filter, accounts, cards, cancellationToken);
        var hasTransactions = await _db.Transactions.AnyAsync(x => !x.IsReversed, cancellationToken);
        var (available, accountsWithBalance) = await AvailableBalanceAsync(filter, accounts, cancellationToken);
        var invoiceMonth = FamilyFinance.Core.ValueObjects.CompetenceMonth.From(period.To).ToString();
        var invoiceTotal = await _invoices.InvoiceTotalAsync(invoiceMonth, filter.CreditCardId, cancellationToken);
        var futureCommitment = await _invoices.FutureCommitmentAsync(filter.CreditCardId, cancellationToken);

        return new DashboardDto(
            period.From,
            period.To,
            income,
            expenses,
            income - expenses,
            FinancialTotals.Contributions(currentItems),
            FinancialTotals.CardExpenses(currentItems),
            invoiceTotal,
            futureCommitment,
            available,
            accountsWithBalance,
            pending,
            currentItems.Count,
            hasTransactions,
            new PeriodComparisonDto(
                previous.From,
                previous.To,
                previousIncome,
                previousExpenses,
                previousIncome - previousExpenses,
                ChangePercent(income, previousIncome),
                ChangePercent(expenses, previousExpenses)),
            MonthlySeries(history, historyItems),
            CategorySlices(currentItems, categories),
            await IndicatorNotesAsync(accounts, cancellationToken));
    }

    public async Task<ExpensesAnalysisDto> GetExpensesAsync(string? competenceMonth, DashboardFilter filter, CancellationToken cancellationToken)
    {
        EnsureWorkspace();

        var month = string.IsNullOrWhiteSpace(competenceMonth)
            ? FamilyFinance.Core.ValueObjects.CompetenceMonth.From(BrazilToday()).ToString()
            : competenceMonth.Trim();
        if (month.Length != 7 || month[4] != '-')
        {
            throw new ValidationAppException(new Dictionary<string, string[]>
            {
                ["competenceMonth"] = ["Informe a competência no formato AAAA-MM."]
            });
        }

        var previousMonth = DateOnly.Parse($"{month}-01").AddMonths(-1);
        var previousKey = FamilyFinance.Core.ValueObjects.CompetenceMonth.From(previousMonth).ToString();
        var accounts = await _db.Accounts.ToListAsync(cancellationToken);
        var cards = await _db.CreditCards.ToListAsync(cancellationToken);
        var categories = await _db.Categories.ToListAsync(cancellationToken);

        var current = await LoadCompetenceSlicesAsync(month, filter, accounts, cards, cancellationToken);
        var previous = await LoadCompetenceSlicesAsync(previousKey, filter, accounts, cards, cancellationToken);
        var total = FinancialTotals.Expenses(current);
        var previousTotal = FinancialTotals.Expenses(previous);
        var items = await _transactions.ListAsync(
            new TransactionFilter(
                null,
                null,
                filter.AccountId,
                filter.CreditCardId,
                null,
                null,
                filter.CategoryId,
                filter.InstitutionId,
                filter.HolderUserId,
                null,
                month,
                "Expense"),
            cancellationToken);

        return new ExpensesAnalysisDto(
            month,
            total,
            previousTotal,
            ChangePercent(total, previousTotal),
            await _db.Transactions.AnyAsync(x => !x.IsReversed, cancellationToken),
            CategorySlices(current, categories),
            items);
    }

    private async Task<List<MovementSlice>> LoadSlicesAsync(
        PeriodRange period,
        DashboardFilter filter,
        IReadOnlyList<FinancialAccount> accounts,
        IReadOnlyList<CreditCard> cards,
        CancellationToken cancellationToken)
    {
        var query = TransactionQuery.Apply(
            _db.Transactions,
            new TransactionFilter(period.From, period.To, filter.AccountId, filter.CreditCardId, null, null, filter.CategoryId, filter.InstitutionId, filter.HolderUserId),
            accounts,
            cards);
        var items = await query.ToListAsync(cancellationToken);
        return items.Select(TransactionQuery.ToSlice).ToList();
    }

    private async Task<List<MovementSlice>> LoadCompetenceSlicesAsync(
        string competenceMonth,
        DashboardFilter filter,
        IReadOnlyList<FinancialAccount> accounts,
        IReadOnlyList<CreditCard> cards,
        CancellationToken cancellationToken)
    {
        var query = TransactionQuery.Apply(
            _db.Transactions,
            new TransactionFilter(null, null, filter.AccountId, filter.CreditCardId, null, null, filter.CategoryId, filter.InstitutionId, filter.HolderUserId, null, competenceMonth, "Expense"),
            accounts,
            cards);
        var items = await query.ToListAsync(cancellationToken);
        return items.Select(TransactionQuery.ToSlice).ToList();
    }

    private async Task<int> CountPendingAsync(
        PeriodRange period,
        DashboardFilter filter,
        IReadOnlyList<FinancialAccount> accounts,
        IReadOnlyList<CreditCard> cards,
        CancellationToken cancellationToken)
    {
        var query = TransactionQuery.Apply(
            _db.Transactions,
            new TransactionFilter(period.From, period.To, filter.AccountId, filter.CreditCardId, null, true, filter.CategoryId, filter.InstitutionId, filter.HolderUserId),
            accounts,
            cards);
        return await query.CountAsync(cancellationToken);
    }

    private async Task<(decimal? Balance, int Accounts)> AvailableBalanceAsync(
        DashboardFilter filter,
        IReadOnlyList<FinancialAccount> accounts,
        CancellationToken cancellationToken)
    {
        if (filter.CreditCardId is not null)
        {
            return (null, 0);
        }

        var eligible = accounts.Where(x => x.IsActive).ToList();
        if (filter.AccountId is Guid accountId)
        {
            eligible = eligible.Where(x => x.Id == accountId).ToList();
        }

        if (filter.InstitutionId is Guid institutionId)
        {
            eligible = eligible.Where(x => x.InstitutionId == institutionId).ToList();
        }

        if (filter.HolderUserId is Guid holderId)
        {
            eligible = eligible.Where(x => x.Ownership == AccountOwnership.Joint || x.OwnerUserId == holderId).ToList();
        }

        var eligibleIds = eligible.Select(x => x.Id).ToList();
        var confirmedBatchIds = await _db.ImportBatches
            .Where(x => x.Status == ImportBatchStatus.Confirmed)
            .Select(x => x.Id)
            .ToListAsync(cancellationToken);
        var documents = await _db.ImportedDocuments
            .Where(x => confirmedBatchIds.Contains(x.ImportBatchId)
                && x.AccountId != null
                && eligibleIds.Contains(x.AccountId.Value)
                && x.ClosingBalance != null)
            .ToListAsync(cancellationToken);

        var latest = documents
            .GroupBy(x => x.AccountId!.Value)
            .Select(group => group
                .OrderByDescending(x => x.ClosingBalanceDate ?? DateOnly.FromDateTime(x.CreatedAt.UtcDateTime))
                .ThenByDescending(x => x.CreatedAt)
                .First())
            .ToList();

        if (latest.Count == 0)
        {
            return (null, 0);
        }

        return (latest.Sum(x => x.ClosingBalance!.Value), latest.Count);
    }

    private static IReadOnlyList<MonthlyPointDto> MonthlySeries(PeriodRange history, IReadOnlyList<MovementSlice> items)
    {
        return history.MonthsCovered()
            .Select(month =>
            {
                var slice = items.Where(x => x.Date.Year == month.Year && x.Date.Month == month.Month).ToList();
                return new MonthlyPointDto(month.Year, month.Month, FinancialTotals.Income(slice), FinancialTotals.Expenses(slice));
            })
            .ToList();
    }

    private static IReadOnlyList<CategorySliceDto> CategorySlices(IReadOnlyList<MovementSlice> items, IReadOnlyList<Category> categories)
    {
        var expenseItems = items.Where(x => FinancialTotals.IsExpense(x.Kind)).ToList();
        var total = FinancialTotals.Expenses(expenseItems);
        return expenseItems
            .GroupBy(x => x.CategoryId)
            .Select(group =>
            {
                var amount = group.Sum(x => FinancialTotals.SignedExpense(x.Kind, x.Amount));
                var name = group.Key is Guid id ? DisplayName(id, categories) : "Sem categoria";
                var share = total == 0 ? 0 : Math.Round(amount / total * 100m, 1);
                return new CategorySliceDto(group.Key, name, amount, share);
            })
            .Where(x => x.Amount != 0)
            .OrderByDescending(x => x.Amount)
            .ToList();
    }

    private static string DisplayName(Guid categoryId, IReadOnlyList<Category> categories)
    {
        var category = categories.FirstOrDefault(x => x.Id == categoryId);
        if (category is null)
        {
            return "Sem categoria";
        }

        if (category.ParentId is Guid parentId)
        {
            var parent = categories.FirstOrDefault(x => x.Id == parentId);
            return parent is null ? category.Name : $"{parent.Name} / {category.Name}";
        }

        return category.Name;
    }

    private async Task<IReadOnlyList<string>> IndicatorNotesAsync(
        IReadOnlyList<FinancialAccount> accounts,
        CancellationToken cancellationToken)
    {
        var notes = new List<string>();
        if (accounts.Any(x => x.Kind == AccountKind.Investment && x.IsActive))
        {
            notes.Add("Aportes e resgates usam as movimentações importadas. Compra de ativo com saldo já na corretora e rentabilidade da posição ficam para a fase de investimentos.");
        }

        if (await _db.Transactions.AnyAsync(x => !x.IsReversed && (x.Kind == TransactionKind.Other || x.ReviewStatus == ReviewStatus.Pending), cancellationToken))
        {
            notes.Add("Há lançamentos com natureza ou categoria ainda pendente. Receitas, despesas e aportes podem estar incompletos até a revisão.");
        }

        return notes;
    }

    private static decimal? ChangePercent(decimal current, decimal previous)
    {
        if (previous == 0)
        {
            return null;
        }

        return Math.Round((current - previous) / Math.Abs(previous) * 100m, 1);
    }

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
