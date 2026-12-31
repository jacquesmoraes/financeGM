using FamilyFinance.Application.Abstractions;
using FamilyFinance.Application.Common;
using FamilyFinance.Application.Contracts;
using FamilyFinance.Core.Entities;
using FamilyFinance.Core.Enums;
using FamilyFinance.Core.Goals;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace FamilyFinance.Application.Services;

public sealed class GoalService
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IAuditService _audit;
    private readonly DashboardService _dashboard;
    private readonly NetWorthService _netWorth;
    private readonly DocumentCoverageService _coverage;
    private readonly IValidator<UpsertGoalRequest> _goalValidator;
    private readonly IValidator<UpsertGoalProgressRequest> _progressValidator;

    public GoalService(
        IAppDbContext db,
        ICurrentUser currentUser,
        IAuditService audit,
        DashboardService dashboard,
        NetWorthService netWorth,
        DocumentCoverageService coverage,
        IValidator<UpsertGoalRequest> goalValidator,
        IValidator<UpsertGoalProgressRequest> progressValidator)
    {
        _db = db;
        _currentUser = currentUser;
        _audit = audit;
        _dashboard = dashboard;
        _netWorth = netWorth;
        _coverage = coverage;
        _goalValidator = goalValidator;
        _progressValidator = progressValidator;
    }

    public async Task<GoalOverviewDto> GetAsync(int? year, int? month, CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        var today = BrazilToday();
        var selectedYear = year ?? today.Year;
        var selectedMonth = month ?? (selectedYear == today.Year ? today.Month : 12);
        ValidateYearMonth(selectedYear, selectedMonth);

        var goals = await _db.FinancialGoals
            .Include(x => x.ProgressEntries)
            .Where(x => x.Year == selectedYear)
            .OrderBy(x => x.Name)
            .ToListAsync(cancellationToken);
        var assets = await _db.PatrimonialAssets.ToDictionaryAsync(x => x.Id, x => x.Name, cancellationToken);
        var liabilities = await _db.Liabilities.ToDictionaryAsync(x => x.Id, x => x.Name, cancellationToken);
        var monthDashboard = await _dashboard.GetAsync(
            new DashboardFilter(selectedYear, selectedMonth, null, null, null, null, null, null, null, "Competence"),
            cancellationToken);
        var asOf = new DateOnly(selectedYear, selectedMonth, DateTime.DaysInMonth(selectedYear, selectedMonth));
        if (asOf > today)
        {
            asOf = today;
        }

        var netWorth = await _netWorth.GetAsync(asOf, cancellationToken);
        var monthStart = new DateOnly(selectedYear, selectedMonth, 1);
        var monthEnd = new DateOnly(selectedYear, selectedMonth, DateTime.DaysInMonth(selectedYear, selectedMonth));
        var monthCovered = await _coverage.PeriodHasCoverageAsync(monthStart, monthEnd, cancellationToken);
        var yearCovered = await _coverage.PeriodHasCoverageAsync(new DateOnly(selectedYear, 1, 1), new DateOnly(selectedYear, 12, 31), cancellationToken);
        var yearToDateEnd = asOf < monthStart ? monthStart : asOf;
        var yearToDateCovered = await _coverage.PeriodHasCoverageAsync(new DateOnly(selectedYear, 1, 1), yearToDateEnd, cancellationToken);
        var yearToDateContributions = await SumContributionsAsync(selectedYear, selectedMonth, cancellationToken);
        var closedMonths = await _db.MonthlyCloses
            .Where(x => x.Status == MonthlyCloseStatus.Closed && x.CompetenceMonth.StartsWith($"{selectedYear:D4}-"))
            .Select(x => x.CompetenceMonth)
            .ToListAsync(cancellationToken);
        var monthClosed = closedMonths.Contains($"{selectedYear:D4}-{selectedMonth:D2}");
        var yearClosed = Enumerable.Range(1, 12).All(month => closedMonths.Contains($"{selectedYear:D4}-{month:D2}"));
        var items = goals.Select(goal => ToDto(goal, selectedMonth, asOf, today, monthDashboard, yearToDateContributions, netWorth, assets, liabilities, monthCovered, yearToDateCovered, yearCovered, monthClosed, yearClosed)).ToList();
        var active = items.Where(x => x.IsActive && x.Status != GoalStatus.Cancelled).ToList();
        var notes = new List<string>
        {
            "As metas só existem depois de cadastradas. O sistema não sugere valores iniciais.",
            "A reserva de emergência só recebe valor depois da sua confirmação.",
            "O acompanhamento automático usa despesas, aportes, patrimônio e passivos já confirmados. O restante fica no acompanhamento manual.",
            "Meta de despesa ou aporte só fica atingida depois da cobertura e do fechamento do período. Até lá, o estado pode ser sem dados, dentro da meta até o momento ou ultrapassada."
        };
        if (items.Count == 0)
        {
            notes.Add("Ainda não há meta cadastrada para este ano.");
        }

        if (monthDashboard.IndicatorsPartial)
        {
            notes.Add("Os totais automáticos desta competência são parciais enquanto houver documentos faltantes, natureza desconhecida ou revisão pendente.");
        }

        return new GoalOverviewDto(
            selectedYear,
            selectedMonth,
            items.Count > 0,
            active.Count,
            active.Count(x => x.Met),
            active.Count(x => x.Automatic),
            items,
            notes);
    }

    public async Task<GoalsReportSectionDto> GetReportSectionAsync(int year, int? month, CancellationToken cancellationToken)
    {
        var overview = await GetAsync(year, month, cancellationToken);
        if (!overview.HasGoals)
        {
            return new GoalsReportSectionDto(
                false,
                "Ainda não há meta cadastrada para este período.",
                0,
                0,
                []);
        }

        return new GoalsReportSectionDto(
            true,
            "O progresso automático usa os mesmos totais da visão geral. Metas qualitativas e recorrentes usam o acompanhamento manual.",
            overview.ActiveCount,
            overview.CompletedCount,
            overview.Goals.Where(x => x.IsActive).ToList());
    }

    public async Task<GoalDto> CreateAsync(UpsertGoalRequest request, CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        await ValidationHelper.ValidateAsync(_goalValidator, request, cancellationToken);
        await EnsureLinksAsync(request, cancellationToken);
        EnsureTargetRules(request);
        EnsureManualStatusRules(request);
        var now = DateTimeOffset.UtcNow;
        var entity = new FinancialGoal
        {
            Id = Guid.NewGuid(),
            WorkspaceId = _currentUser.WorkspaceId!.Value,
            CreatedAt = now
        };
        Apply(entity, request, now);
        _db.FinancialGoals.Add(entity);
        await _db.SaveChangesAsync(cancellationToken);
        await _audit.WriteAsync("goal.created", nameof(FinancialGoal), entity.Id, cancellationToken);
        return (await GetAsync(entity.Year, null, cancellationToken)).Goals.First(x => x.Id == entity.Id);
    }

    public async Task<GoalDto> UpdateAsync(Guid id, UpsertGoalRequest request, CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        await ValidationHelper.ValidateAsync(_goalValidator, request, cancellationToken);
        await EnsureLinksAsync(request, cancellationToken);
        EnsureTargetRules(request);
        EnsureManualStatusRules(request);
        var entity = await _db.FinancialGoals.FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
            ?? throw new NotFoundException("Meta não encontrada.");
        Apply(entity, request, DateTimeOffset.UtcNow);
        await _db.SaveChangesAsync(cancellationToken);
        await _audit.WriteAsync("goal.updated", nameof(FinancialGoal), entity.Id, cancellationToken);
        return (await GetAsync(entity.Year, null, cancellationToken)).Goals.First(x => x.Id == entity.Id);
    }

    public async Task<GoalDto> AddProgressAsync(Guid id, UpsertGoalProgressRequest request, CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        await ValidationHelper.ValidateAsync(_progressValidator, request, cancellationToken);
        var entity = await _db.FinancialGoals.Include(x => x.ProgressEntries).FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
            ?? throw new NotFoundException("Meta não encontrada.");
        if (request.Completed && IsAutomatic(entity.Metric))
        {
            throw new ValidationAppException(new Dictionary<string, string[]>
            {
                ["completed"] = ["Meta automática só fica concluída com cobertura e fechamento do período."]
            });
        }

        var now = DateTimeOffset.UtcNow;
        var existing = entity.ProgressEntries.FirstOrDefault(x => x.ReferenceDate == request.ReferenceDate);
        if (existing is null)
        {
            _db.GoalProgressEntries.Add(new GoalProgress
            {
                Id = Guid.NewGuid(),
                WorkspaceId = entity.WorkspaceId,
                GoalId = entity.Id,
                ReferenceDate = request.ReferenceDate,
                Amount = request.Amount,
                Completed = request.Completed,
                Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim(),
                CreatedAt = now,
                UpdatedAt = now
            });
        }
        else
        {
            existing.Amount = request.Amount;
            existing.Completed = request.Completed;
            existing.Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();
            existing.UpdatedAt = now;
        }

        if (request.Completed && entity.Kind != GoalKind.Recurring)
        {
            entity.Status = GoalStatus.Completed;
        }
        else if (entity.Status == GoalStatus.Open)
        {
            entity.Status = GoalStatus.InProgress;
        }

        entity.UpdatedAt = now;
        await _db.SaveChangesAsync(cancellationToken);
        await _audit.WriteAsync("goal.progressed", nameof(FinancialGoal), entity.Id, cancellationToken);
        return (await GetAsync(entity.Year, request.ReferenceDate.Month, cancellationToken)).Goals.First(x => x.Id == entity.Id);
    }

    private GoalDto ToDto(
        FinancialGoal goal,
        int month,
        DateOnly asOf,
        DateOnly today,
        DashboardDto monthDashboard,
        decimal yearToDateContributions,
        NetWorthOverviewDto netWorth,
        IReadOnlyDictionary<Guid, string> assets,
        IReadOnlyDictionary<Guid, string> liabilities,
        bool monthCovered,
        bool yearToDateCovered,
        bool yearCovered,
        bool monthClosed,
        bool yearClosed)
    {
        var progress = goal.ProgressEntries
            .Where(x => x.ReferenceDate <= asOf)
            .OrderByDescending(x => x.ReferenceDate)
            .Select(x => new GoalProgressDto(x.Id, x.ReferenceDate, x.Amount, x.Completed, x.Note))
            .ToList();
        var evaluation = Evaluate(goal, month, asOf, today, monthDashboard, yearToDateContributions, netWorth, monthCovered, yearToDateCovered, yearCovered, monthClosed, yearClosed);
        var status = StatusAsOf(goal, evaluation);
        return new GoalDto(
            goal.Id,
            goal.Name,
            goal.Kind,
            goal.Metric,
            status,
            goal.Recurrence,
            goal.Year,
            goal.TargetAmount,
            goal.TargetDate,
            goal.LinkedAssetId,
            goal.LinkedAssetId is Guid assetId && assets.TryGetValue(assetId, out var assetName) ? assetName : null,
            goal.LinkedLiabilityId,
            goal.LinkedLiabilityId is Guid liabilityId && liabilities.TryGetValue(liabilityId, out var liabilityName) ? liabilityName : null,
            goal.TargetConfirmed,
            goal.Notes,
            goal.IsActive,
            evaluation.Automatic,
            evaluation.HasSufficientData,
            evaluation.CurrentAmount,
            evaluation.ProgressPercent,
            evaluation.Met,
            evaluation.TrackingState,
            evaluation.Note,
            progress);
    }

    private static Evaluation Evaluate(
        FinancialGoal goal,
        int month,
        DateOnly asOf,
        DateOnly today,
        DashboardDto monthDashboard,
        decimal yearToDateContributions,
        NetWorthOverviewDto netWorth,
        bool monthCovered,
        bool yearToDateCovered,
        bool yearCovered,
        bool monthClosed,
        bool yearClosed)
    {
        if (goal.Status == GoalStatus.Cancelled)
        {
            return new Evaluation(false, true, null, null, false, GoalTrackingState.Manual, "Meta cancelada.");
        }

        return goal.Metric switch
        {
            GoalMetric.MonthlyExpenses => EvaluateCeiling(
                goal.TargetAmount,
                monthCovered ? monthDashboard.Expenses : null,
                monthClosed,
                "Despesas da competência",
                "Sem dados suficientes: a cobertura documental desta competência ainda não está completa."),
            GoalMetric.MonthlyContributions => EvaluateFloor(
                goal.TargetAmount,
                monthCovered ? monthDashboard.Contributions : null,
                monthClosed,
                "Aportes líquidos do mês",
                "Sem dados suficientes: a cobertura documental desta competência ainda não está completa."),
            GoalMetric.AnnualContributions => EvaluateFloor(
                goal.TargetAmount,
                yearToDateCovered ? yearToDateContributions : null,
                yearClosed && yearCovered,
                "Aportes líquidos do ano",
                "Sem dados suficientes: a cobertura documental do ano até esta competência ainda não está completa."),
            GoalMetric.LiabilityPayoff => EvaluatePayoff(goal, netWorth),
            GoalMetric.NetWorth => EvaluateFloor(
                goal.TargetAmount,
                netWorth.HasData ? netWorth.NetWorth : null,
                true,
                "Patrimônio líquido",
                "Ainda não há patrimônio líquido para comparar com a meta."),
            GoalMetric.EmergencyReserve => EvaluateReserve(goal, netWorth, asOf),
            _ => EvaluateManual(goal, month, asOf, today)
        };
    }

    private static Evaluation EvaluateCeiling(decimal? target, decimal? current, bool periodClosed, string label, string missing)
    {
        if (target is null)
        {
            return new Evaluation(true, false, current, null, false, GoalTrackingState.InsufficientData, "Informe o valor da meta para acompanhar automaticamente.");
        }

        if (current is null)
        {
            return new Evaluation(true, false, null, null, false, GoalTrackingState.InsufficientData, missing);
        }

        var within = current <= target;
        var progress = GoalMath.CeilingProgressPercent(target, current.Value);
        if (!within)
        {
            return new Evaluation(true, true, current, progress, false, GoalTrackingState.Exceeded, $"{label} acima da meta.");
        }

        if (!periodClosed)
        {
            return new Evaluation(true, true, current, progress, false, GoalTrackingState.WithinTargetSoFar, $"{label} dentro da meta até o momento.");
        }

        return new Evaluation(true, true, current, progress, true, GoalTrackingState.Achieved, $"{label} atingiu a meta.");
    }

    private static Evaluation EvaluateFloor(decimal? target, decimal? current, bool periodClosed, string label, string missing)
    {
        if (target is null)
        {
            return new Evaluation(true, false, current, null, false, GoalTrackingState.InsufficientData, "Informe o valor da meta para acompanhar automaticamente.");
        }

        if (current is null)
        {
            return new Evaluation(true, false, null, null, false, GoalTrackingState.InsufficientData, missing);
        }

        var reached = current >= target;
        var progress = GoalMath.FloorProgressPercent(target, current.Value);
        if (!reached)
        {
            return new Evaluation(
                true,
                true,
                current,
                progress,
                false,
                periodClosed ? GoalTrackingState.BelowTarget : GoalTrackingState.WithinTargetSoFar,
                periodClosed ? $"{label} ainda abaixo da meta." : $"{label} ainda abaixo da meta até o momento.");
        }

        if (!periodClosed)
        {
            return new Evaluation(true, true, current, progress, false, GoalTrackingState.WithinTargetSoFar, $"{label} já alcançou o valor até o momento.");
        }

        return new Evaluation(true, true, current, progress, true, GoalTrackingState.Achieved, $"{label} atingiu a meta.");
    }

    private static Evaluation EvaluatePayoff(FinancialGoal goal, NetWorthOverviewDto netWorth)
    {
        if (goal.LinkedLiabilityId is not Guid liabilityId)
        {
            return new Evaluation(true, false, null, null, false, GoalTrackingState.InsufficientData, "Vincule o passivo para acompanhar a quitação.");
        }

        var liability = netWorth.Liabilities.FirstOrDefault(x => x.Id == liabilityId);
        if (liability?.CurrentAmount is not decimal current)
        {
            return new Evaluation(true, false, null, null, false, GoalTrackingState.InsufficientData, "O passivo vinculado ainda não tem saldo até esta data.");
        }

        var met = current <= 0;
        return new Evaluation(
            true,
            true,
            current,
            GoalMath.PayoffProgressPercent(goal.TargetAmount, current),
            met,
            met ? GoalTrackingState.Achieved : GoalTrackingState.WithinTargetSoFar,
            met ? "Passivo quitado." : "O passivo ainda tem saldo em aberto.");
    }

    private static Evaluation EvaluateReserve(FinancialGoal goal, NetWorthOverviewDto netWorth, DateOnly asOf)
    {
        if (!goal.TargetConfirmed || goal.TargetAmount is null)
        {
            return new Evaluation(true, false, null, null, false, GoalTrackingState.InsufficientData, "Confirme o valor da reserva de emergência para acompanhar a meta.");
        }

        decimal? current = null;
        if (goal.LinkedAssetId is Guid assetId)
        {
            current = netWorth.Assets.FirstOrDefault(x => x.Id == assetId)?.CurrentAmount;
        }
        else
        {
            current = goal.ProgressEntries
                .Where(x => x.ReferenceDate <= asOf)
                .OrderByDescending(x => x.ReferenceDate)
                .Select(x => x.Amount)
                .FirstOrDefault(x => x is not null);
        }

        if (current is null)
        {
            return new Evaluation(true, false, null, null, false, GoalTrackingState.InsufficientData, "Ainda não há valor atual da reserva. Vincule um bem ou registre o acompanhamento manual.");
        }

        var met = current >= goal.TargetAmount;
        return new Evaluation(
            true,
            true,
            current,
            GoalMath.FloorProgressPercent(goal.TargetAmount, current.Value),
            met,
            met ? GoalTrackingState.Achieved : GoalTrackingState.WithinTargetSoFar,
            met ? "Reserva de emergência atingida." : "Reserva de emergência ainda abaixo da meta.");
    }

    private static Evaluation EvaluateManual(FinancialGoal goal, int month, DateOnly asOf, DateOnly today)
    {
        var latest = goal.Recurrence == GoalRecurrence.Monthly
            ? goal.ProgressEntries.Where(x => x.ReferenceDate <= asOf && x.ReferenceDate.Year == goal.Year && x.ReferenceDate.Month == month).OrderByDescending(x => x.ReferenceDate).FirstOrDefault()
            : goal.ProgressEntries.Where(x => x.ReferenceDate <= asOf).OrderByDescending(x => x.ReferenceDate).FirstOrDefault();
        if (latest is null)
        {
            return new Evaluation(false, false, null, null, false, GoalTrackingState.Manual, "Acompanhamento manual. Registre o andamento quando houver novidade.");
        }

        var completed = latest.Completed;
        decimal? percent = completed
            ? 100m
            : latest.Amount is decimal amount && goal.TargetAmount is decimal target
                ? GoalMath.FloorProgressPercent(target, amount)
                : null;
        return new Evaluation(
            false,
            true,
            latest.Amount,
            percent,
            completed,
            completed ? GoalTrackingState.Achieved : GoalTrackingState.Manual,
            completed ? "Acompanhamento manual marcado como concluído." : "Acompanhamento manual em andamento.");
    }

    private async Task EnsureLinksAsync(UpsertGoalRequest request, CancellationToken cancellationToken)
    {
        if (request.LinkedAssetId is Guid assetId && !await _db.PatrimonialAssets.AnyAsync(x => x.Id == assetId, cancellationToken))
        {
            throw new NotFoundException("Bem vinculado não encontrado.");
        }

        if (request.LinkedLiabilityId is Guid liabilityId && !await _db.Liabilities.AnyAsync(x => x.Id == liabilityId, cancellationToken))
        {
            throw new NotFoundException("Passivo vinculado não encontrado.");
        }
    }

    private async Task<decimal> SumContributionsAsync(int year, int throughMonth, CancellationToken cancellationToken)
    {
        decimal total = 0;
        for (var month = 1; month <= throughMonth; month++)
        {
            var dashboard = await _dashboard.GetAsync(
                new DashboardFilter(year, month, null, null, null, null, null, null, null, "Competence"),
                cancellationToken);
            total += dashboard.Contributions;
        }

        return total;
    }

    private static GoalStatus StatusAsOf(FinancialGoal goal, Evaluation evaluation)
    {
        if (goal.Status == GoalStatus.Cancelled)
        {
            return GoalStatus.Cancelled;
        }

        if (evaluation.Met)
        {
            return GoalStatus.Completed;
        }

        return goal.Status == GoalStatus.Completed ? GoalStatus.InProgress : goal.Status;
    }

    private static void EnsureManualStatusRules(UpsertGoalRequest request)
    {
        var metric = request.Kind == GoalKind.Financial ? request.Metric : GoalMetric.Manual;
        if (request.Status == GoalStatus.Completed && IsAutomatic(metric))
        {
            throw new ValidationAppException(new Dictionary<string, string[]>
            {
                ["status"] = ["Meta automática só fica concluída com cobertura e fechamento do período."]
            });
        }
    }

    private static bool IsAutomatic(GoalMetric metric) => metric != GoalMetric.Manual;

    private static void EnsureTargetRules(UpsertGoalRequest request)
    {
        if (request.Metric == GoalMetric.EmergencyReserve && request.TargetAmount is not null && !request.TargetConfirmed)
        {
            throw new ValidationAppException(new Dictionary<string, string[]>
            {
                ["targetConfirmed"] = ["Confirme o valor da reserva de emergência antes de gravar."]
            });
        }

        if (request.Metric == GoalMetric.LiabilityPayoff && request.LinkedLiabilityId is null)
        {
            throw new ValidationAppException(new Dictionary<string, string[]>
            {
                ["linkedLiabilityId"] = ["Vincule o passivo da quitação."]
            });
        }

        if (request.Kind == GoalKind.Financial
            && request.Metric is GoalMetric.MonthlyExpenses or GoalMetric.MonthlyContributions or GoalMetric.AnnualContributions or GoalMetric.NetWorth
            && request.TargetAmount is null)
        {
            throw new ValidationAppException(new Dictionary<string, string[]>
            {
                ["targetAmount"] = ["Informe o valor da meta financeira."]
            });
        }
    }

    private static void Apply(FinancialGoal entity, UpsertGoalRequest request, DateTimeOffset now)
    {
        entity.Name = request.Name.Trim();
        entity.Kind = request.Kind;
        entity.Metric = request.Kind == GoalKind.Financial ? request.Metric : GoalMetric.Manual;
        entity.Status = request.Status;
        entity.Recurrence = request.Kind == GoalKind.Recurring ? GoalRecurrence.Monthly : request.Recurrence;
        entity.Year = request.Year;
        entity.TargetAmount = request.Metric == GoalMetric.EmergencyReserve && !request.TargetConfirmed ? null : request.TargetAmount;
        entity.TargetDate = request.TargetDate;
        entity.LinkedAssetId = request.LinkedAssetId;
        entity.LinkedLiabilityId = request.LinkedLiabilityId;
        entity.TargetConfirmed = request.TargetConfirmed;
        entity.Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim();
        entity.IsActive = request.IsActive;
        entity.UpdatedAt = now;
    }

    private static void ValidateYearMonth(int year, int month)
    {
        if (year is < 2000 or > 2100)
        {
            throw new ValidationAppException(new Dictionary<string, string[]> { ["year"] = ["Informe um ano válido."] });
        }

        if (month is < 1 or > 12)
        {
            throw new ValidationAppException(new Dictionary<string, string[]> { ["month"] = ["Informe um mês entre 1 e 12."] });
        }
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

    private sealed record Evaluation(
        bool Automatic,
        bool HasSufficientData,
        decimal? CurrentAmount,
        decimal? ProgressPercent,
        bool Met,
        GoalTrackingState TrackingState,
        string Note);
}
