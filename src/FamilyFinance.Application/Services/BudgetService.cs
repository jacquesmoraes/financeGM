using FamilyFinance.Application.Abstractions;
using FamilyFinance.Application.Common;
using FamilyFinance.Application.Contracts;
using FamilyFinance.Core.Budget;
using FamilyFinance.Core.Entities;
using FamilyFinance.Core.Enums;
using FamilyFinance.Core.Reporting;
using Microsoft.EntityFrameworkCore;

namespace FamilyFinance.Application.Services;

public sealed class BudgetService
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IAuditService _audit;
    private readonly DashboardService _dashboard;
    private readonly DocumentCoverageService _coverage;

    public BudgetService(
        IAppDbContext db,
        ICurrentUser currentUser,
        IAuditService audit,
        DashboardService dashboard,
        DocumentCoverageService coverage)
    {
        _db = db;
        _currentUser = currentUser;
        _audit = audit;
        _dashboard = dashboard;
        _coverage = coverage;
    }

    public async Task<BudgetOverviewDto> GetAsync(string? competenceMonth, CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        var month = NormalizeMonth(competenceMonth);
        var year = int.Parse(month[..4]);
        var monthNumber = int.Parse(month[5..]);
        var budget = await _db.MonthlyBudgets
            .Include(x => x.CategoryLimits)
            .FirstOrDefaultAsync(x => x.CompetenceMonth == month, cancellationToken);
        var annual = await _db.AnnualBudgets.FirstOrDefaultAsync(x => x.Year == year, cancellationToken);
        var categories = await _db.Categories.ToListAsync(cancellationToken);
        var slices = await LoadExpenseSlicesAsync(month, cancellationToken);
        var dashboard = await _dashboard.GetAsync(
            new DashboardFilter(year, monthNumber, null, null, null, null, null, null, null, "Competence"),
            cancellationToken);
        var annualDashboard = await _dashboard.GetAsync(
            new DashboardFilter(year, null, null, null, null, null, null, null, null, "Competence"),
            cancellationToken);

        var realizedExpenses = FinancialTotals.Expenses(slices);
        var categoryRows = BuildCategoryRows(categories, slices, budget);
        var overBudget = categoryRows.Where(x => x.OverBudget).ToList();
        var projected = BudgetMath.ProjectMonthEnd(realizedExpenses, BrazilToday(), year, monthNumber);
        var notes = new List<string>
        {
            "O realizado usa despesas confirmadas da competência. Pagamento de fatura, transferência e investimento ficam de fora.",
            "Limites de categoria e subcategoria só entram depois de você gravar o valor. O sistema não sugere teto sozinho."
        };

        if (budget is null)
        {
            notes.Add("Ainda não há orçamento gravado para esta competência. Informe os limites e salve.");
        }

        notes.Add("O cumprimento das metas de aporte usa os aportes líquidos externos. Bruto e resgates continuam disponíveis no painel.");

        var monthStart = new DateOnly(year, monthNumber, 1);
        var monthEnd = new DateOnly(year, monthNumber, DateTime.DaysInMonth(year, monthNumber));
        var covered = await _coverage.PeriodHasCoverageAsync(monthStart, monthEnd, cancellationToken);
        if (!covered)
        {
            notes.Add("A cobertura documental desta competência ainda não está completa. Um lançamento isolado não comprova o mês.");
        }

        if (dashboard.IndicatorsPartial)
        {
            notes.Add("Os totais desta competência são parciais enquanto houver documentos faltantes, natureza desconhecida ou revisão pendente.");
        }

        string? projectionNote = projected is null
            ? "A projeção de fechamento só aparece no mês corrente, depois de pelo menos 7 dias e com despesa realizada."
            : BrazilToday().Year == year && BrazilToday().Month == monthNumber
                ? "Projeção linear pelo ritmo atual do mês. Não substitui o realizado."
                : "Mês encerrado: a projeção coincide com o realizado.";

        var closedMonths = await _db.MonthlyCloses
            .Where(x => x.Status == MonthlyCloseStatus.Closed && x.CompetenceMonth.StartsWith($"{year:D4}-"))
            .Select(x => x.CompetenceMonth)
            .ToListAsync(cancellationToken);
        var monthClosed = closedMonths.Contains(month);
        var yearClosed = Enumerable.Range(1, 12).All(current => closedMonths.Contains($"{year:D4}-{current:D2}"));

        return new BudgetOverviewDto(
            month,
            year,
            budget is not null || annual?.AnnualContributionTarget is not null,
            dashboard.HasTransactions,
            dashboard.IndicatorsPartial,
            budget?.FamilyExpenseLimit,
            realizedExpenses,
            BudgetMath.Remaining(budget?.FamilyExpenseLimit, realizedExpenses),
            BudgetMath.ConsumedPercent(budget?.FamilyExpenseLimit, realizedExpenses),
            BudgetMath.IsOverBudget(budget?.FamilyExpenseLimit, realizedExpenses),
            projected,
            projectionNote,
            budget?.MonthlyContributionTarget,
            dashboard.Contributions,
            BudgetMath.Remaining(budget?.MonthlyContributionTarget, dashboard.Contributions),
            BudgetMath.ConsumedPercent(budget?.MonthlyContributionTarget, dashboard.Contributions),
            annual?.AnnualContributionTarget,
            annualDashboard.Contributions,
            BudgetMath.Remaining(annual?.AnnualContributionTarget, annualDashboard.Contributions),
            BudgetMath.ConsumedPercent(annual?.AnnualContributionTarget, annualDashboard.Contributions),
            categoryRows,
            overBudget,
            await EvolutionAsync(year, monthNumber, cancellationToken),
            notes,
            monthClosed,
            yearClosed);
    }

    public async Task<BudgetOverviewDto> UpsertAsync(UpsertBudgetRequest request, CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        if (string.IsNullOrWhiteSpace(request.CompetenceMonth))
        {
            throw new ValidationAppException(new Dictionary<string, string[]>
            {
                ["competenceMonth"] = ["Informe a competência no formato AAAA-MM."]
            });
        }

        var month = NormalizeMonth(request.CompetenceMonth);
        var year = int.Parse(month[..4]);
        ValidateAmount(request.FamilyExpenseLimit, "familyExpenseLimit");
        ValidateAmount(request.MonthlyContributionTarget, "monthlyContributionTarget");
        ValidateAmount(request.AnnualContributionTarget, "annualContributionTarget");

        var incomingLimits = request.CategoryLimits ?? [];
        var categories = await _db.Categories.ToDictionaryAsync(x => x.Id, cancellationToken);
        var seen = new HashSet<Guid>();
        foreach (var item in incomingLimits)
        {
            if (item.CategoryId == Guid.Empty || !categories.ContainsKey(item.CategoryId))
            {
                throw new NotFoundException("Categoria não encontrada.");
            }

            if (!seen.Add(item.CategoryId))
            {
                throw new ValidationAppException(new Dictionary<string, string[]>
                {
                    ["categoryLimits"] = ["A mesma categoria não pode ter dois limites."]
                });
            }

            ValidateAmount(item.LimitAmount, "categoryLimits");
        }

        var now = DateTimeOffset.UtcNow;
        var budget = await _db.MonthlyBudgets
            .Include(x => x.CategoryLimits)
            .FirstOrDefaultAsync(x => x.CompetenceMonth == month, cancellationToken);
        if (budget is null)
        {
            budget = new MonthlyBudget
            {
                Id = Guid.NewGuid(),
                WorkspaceId = _currentUser.WorkspaceId!.Value,
                CompetenceMonth = month,
                CreatedAt = now
            };
            _db.MonthlyBudgets.Add(budget);
        }

        budget.FamilyExpenseLimit = request.FamilyExpenseLimit;
        budget.MonthlyContributionTarget = request.MonthlyContributionTarget;
        budget.UpdatedAt = now;

        var incoming = incomingLimits
            .Where(x => x.LimitAmount is > 0)
            .ToDictionary(x => x.CategoryId, x => x.LimitAmount!.Value);
        foreach (var existing in budget.CategoryLimits.ToList())
        {
            if (!incoming.ContainsKey(existing.CategoryId))
            {
                _db.BudgetCategoryLimits.Remove(existing);
            }
        }

        foreach (var (categoryId, limit) in incoming)
        {
            var current = budget.CategoryLimits.FirstOrDefault(x => x.CategoryId == categoryId);
            if (current is null)
            {
                _db.BudgetCategoryLimits.Add(new BudgetCategoryLimit
                {
                    Id = Guid.NewGuid(),
                    WorkspaceId = budget.WorkspaceId,
                    MonthlyBudgetId = budget.Id,
                    CategoryId = categoryId,
                    LimitAmount = limit,
                    CreatedAt = now,
                    UpdatedAt = now
                });
            }
            else
            {
                current.LimitAmount = limit;
                current.UpdatedAt = now;
            }
        }

        var annual = await _db.AnnualBudgets.FirstOrDefaultAsync(x => x.Year == year, cancellationToken);
        if (annual is null)
        {
            annual = new AnnualBudget
            {
                Id = Guid.NewGuid(),
                WorkspaceId = budget.WorkspaceId,
                Year = year,
                CreatedAt = now
            };
            _db.AnnualBudgets.Add(annual);
        }

        annual.AnnualContributionTarget = request.AnnualContributionTarget;
        annual.UpdatedAt = now;

        await _db.SaveChangesAsync(cancellationToken);
        await _audit.WriteAsync("budget.saved", nameof(MonthlyBudget), budget.Id, cancellationToken);
        return await GetAsync(month, cancellationToken);
    }

    public async Task<BudgetReportSectionDto> GetReportSectionAsync(int year, int? month, CancellationToken cancellationToken)
    {
        if (month is int selectedMonth)
        {
            var overview = await GetAsync($"{year:D4}-{selectedMonth:D2}", cancellationToken);
            return ToReportSection(overview);
        }

        var annual = await _db.AnnualBudgets.FirstOrDefaultAsync(x => x.Year == year, cancellationToken);
        var months = await _db.MonthlyBudgets.Where(x => x.CompetenceMonth.StartsWith($"{year:D4}-")).ToListAsync(cancellationToken);
        var planned = months.Where(x => x.FamilyExpenseLimit is not null).Sum(x => x.FamilyExpenseLimit!.Value);
        var hasPlanned = months.Any(x => x.FamilyExpenseLimit is not null) || annual?.AnnualContributionTarget is not null;
        var dashboard = await _dashboard.GetAsync(
            new DashboardFilter(year, null, null, null, null, null, null, null, null, "Competence"),
            cancellationToken);
        if (!hasPlanned)
        {
            return new BudgetReportSectionDto(
                false,
                "Ainda não há orçamento gravado para este ano.",
                null,
                dashboard.Expenses,
                null,
                null,
                null,
                dashboard.Contributions,
                null,
                dashboard.Contributions);
        }

        return new BudgetReportSectionDto(
            true,
            "O relatório anual soma os limites mensais gravados e os aportes líquidos externos do ano.",
            months.Any(x => x.FamilyExpenseLimit is not null) ? planned : null,
            dashboard.Expenses,
            months.Any(x => x.FamilyExpenseLimit is not null) ? planned - dashboard.Expenses : null,
            BudgetMath.ConsumedPercent(months.Any(x => x.FamilyExpenseLimit is not null) ? planned : null, dashboard.Expenses),
            null,
            dashboard.Contributions,
            annual?.AnnualContributionTarget,
            dashboard.Contributions);
    }

    private static BudgetReportSectionDto ToReportSection(BudgetOverviewDto overview) =>
        new(
            overview.HasBudget,
            overview.HasBudget
                ? "Planejado versus realizado da competência, com aportes líquidos externos."
                : "Ainda não há orçamento gravado para este período.",
            overview.FamilyExpenseLimit,
            overview.RealizedExpenses,
            overview.RemainingExpenses,
            overview.ExpenseConsumedPercent,
            overview.MonthlyContributionTarget,
            overview.RealizedContributions,
            overview.AnnualContributionTarget,
            overview.RealizedAnnualContributions);

    private async Task<IReadOnlyList<BudgetMonthPointDto>> EvolutionAsync(int year, int month, CancellationToken cancellationToken)
    {
        var points = new List<BudgetMonthPointDto>();
        var cursor = new DateOnly(year, month, 1).AddMonths(-5);
        for (var index = 0; index < 6; index++)
        {
            var competence = $"{cursor.Year:D4}-{cursor.Month:D2}";
            var budget = await _db.MonthlyBudgets.FirstOrDefaultAsync(x => x.CompetenceMonth == competence, cancellationToken);
            var dashboard = await _dashboard.GetAsync(
                new DashboardFilter(cursor.Year, cursor.Month, null, null, null, null, null, null, null, "Competence"),
                cancellationToken);
            points.Add(new BudgetMonthPointDto(
                competence,
                budget?.FamilyExpenseLimit,
                dashboard.Expenses,
                dashboard.Contributions));
            cursor = cursor.AddMonths(1);
        }

        return points;
    }

    private async Task<List<MovementSlice>> LoadExpenseSlicesAsync(string competenceMonth, CancellationToken cancellationToken)
    {
        var accounts = await _db.Accounts.ToListAsync(cancellationToken);
        var cards = await _db.CreditCards.ToListAsync(cancellationToken);
        var query = TransactionQuery.Apply(
            _db.Transactions,
            new TransactionFilter(null, null, null, null, null, null, null, null, null, null, competenceMonth, "Expense"),
            accounts,
            cards);
        var items = await query.ToListAsync(cancellationToken);
        return items.Select(TransactionQuery.ToSlice).ToList();
    }

    private static IReadOnlyList<BudgetCategoryStatusDto> BuildCategoryRows(
        IReadOnlyList<Category> categories,
        IReadOnlyList<MovementSlice> slices,
        MonthlyBudget? budget)
    {
        var limits = budget?.CategoryLimits.ToDictionary(x => x.CategoryId, x => x.LimitAmount) ?? [];
        var rows = new List<BudgetCategoryStatusDto>();
        foreach (var category in categories.OrderBy(x => x.ParentId.HasValue).ThenBy(x => x.Name))
        {
            var realized = RealizedFor(category, categories, slices);
            limits.TryGetValue(category.Id, out var planned);
            decimal? plannedValue = limits.ContainsKey(category.Id) ? planned : null;
            if (!category.IsActive && plannedValue is null && realized == 0)
            {
                continue;
            }

            var parent = category.ParentId is Guid parentId ? categories.FirstOrDefault(x => x.Id == parentId) : null;
            rows.Add(new BudgetCategoryStatusDto(
                category.Id,
                category.ParentId,
                category.Name,
                parent is null ? category.Name : $"{parent.Name} / {category.Name}",
                plannedValue,
                realized,
                BudgetMath.Remaining(plannedValue, realized),
                BudgetMath.ConsumedPercent(plannedValue, realized),
                BudgetMath.IsOverBudget(plannedValue, realized)));
        }

        var uncategorized = slices.Where(x => x.CategoryId is null).Sum(x => FinancialTotals.SignedExpense(x.Kind, x.Amount));
        if (uncategorized != 0)
        {
            rows.Add(new BudgetCategoryStatusDto(
                Guid.Empty,
                null,
                "Sem categoria",
                "Sem categoria",
                null,
                uncategorized,
                null,
                null,
                false));
        }

        return rows;
    }

    private static decimal RealizedFor(Category category, IReadOnlyList<Category> categories, IReadOnlyList<MovementSlice> slices)
    {
        if (category.ParentId is null)
        {
            var childIds = categories.Where(x => x.ParentId == category.Id).Select(x => x.Id).ToHashSet();
            return slices
                .Where(x => x.CategoryId == category.Id || (x.CategoryId is Guid id && childIds.Contains(id)))
                .Sum(x => FinancialTotals.SignedExpense(x.Kind, x.Amount));
        }

        return slices.Where(x => x.CategoryId == category.Id).Sum(x => FinancialTotals.SignedExpense(x.Kind, x.Amount));
    }

    private static void ValidateAmount(decimal? value, string field)
    {
        if (value is < 0)
        {
            throw new ValidationAppException(new Dictionary<string, string[]>
            {
                [field] = ["O valor não pode ser negativo."]
            });
        }
    }

    private static string NormalizeMonth(string? competenceMonth)
    {
        var today = BrazilToday();
        var month = string.IsNullOrWhiteSpace(competenceMonth)
            ? $"{today.Year:D4}-{today.Month:D2}"
            : competenceMonth.Trim();
        if (month.Length != 7 || month[4] != '-' || !int.TryParse(month[..4], out _) || !int.TryParse(month[5..], out var parsed) || parsed is < 1 or > 12)
        {
            throw new ValidationAppException(new Dictionary<string, string[]>
            {
                ["competenceMonth"] = ["Informe a competência no formato AAAA-MM."]
            });
        }

        return month;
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
