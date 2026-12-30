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
    private readonly MonthlyCloseService _monthlyClose;

    public DashboardService(
        IAppDbContext db,
        ICurrentUser currentUser,
        TransactionService transactions,
        InvoiceService invoices,
        MonthlyCloseService monthlyClose)
    {
        _db = db;
        _currentUser = currentUser;
        _transactions = transactions;
        _invoices = invoices;
        _monthlyClose = monthlyClose;
    }

    public async Task<DashboardDto> GetAsync(DashboardFilter filter, CancellationToken cancellationToken)
    {
        EnsureWorkspace();

        var today = BrazilToday();
        var period = PeriodRange.Resolve(filter.Year, filter.Month, filter.From, filter.To, today);
        var previous = period.Previous();
        var explicitDateRange = filter.From is not null && filter.To is not null;
        var useCompetence = !explicitDateRange && !IsCashView(filter.View);
        var view = useCompetence ? "Competence" : "Cash";
        var dateBasis = useCompetence ? "CompetenceMonth" : "TransactionDate";
        var accounts = await _db.Accounts.ToListAsync(cancellationToken);
        var cards = await _db.CreditCards.ToListAsync(cancellationToken);
        var categories = await _db.Categories.ToListAsync(cancellationToken);

        var currentItems = await LoadPeriodSlicesAsync(period, filter, useCompetence, accounts, cards, cancellationToken);
        var previousItems = await LoadPeriodSlicesAsync(previous, filter, useCompetence, accounts, cards, cancellationToken);
        var cashItems = await LoadDateSlicesAsync(period, filter, accounts, cards, cancellationToken);
        var historyStart = new DateOnly(period.From.Year, period.From.Month, 1).AddMonths(-5);
        var history = new PeriodRange(historyStart, period.To);
        var historyItems = await LoadPeriodSlicesAsync(history, filter, useCompetence, accounts, cards, cancellationToken);

        var income = FinancialTotals.Income(currentItems);
        var expenses = FinancialTotals.Expenses(currentItems);
        var previousIncome = FinancialTotals.Income(previousItems);
        var previousExpenses = FinancialTotals.Expenses(previousItems);
        var pending = await CountPendingAsync(period, filter, useCompetence, accounts, cards, cancellationToken);
        var unknownNature = currentItems.Count(x => x.Kind == TransactionKind.Other);
        var contributions = await CalculateContributionsAsync(period, filter, useCompetence, accounts, cards, cancellationToken);
        var hasTransactions = await _db.Transactions.AnyAsync(x => !x.IsReversed, cancellationToken);
        var balances = await ResolveBalancesAsync(period, filter, accounts, today, cancellationToken);
        var invoiceMonths = period.MonthsCovered().Select(month => $"{month.Year:D4}-{month.Month:D2}").ToList();
        var invoiceApplies = _invoices.InvoiceTotalApplies(filter) && useCompetence && period.CoversWholeMonths;
        var invoiceTotal = invoiceApplies
            ? await _invoices.InvoiceTotalAsync(invoiceMonths, filter, cancellationToken)
            : 0m;
        var futureCommitment = await _invoices.FutureCommitmentAsync(filter, cancellationToken);
        var currentCoverage = await HasCoverageAsync(period, filter, useCompetence, currentItems, cancellationToken);
        var previousCoverage = await HasCoverageAsync(previous, filter, useCompetence, previousItems, cancellationToken);
        var missingDocuments = useCompetence && period.IsSingleFullMonth
            ? await CountMissingDocumentsAsync(period.FromCompetence, filter, cancellationToken)
            : 0;
        var partial = pending > 0 || unknownNature > 0 || missingDocuments > 0 || contributions.IsPartial;
        var comparable = currentCoverage && previousCoverage;
        decimal? incomeChange = comparable ? ChangePercent(income, previousIncome) : null;
        decimal? expenseChange = comparable ? ChangePercent(expenses, previousExpenses) : null;
        string? comparisonNote = comparable
            ? null
            : previousCoverage
                ? "O período atual ainda não tem cobertura suficiente para comparar."
                : "O período anterior não tem documentos suficientes. A ausência de lançamentos não é tratada como despesa zero.";

        return new DashboardDto(
            period.From,
            period.To,
            income,
            expenses,
            income - expenses,
            contributions.Net,
            contributions.Gross,
            contributions.ExternalRedemptions,
            contributions.IsPartial,
            contributions.PendingCount,
            FinancialTotals.CardExpenses(currentItems),
            invoiceTotal,
            futureCommitment,
            balances.DeclaredClosing,
            balances.AccountsWithClosing,
            pending,
            currentItems.Count,
            hasTransactions,
            new PeriodComparisonDto(
                previous.From,
                previous.To,
                previousCoverage ? previousIncome : 0m,
                previousCoverage ? previousExpenses : 0m,
                previousCoverage ? previousIncome - previousExpenses : 0m,
                incomeChange,
                expenseChange,
                previousCoverage,
                comparable,
                comparisonNote),
            MonthlySeries(history, historyItems, useCompetence),
            CategorySlices(currentItems, categories),
            await IndicatorNotesAsync(accounts, filter, useCompetence, invoiceApplies, partial, contributions, balances, cancellationToken),
            view,
            dateBasis,
            FinancialTotals.AccountCashInflow(cashItems),
            FinancialTotals.AccountCashOutflow(cashItems),
            FinancialTotals.AccountCashMovement(cashItems),
            balances.DeclaredClosing,
            balances.BankAvailable,
            balances.ReferenceDate,
            balances.Kind,
            balances.AccountsWithAvailable,
            partial,
            unknownNature,
            missingDocuments,
            invoiceApplies,
            true,
            PeriodLabel(period, useCompetence, explicitDateRange));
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
        var previousCoverage = previous.Count > 0;
        var pending = await CountCompetencePendingAsync(month, filter, accounts, cards, cancellationToken);
        var missingDocuments = await CountMissingDocumentsAsync(month, filter, cancellationToken);
        var unknownNature = await CountCompetenceUnknownAsync(month, filter, accounts, cards, cancellationToken);
        var partial = pending > 0 || missingDocuments > 0 || unknownNature > 0;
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
        var notes = new List<string>();
        if (partial)
        {
            notes.Add("Os totais desta competência são parciais enquanto houver documentos faltantes, natureza desconhecida ou revisão pendente.");
        }

        if (!previousCoverage)
        {
            notes.Add("O mês anterior não tem documentos suficientes. A ausência de lançamentos não é tratada como despesa zero.");
        }

        return new ExpensesAnalysisDto(
            month,
            total,
            previousCoverage ? previousTotal : 0m,
            previousCoverage ? ChangePercent(total, previousTotal) : null,
            await _db.Transactions.AnyAsync(x => !x.IsReversed, cancellationToken),
            CategorySlices(current, categories),
            items,
            previousCoverage,
            partial,
            notes);
    }

    private async Task<ExternalContributionResult> CalculateContributionsAsync(
        PeriodRange period,
        DashboardFilter filter,
        bool useCompetence,
        IReadOnlyList<FinancialAccount> accounts,
        IReadOnlyList<CreditCard> cards,
        CancellationToken cancellationToken)
    {
        if (filter.CreditCardId is not null)
        {
            return new ExternalContributionResult(0, 0, 0, false, 0, new HashSet<Guid>(), new HashSet<Guid>(), new HashSet<Guid>());
        }

        var queryFilter = useCompetence
            ? new TransactionFilter(
                null,
                null,
                filter.AccountId,
                null,
                null,
                null,
                filter.CategoryId,
                filter.InstitutionId,
                filter.HolderUserId,
                null,
                null,
                null,
                period.FromCompetence,
                period.ToCompetence)
            : new TransactionFilter(
                period.From,
                period.To,
                filter.AccountId,
                null,
                null,
                null,
                filter.CategoryId,
                filter.InstitutionId,
                filter.HolderUserId);
        var periodTransactions = await TransactionQuery.Apply(_db.Transactions, queryFilter, accounts, cards)
            .Where(x => x.AccountId != null)
            .ToListAsync(cancellationToken);
        var periodIds = periodTransactions.Select(x => x.Id).ToHashSet();
        var links = await _db.TransactionReconciliations
            .Where(x => x.Status == ReconciliationStatus.Confirmed && x.Kind == ReconciliationKind.InternalTransfer)
            .Where(x => periodIds.Contains(x.LeftTransactionId) || periodIds.Contains(x.RightTransactionId))
            .ToListAsync(cancellationToken);
        var relatedIds = links
            .SelectMany(x => new[] { x.LeftTransactionId, x.RightTransactionId })
            .Where(id => !periodIds.Contains(id))
            .Distinct()
            .ToList();
        var related = relatedIds.Count == 0
            ? []
            : await _db.Transactions.Where(x => relatedIds.Contains(x.Id) && !x.IsReversed).ToListAsync(cancellationToken);
        var accountMap = accounts.ToDictionary(x => x.Id);
        var movements = periodTransactions.Concat(related).Select(x => ContributionReviewService.ToMovement(x, accountMap)).ToList();
        return ExternalContributionCalculator.Calculate(
            movements,
            links.Select(x => new ContributionLink(x.LeftTransactionId, x.RightTransactionId, x.Kind, x.Status, x.Amount)).ToList());
    }

    private async Task<List<MovementSlice>> LoadPeriodSlicesAsync(
        PeriodRange period,
        DashboardFilter filter,
        bool useCompetence,
        IReadOnlyList<FinancialAccount> accounts,
        IReadOnlyList<CreditCard> cards,
        CancellationToken cancellationToken)
    {
        var queryFilter = useCompetence
            ? new TransactionFilter(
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
                null,
                null,
                period.FromCompetence,
                period.ToCompetence)
            : new TransactionFilter(
                period.From,
                period.To,
                filter.AccountId,
                filter.CreditCardId,
                null,
                null,
                filter.CategoryId,
                filter.InstitutionId,
                filter.HolderUserId);
        var query = TransactionQuery.Apply(_db.Transactions, queryFilter, accounts, cards);
        var items = await query.ToListAsync(cancellationToken);
        return items.Select(TransactionQuery.ToSlice).ToList();
    }

    private async Task<List<MovementSlice>> LoadDateSlicesAsync(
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
        bool useCompetence,
        IReadOnlyList<FinancialAccount> accounts,
        IReadOnlyList<CreditCard> cards,
        CancellationToken cancellationToken)
    {
        var queryFilter = useCompetence
            ? new TransactionFilter(null, null, filter.AccountId, filter.CreditCardId, null, true, filter.CategoryId, filter.InstitutionId, filter.HolderUserId, null, null, null, period.FromCompetence, period.ToCompetence)
            : new TransactionFilter(period.From, period.To, filter.AccountId, filter.CreditCardId, null, true, filter.CategoryId, filter.InstitutionId, filter.HolderUserId);
        var query = TransactionQuery.Apply(_db.Transactions, queryFilter, accounts, cards);
        return await query.CountAsync(cancellationToken);
    }

    private async Task<int> CountCompetenceUnknownAsync(
        string competenceMonth,
        DashboardFilter filter,
        IReadOnlyList<FinancialAccount> accounts,
        IReadOnlyList<CreditCard> cards,
        CancellationToken cancellationToken)
    {
        var query = TransactionQuery.Apply(
            _db.Transactions,
            new TransactionFilter(null, null, filter.AccountId, filter.CreditCardId, TransactionKind.Other, null, filter.CategoryId, filter.InstitutionId, filter.HolderUserId, null, competenceMonth),
            accounts,
            cards);
        return await query.CountAsync(cancellationToken);
    }

    private async Task<int> CountCompetencePendingAsync(
        string competenceMonth,
        DashboardFilter filter,
        IReadOnlyList<FinancialAccount> accounts,
        IReadOnlyList<CreditCard> cards,
        CancellationToken cancellationToken)
    {
        var query = TransactionQuery.Apply(
            _db.Transactions,
            new TransactionFilter(null, null, filter.AccountId, filter.CreditCardId, null, true, filter.CategoryId, filter.InstitutionId, filter.HolderUserId, null, competenceMonth),
            accounts,
            cards);
        return await query.CountAsync(cancellationToken);
    }

    private async Task<bool> HasCoverageAsync(
        PeriodRange period,
        DashboardFilter filter,
        bool useCompetence,
        IReadOnlyList<MovementSlice> items,
        CancellationToken cancellationToken)
    {
        if (items.Count > 0)
        {
            return true;
        }

        var confirmedBatchIds = await _db.ImportBatches
            .Where(x => x.Status == ImportBatchStatus.Confirmed)
            .Select(x => x.Id)
            .ToListAsync(cancellationToken);
        var documents = await _db.ImportedDocuments
            .Where(x => confirmedBatchIds.Contains(x.ImportBatchId))
            .ToListAsync(cancellationToken);
        if (filter.AccountId is Guid accountId)
        {
            documents = documents.Where(x => x.AccountId == accountId).ToList();
        }

        if (filter.CreditCardId is Guid cardId)
        {
            documents = documents.Where(x => x.CreditCardId == cardId).ToList();
        }

        if (filter.InstitutionId is Guid institutionId)
        {
            documents = documents.Where(x => x.InstitutionId == institutionId).ToList();
        }

        return documents.Any(document =>
        {
            var date = document.ClosingBalanceDate;
            if (date is DateOnly closing)
            {
                return closing >= period.From && closing <= period.To
                    || (useCompetence && closing.ToString("yyyy-MM").CompareTo(period.FromCompetence) >= 0
                        && closing.ToString("yyyy-MM").CompareTo(period.ToCompetence) <= 0);
            }

            return false;
        });
    }

    private async Task<int> CountMissingDocumentsAsync(
        string competenceMonth,
        DashboardFilter filter,
        CancellationToken cancellationToken)
    {
        var close = await _monthlyClose.GetAsync(competenceMonth, cancellationToken);
        var accounts = await _db.Accounts.ToListAsync(cancellationToken);
        var cards = await _db.CreditCards.ToListAsync(cancellationToken);
        return close.ExpectedDocuments.Count(document =>
            !document.Imported
            && (filter.AccountId is null || document.AccountId == filter.AccountId)
            && (filter.CreditCardId is null || document.CreditCardId == filter.CreditCardId)
            && (filter.InstitutionId is null || document.InstitutionId == filter.InstitutionId)
            && MatchesHolder(document, filter.HolderUserId, accounts, cards));
    }

    private static bool MatchesHolder(
        ExpectedDocumentDto document,
        Guid? holderUserId,
        IReadOnlyList<FinancialAccount> accounts,
        IReadOnlyList<CreditCard> cards)
    {
        if (holderUserId is not Guid holderId)
        {
            return true;
        }

        if (document.AccountId is Guid accountId)
        {
            var account = accounts.FirstOrDefault(x => x.Id == accountId);
            return account is not null && (account.Ownership == AccountOwnership.Joint || account.OwnerUserId == holderId);
        }

        if (document.CreditCardId is Guid cardId)
        {
            return cards.Any(x => x.Id == cardId && x.HolderUserId == holderId);
        }

        return false;
    }

    private async Task<BalanceSnapshot> ResolveBalancesAsync(
        PeriodRange period,
        DashboardFilter filter,
        IReadOnlyList<FinancialAccount> accounts,
        DateOnly today,
        CancellationToken cancellationToken)
    {
        if (filter.CreditCardId is not null)
        {
            return BalanceSnapshot.Unavailable;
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
        var asOf = period.To < today ? period.To : today;
        var documents = await _db.ImportedDocuments
            .Where(x => confirmedBatchIds.Contains(x.ImportBatchId)
                && x.AccountId != null
                && eligibleIds.Contains(x.AccountId.Value)
                && x.ClosingBalanceDate != null
                && x.ClosingBalanceDate <= asOf
                && (x.ClosingBalance != null || x.AvailableBalance != null))
            .ToListAsync(cancellationToken);

        var latest = documents
            .GroupBy(x => x.AccountId!.Value)
            .Select(group => group
                .OrderByDescending(x => x.ClosingBalanceDate)
                .ThenByDescending(x => x.CreatedAt)
                .First())
            .ToList();

        var closingDocs = latest.Where(x => x.ClosingBalance is not null).ToList();
        var availableDocs = latest.Where(x => x.AvailableBalance is not null).ToList();
        if (closingDocs.Count == 0 && availableDocs.Count == 0)
        {
            return BalanceSnapshot.Unavailable;
        }

        var reference = latest
            .Select(x => x.ClosingBalanceDate)
            .Where(x => x is not null)
            .Min();
        var kind = asOf >= today || period.To >= today ? "Current" : "Historical";
        return new BalanceSnapshot(
            closingDocs.Count == 0 ? null : closingDocs.Sum(x => x.ClosingBalance!.Value),
            availableDocs.Count == 0 ? null : availableDocs.Sum(x => x.AvailableBalance!.Value),
            reference,
            kind,
            closingDocs.Count,
            availableDocs.Count);
    }

    private static IReadOnlyList<MonthlyPointDto> MonthlySeries(
        PeriodRange history,
        IReadOnlyList<MovementSlice> items,
        bool useCompetence)
    {
        return history.MonthsCovered()
            .Select(month =>
            {
                var key = $"{month.Year:D4}-{month.Month:D2}";
                var slice = useCompetence
                    ? items.Where(x => x.CompetenceMonth == key).ToList()
                    : items.Where(x => x.Date.Year == month.Year && x.Date.Month == month.Month).ToList();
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
        DashboardFilter filter,
        bool useCompetence,
        bool invoiceApplies,
        bool partial,
        ExternalContributionResult contributions,
        BalanceSnapshot balances,
        CancellationToken cancellationToken)
    {
        var notes = new List<string>
        {
            useCompetence
                ? "Receitas, despesas, resultado, categorias e o gráfico mensal usam a competência gravada. A data original da compra permanece no lançamento."
                : "Este recorte usa a data original do lançamento. Um intervalo de datas não inclui o mês inteiro da fatura.",
            "A movimentação de caixa soma entradas e saídas confirmadas nas contas, inclusive pagamento de fatura, e não substitui o resultado por competência.",
            "O comprometimento futuro é a posição atual das parcelas projetadas dos cartões filtrados, independente do período escolhido."
        };

        if (!invoiceApplies)
        {
            notes.Add(filter.AccountId is not null
                ? "O total das faturas não se aplica ao filtro de conta."
                : useCompetence
                    ? "O total das faturas segue a competência da fatura e só é somado quando o período cobre meses inteiros."
                    : "O total das faturas segue a competência da fatura. Nesta visão pela data do lançamento o total não é somado.");
        }

        if (filter.CategoryId is not null)
        {
            notes.Add("O filtro de categoria vale para receitas, despesas e gráficos. Totais de fatura e saldos de conta não são recortados por categoria.");
        }

        if (partial)
        {
            notes.Add("Os indicadores deste período são parciais: há documentos faltantes, natureza desconhecida ou revisão pendente.");
        }

        if (balances.Kind == "Unavailable")
        {
            notes.Add("Não há saldo declarado com data de referência até o fim do período. Um saldo posterior não é usado no lugar.");
        }
        else if (balances.ReferenceDate is DateOnly reference)
        {
            notes.Add($"O saldo usa a data de referência {reference:dd/MM/yyyy}.");
        }

        notes.Add("Aportes líquidos usam dinheiro novo destinado às contas de investimento menos os resgates externos. Aplicações, resgates para o saldo da corretora, rendimentos e transferências entre contas de investimento não entram como novo aporte.");

        if (contributions.IsPartial)
        {
            notes.Add("O indicador de aportes está parcial: há lançamentos sem informação suficiente para distinguir aporte externo, resgate ou movimento interno. Essas pendências ficam disponíveis para revisão.");
        }

        if (accounts.Any(x => x.Kind == AccountKind.Investment && x.IsActive))
        {
            notes.Add("Compra de ativo com saldo já na corretora e rentabilidade da posição ficam para a fase de investimentos.");
        }

        await Task.CompletedTask;
        return notes;
    }

    private static string PeriodLabel(PeriodRange period, bool useCompetence, bool explicitDateRange)
    {
        if (explicitDateRange)
        {
            return $"Intervalo de {period.From:dd/MM/yyyy} a {period.To:dd/MM/yyyy} pela data do lançamento";
        }

        if (period.IsSingleFullMonth)
        {
            return useCompetence
                ? $"Competência {period.FromCompetence}"
                : $"Caixa de {period.From:MM/yyyy}";
        }

        return useCompetence
            ? $"Competências de {period.FromCompetence} a {period.ToCompetence}"
            : $"Caixa de {period.From:dd/MM/yyyy} a {period.To:dd/MM/yyyy}";
    }

    private static bool IsCashView(string? view) =>
        string.Equals(view, "Cash", StringComparison.OrdinalIgnoreCase);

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

    private sealed record BalanceSnapshot(
        decimal? DeclaredClosing,
        decimal? BankAvailable,
        DateOnly? ReferenceDate,
        string Kind,
        int AccountsWithClosing,
        int AccountsWithAvailable)
    {
        public static BalanceSnapshot Unavailable { get; } = new(null, null, null, "Unavailable", 0, 0);
    }
}
