using FamilyFinance.Application.Abstractions;
using FamilyFinance.Application.Common;
using FamilyFinance.Application.Contracts;
using FamilyFinance.Core.Categorization;
using FamilyFinance.Core.Closing;
using FamilyFinance.Core.Entities;
using FamilyFinance.Core.Enums;
using FamilyFinance.Core.Import;
using Microsoft.EntityFrameworkCore;

namespace FamilyFinance.Application.Services;

public sealed class MonthlyCloseService
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IUserDirectory _users;
    private readonly IAuditService _audit;
    private readonly ReconciliationService _reconciliation;
    private readonly DocumentCoverageService _coverage;
    private readonly ExpenseLabelService _labels;

    public MonthlyCloseService(
        IAppDbContext db,
        ICurrentUser currentUser,
        IUserDirectory users,
        IAuditService audit,
        ReconciliationService reconciliation,
        DocumentCoverageService coverage,
        ExpenseLabelService labels)
    {
        _db = db;
        _currentUser = currentUser;
        _users = users;
        _audit = audit;
        _reconciliation = reconciliation;
        _coverage = coverage;
        _labels = labels;
    }

    public async Task<MonthlyCloseDto> GetAsync(string? competenceMonth, CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        var month = NormalizeMonth(competenceMonth);
        var snapshot = await BuildSnapshotAsync(month, cancellationToken);
        return await ToDtoAsync(snapshot, cancellationToken);
    }

    public async Task<MonthlyCloseDto> CloseAsync(string competenceMonth, CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        var month = NormalizeMonth(competenceMonth);
        await _reconciliation.SuggestAsync(cancellationToken);
        var snapshot = await BuildSnapshotAsync(month, cancellationToken);
        if (!MonthlyCloseRules.CanClose(snapshot.Readiness))
        {
            throw new ConflictException(MonthlyCloseRules.BlockReason(snapshot.Readiness)
                ?? "O mês ainda não pode ser fechado.");
        }

        await _coverage.FreezeExpectedSourcesAsync(month, cancellationToken);
        var close = await GetOrCreateAsync(month, cancellationToken);
        var now = DateTimeOffset.UtcNow;
        close.Status = MonthlyCloseStatus.Closed;
        close.ClosedAt = now;
        close.ClosedByUserId = _currentUser.UserId;
        close.UpdatedAt = now;
        await _db.SaveChangesAsync(cancellationToken);
        await _audit.WriteAsync("monthlyclose.closed", nameof(MonthlyClose), close.Id, cancellationToken);
        return await ToDtoAsync(await BuildSnapshotAsync(month, cancellationToken), cancellationToken);
    }

    public async Task<MonthlyCloseDto> ReopenAsync(string competenceMonth, CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        var month = NormalizeMonth(competenceMonth);
        var close = await _db.MonthlyCloses.FirstOrDefaultAsync(x => x.CompetenceMonth == month, cancellationToken);
        if (close is null || close.Status != MonthlyCloseStatus.Closed)
        {
            throw new ConflictException("Este mês não está fechado.");
        }

        close.Status = MonthlyCloseStatus.Open;
        close.ClosedAt = null;
        close.ClosedByUserId = null;
        close.UpdatedAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);
        await _audit.WriteAsync("monthlyclose.reopened", nameof(MonthlyClose), close.Id, cancellationToken);
        return await GetAsync(month, cancellationToken);
    }

    public async Task<MonthlyCloseDto> ConfirmCoverageAsync(
        string competenceMonth,
        ConfirmCoverageRequest request,
        CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        var month = NormalizeMonth(competenceMonth);
        var close = await _db.MonthlyCloses.FirstOrDefaultAsync(x => x.CompetenceMonth == month, cancellationToken);
        if (close?.Status == MonthlyCloseStatus.Closed)
        {
            throw new ConflictException("Reabra o mês antes de confirmar a cobertura.");
        }

        if (string.IsNullOrWhiteSpace(request.Reason))
        {
            throw new ValidationAppException(new Dictionary<string, string[]>
            {
                ["reason"] = ["Informe o motivo da confirmação."]
            });
        }

        if (request.AccountId is null == request.CreditCardId is null)
        {
            throw new ValidationAppException(new Dictionary<string, string[]>
            {
                ["accountId"] = ["Informe a conta ou o cartão da fonte."]
            });
        }

        if (request.DocumentType == FinancialDocumentType.CreditCardInvoice
            && request.Kind is not CoverageConfirmationKind.InvoiceTotalException and not CoverageConfirmationKind.NoMovement)
        {
            throw new ValidationAppException(new Dictionary<string, string[]>
            {
                ["kind"] = ["A fatura só pode ser confirmada por exceção de total ou ausência de movimento."]
            });
        }

        if (request.DocumentType != FinancialDocumentType.CreditCardInvoice
            && request.Kind == CoverageConfirmationKind.InvoiceTotalException)
        {
            throw new ValidationAppException(new Dictionary<string, string[]>
            {
                ["kind"] = ["A exceção de total vale só para fatura."]
            });
        }

        var sourceKey = DocumentCoverageService.SourceKey(request.AccountId, request.CreditCardId, request.DocumentType);
        var existing = await _db.MonthlyCoverageConfirmations.FirstOrDefaultAsync(
            x => x.CompetenceMonth == month && x.SourceKey == sourceKey,
            cancellationToken);
        var now = DateTimeOffset.UtcNow;
        if (existing is null)
        {
            existing = new MonthlyCoverageConfirmation
            {
                Id = Guid.NewGuid(),
                WorkspaceId = _currentUser.WorkspaceId!.Value,
                CompetenceMonth = month,
                SourceKey = sourceKey,
                AccountId = request.AccountId,
                CreditCardId = request.CreditCardId,
                DocumentType = request.DocumentType
            };
            _db.MonthlyCoverageConfirmations.Add(existing);
        }

        existing.Kind = request.Kind;
        existing.Reason = request.Reason.Trim();
        existing.ConfirmedByUserId = _currentUser.UserId;
        existing.ConfirmedAt = now;
        existing.ImportedDocumentId = request.ImportedDocumentId
            ?? (await _coverage.EvaluateMonthAsync(month, cancellationToken))
                .FirstOrDefault(x => x.AccountId == request.AccountId && x.CreditCardId == request.CreditCardId && x.DocumentType == request.DocumentType)
                ?.ImportedDocumentId;
        await _db.SaveChangesAsync(cancellationToken);
        await _audit.WriteAsync("monthlyclose.coverage-confirmed", nameof(MonthlyCoverageConfirmation), existing.Id, cancellationToken);
        return await GetAsync(month, cancellationToken);
    }

    public async Task<MonthlyCloseDto> RevertCoverageAsync(
        string competenceMonth,
        RevertCoverageRequest request,
        CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        var month = NormalizeMonth(competenceMonth);
        var close = await _db.MonthlyCloses.FirstOrDefaultAsync(x => x.CompetenceMonth == month, cancellationToken);
        if (close?.Status == MonthlyCloseStatus.Closed)
        {
            throw new ConflictException("Reabra o mês antes de desfazer a conferência.");
        }

        if (request.AccountId is null == request.CreditCardId is null)
        {
            throw new ValidationAppException(new Dictionary<string, string[]>
            {
                ["accountId"] = ["Informe a conta ou o cartão da fonte."]
            });
        }

        var sourceKey = DocumentCoverageService.SourceKey(request.AccountId, request.CreditCardId, request.DocumentType);
        var existing = await _db.MonthlyCoverageConfirmations.FirstOrDefaultAsync(
            x => x.CompetenceMonth == month && x.SourceKey == sourceKey,
            cancellationToken)
            ?? throw new NotFoundException("Não há conferência manual para desfazer nesta fonte.");

        _db.MonthlyCoverageConfirmations.Remove(existing);
        await _db.SaveChangesAsync(cancellationToken);
        await _audit.WriteAsync("monthlyclose.coverage-reverted", nameof(MonthlyCoverageConfirmation), existing.Id, cancellationToken);
        return await GetAsync(month, cancellationToken);
    }

    public async Task EnsureBatchMonthsOpenAsync(Guid batchId, bool includeReconciliationCounterparts, CancellationToken cancellationToken)
    {
        if (_currentUser.WorkspaceId is null)
        {
            return;
        }

        var months = await CollectAffectedMonthsAsync(batchId, includeReconciliationCounterparts, cancellationToken);
        if (months.Count == 0)
        {
            return;
        }

        var closed = await _db.MonthlyCloses
            .Where(x => x.Status == MonthlyCloseStatus.Closed && months.Contains(x.CompetenceMonth))
            .Select(x => x.CompetenceMonth)
            .OrderBy(x => x)
            .ToListAsync(cancellationToken);
        if (closed.Count == 0)
        {
            return;
        }

        throw new ConflictException(
            $"Reabra os meses fechados afetados antes de continuar: {string.Join(", ", closed)}.");
    }

    public async Task InvalidateCoverageForDocumentsAsync(IReadOnlyCollection<Guid> documentIds, CancellationToken cancellationToken)
    {
        if (documentIds.Count == 0)
        {
            return;
        }

        var confirmations = await _db.MonthlyCoverageConfirmations
            .Where(x => x.ImportedDocumentId != null && documentIds.Contains(x.ImportedDocumentId.Value))
            .ToListAsync(cancellationToken);
        if (confirmations.Count == 0)
        {
            return;
        }

        foreach (var confirmation in confirmations)
        {
            _db.MonthlyCoverageConfirmations.Remove(confirmation);
            await _audit.WriteAsync("monthlyclose.coverage-invalidated", nameof(MonthlyCoverageConfirmation), confirmation.Id, cancellationToken);
        }

        await _db.SaveChangesAsync(cancellationToken);
    }

    private async Task<List<string>> CollectAffectedMonthsAsync(
        Guid batchId,
        bool includeReconciliationCounterparts,
        CancellationToken cancellationToken)
    {
        var documentIds = await _db.ImportedDocuments
            .Where(x => x.ImportBatchId == batchId)
            .Select(x => x.Id)
            .ToListAsync(cancellationToken);
        var records = await _db.ImportRecords
            .Where(x => documentIds.Contains(x.ImportedDocumentId))
            .ToListAsync(cancellationToken);
        var months = records
            .Select(record => record.CreditCardId is not null && !string.IsNullOrWhiteSpace(record.CompetenceMonth)
                ? record.CompetenceMonth
                : record.TransactionDate is DateOnly date ? MonthOf(date) : null)
            .Where(month => month is not null)
            .Select(month => month!)
            .ToHashSet();

        var snapshots = await _db.InvestmentPositionSnapshots
            .Where(x => x.ImportBatchId == batchId)
            .Select(x => x.ReferenceDate)
            .ToListAsync(cancellationToken);
        foreach (var date in snapshots)
        {
            months.Add(MonthOf(date));
        }

        if (!includeReconciliationCounterparts)
        {
            return months.OrderBy(x => x).ToList();
        }

        var transactionIds = await _db.Transactions
            .Where(x => x.ImportBatchId == batchId)
            .Select(x => x.Id)
            .ToListAsync(cancellationToken);
        if (transactionIds.Count == 0)
        {
            return months.OrderBy(x => x).ToList();
        }

        var links = await _db.TransactionReconciliations
            .Where(x => x.Status == ReconciliationStatus.Confirmed || x.Status == ReconciliationStatus.Suggested)
            .Where(x => transactionIds.Contains(x.LeftTransactionId) || transactionIds.Contains(x.RightTransactionId))
            .ToListAsync(cancellationToken);
        var counterpartIds = links
            .SelectMany(x => new[] { x.LeftTransactionId, x.RightTransactionId })
            .Where(id => !transactionIds.Contains(id))
            .Distinct()
            .ToList();
        var counterparts = await _db.Transactions.Where(x => counterpartIds.Contains(x.Id)).ToListAsync(cancellationToken);
        foreach (var counterpart in counterparts)
        {
            months.Add(counterpart.CreditCardId is not null ? counterpart.CompetenceMonth : MonthOf(counterpart.TransactionDate));
        }

        return months.OrderBy(x => x).ToList();
    }

    private async Task<CloseSnapshot> BuildSnapshotAsync(string month, CancellationToken cancellationToken)
    {
        var batches = await _db.ImportBatches.ToListAsync(cancellationToken);
        var documents = await _db.ImportedDocuments.ToListAsync(cancellationToken);
        var records = await _db.ImportRecords.ToListAsync(cancellationToken);
        var transactions = await _db.Transactions.Where(x => !x.IsReversed).ToListAsync(cancellationToken);
        var reconciliations = await _db.TransactionReconciliations.ToListAsync(cancellationToken);
        var close = await _db.MonthlyCloses.FirstOrDefaultAsync(x => x.CompetenceMonth == month, cancellationToken);
        var sources = await _coverage.EvaluateMonthAsync(month, cancellationToken);

        var confirmedBatchIds = batches.Where(x => x.Status == ImportBatchStatus.Confirmed).Select(x => x.Id).ToHashSet();
        var previewBatchIds = batches.Where(x => x.Status == ImportBatchStatus.Preview).Select(x => x.Id).ToHashSet();
        var confirmedDocuments = documents.Where(x => confirmedBatchIds.Contains(x.ImportBatchId)).ToList();
        var previewDocuments = documents.Where(x => previewBatchIds.Contains(x.ImportBatchId)).ToList();
        var recordsByDocument = records.GroupBy(x => x.ImportedDocumentId).ToDictionary(x => x.Key, x => x.ToList());

        var expected = sources.Select(source => new ExpectedDocumentDto(
            source.InstitutionId,
            source.InstitutionName,
            source.AccountId,
            source.CreditCardId,
            source.TargetName,
            source.DocumentType,
            source.Covered,
            source.ImportedDocumentId,
            source.ImportBatchId,
            source.CoverageNote,
            source.HasCoverageConfirmation)).ToList();

        var monthTransactions = transactions.Where(x => BelongsToMonth(x, month)).ToList();
        var pendingReviews = monthTransactions.Count(x => x.ReviewStatus == ReviewStatus.Pending);
        var categorizable = monthTransactions
            .Where(x => CategorizationEngine.RequiresCategory(x.Kind) || x.Kind == TransactionKind.Other)
            .ToList();
        var categorized = categorizable.Count(x =>
            x.ReviewStatus == ReviewStatus.Confirmed
            && (x.Kind == TransactionKind.Other || x.CategoryId is not null));
        var monthDocuments = documents
            .Where(document =>
                (confirmedBatchIds.Contains(document.ImportBatchId) || previewBatchIds.Contains(document.ImportBatchId))
                && DocumentTouchesMonth(document, recordsByDocument, month))
            .ToList();
        var monthDocumentIds = monthDocuments.Select(x => x.Id).ToHashSet();
        var confirmedMonthDocumentIds = confirmedDocuments
            .Where(document => monthDocumentIds.Contains(document.Id))
            .Select(x => x.Id)
            .ToHashSet();
        var divergences = confirmedDocuments.Count(x =>
                confirmedMonthDocumentIds.Contains(x.Id) && x.BalanceValidationStatus == BalanceValidationStatus.Divergent)
            + records.Count(x =>
                confirmedMonthDocumentIds.Contains(x.ImportedDocumentId)
                && IsBlockingInconsistency(x));
        var uninterpreted = monthDocuments.Count(IsUninterpreted);
        var pendingDuplicates = records.Count(record =>
            previewDocuments.Any(document => document.Id == record.ImportedDocumentId)
            && record.Status == ImportRecordStatus.DuplicateSuspect
            && RecordInMonth(record, month));
        var confirmedLinks = reconciliations.Where(x => x.Status == ReconciliationStatus.Confirmed).ToList();
        var unreconciledTransactions = monthTransactions.Where(x =>
            x.Kind is TransactionKind.Transfer or TransactionKind.InvoicePayment
            && !IsMissingCounterpart(x)
            && confirmedLinks.Where(link => link.LeftTransactionId == x.Id || link.RightTransactionId == x.Id)
                .Sum(link => link.Amount > 0 ? link.Amount : x.Amount) < x.Amount)
            .OrderBy(x => x.TransactionDate)
            .ThenBy(x => x.OriginalDescription)
            .ToList();
        var unreconciled = unreconciledTransactions.Count;

        var readiness = new MonthlyCloseReadiness(
            expected.Count,
            expected.Count(x => x.Imported),
            pendingReviews,
            divergences,
            uninterpreted,
            pendingDuplicates,
            unreconciled,
            monthTransactions.Count,
            categorized,
            categorizable.Count);

        var pendingInstitutions = expected
            .Where(x => !x.Imported)
            .Select(x => x.InstitutionName)
            .Distinct()
            .OrderBy(x => x)
            .ToList();

        var notes = new List<string>
        {
            "A posição de investimentos entra na conferência do mês quando houver conta de investimento ativa. Posição incompleta não cobre o mês até validação auditada.",
            "A presença de lançamentos não comprova o mês inteiro. A cobertura usa o intervalo declarado, documentos complementares sem lacuna ou confirmação manual auditada."
        };
        foreach (var source in expected.Where(x => !x.Imported && !string.IsNullOrWhiteSpace(x.CoverageNote)))
        {
            notes.Add($"{source.TargetName}: {source.CoverageNote}");
        }
        if (close?.Status == MonthlyCloseStatus.Closed && !MonthlyCloseRules.CanClose(readiness))
        {
            notes.Add("O mês permanece fechado, mas a conferência atual já não está completa. Reabra o mês para corrigir os dados.");
        }

        var awaitingManuals = monthTransactions.Count(x => x.IsManual && x.AwaitingStatement);
        if (awaitingManuals > 0)
        {
            notes.Add(awaitingManuals == 1
                ? "Há 1 despesa manual aguardando extrato ou fatura nesta competência. A cobertura do mês continua dependendo do documento."
                : $"Há {awaitingManuals} despesas manuais aguardando extrato ou fatura nesta competência. A cobertura do mês continua dependendo do documento.");
        }

        var accounts = await _db.Accounts.ToDictionaryAsync(x => x.Id, x => x.Name, cancellationToken);
        var cards = await _db.CreditCards.ToDictionaryAsync(x => x.Id, x => x.Name, cancellationToken);
        var labelsByTransaction = await _labels.MapByTransactionIdsAsync(
            unreconciledTransactions.Select(x => x.Id).ToList(),
            cancellationToken);
        var unreconciledItems = unreconciledTransactions.Select(transaction => new UnreconciledItemDto(
            transaction.Id,
            transaction.TransactionDate,
            transaction.OriginalDescription,
            transaction.Amount,
            transaction.Kind,
            transaction.AccountId is Guid accountId && accounts.TryGetValue(accountId, out var accountName)
                ? accountName
                : transaction.CreditCardId is Guid cardId && cards.TryGetValue(cardId, out var cardName)
                    ? cardName
                    : null,
            ExpenseLabelService.LabelsFor(labelsByTransaction, transaction.Id))).ToList();

        return new CloseSnapshot(month, close, expected, pendingInstitutions, readiness, notes, unreconciledItems);
    }

    private async Task<MonthlyCloseDto> ToDtoAsync(CloseSnapshot snapshot, CancellationToken cancellationToken)
    {
        string? closedBy = null;
        if (snapshot.Close?.ClosedByUserId is Guid userId)
        {
            closedBy = (await _users.FindByIdAsync(userId, cancellationToken))?.DisplayName;
        }

        return new MonthlyCloseDto(
            snapshot.Month,
            snapshot.Close?.Status ?? MonthlyCloseStatus.Open,
            MonthlyCloseRules.CanClose(snapshot.Readiness),
            MonthlyCloseRules.BlockReason(snapshot.Readiness),
            snapshot.Close?.ClosedAt,
            snapshot.Close?.ClosedByUserId,
            closedBy,
            snapshot.Expected,
            snapshot.PendingInstitutions,
            new DataQualityDto(
                MonthlyCloseRules.CategorizedPercent(snapshot.Readiness),
                MonthlyCloseRules.CoveragePercent(snapshot.Readiness),
                snapshot.Readiness.PendingReviewCount,
                snapshot.Readiness.PendingDuplicateCount,
                snapshot.Readiness.DivergenceCount,
                snapshot.Readiness.UninterpretedDocumentCount,
                snapshot.Readiness.UnreconciledCount,
                snapshot.Readiness.TransactionCount,
                snapshot.Readiness.CategorizedCount),
            snapshot.Notes,
            snapshot.UnreconciledItems);
    }

    private async Task<MonthlyClose> GetOrCreateAsync(string month, CancellationToken cancellationToken)
    {
        var close = await _db.MonthlyCloses.FirstOrDefaultAsync(x => x.CompetenceMonth == month, cancellationToken);
        if (close is not null)
        {
            return close;
        }

        close = new MonthlyClose
        {
            Id = Guid.NewGuid(),
            WorkspaceId = _currentUser.WorkspaceId!.Value,
            CompetenceMonth = month,
            Status = MonthlyCloseStatus.Open,
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        };
        _db.MonthlyCloses.Add(close);
        return close;
    }

    private static bool DocumentTouchesMonth(
        ImportedDocument document,
        IReadOnlyDictionary<Guid, List<ImportRecord>> recordsByDocument,
        string month)
    {
        if (document.ClosingBalanceDate is DateOnly closing && MonthOf(closing) == month)
        {
            return true;
        }

        return recordsByDocument.TryGetValue(document.Id, out var records)
            && records.Any(record => RecordInMonth(record, month));
    }

    private static bool RecordInMonth(ImportRecord record, string month)
    {
        if (record.CreditCardId is not null && !string.IsNullOrWhiteSpace(record.CompetenceMonth))
        {
            return record.CompetenceMonth == month;
        }

        return record.TransactionDate is DateOnly date && MonthOf(date) == month;
    }

    private static bool IsMissingCounterpart(Transaction transaction) =>
        transaction.UserNote is not null
        && transaction.UserNote.StartsWith("Sem o outro lado", StringComparison.OrdinalIgnoreCase);

    private static bool BelongsToMonth(Transaction transaction, string month) =>
        transaction.CreditCardId is not null
            ? transaction.CompetenceMonth == month
            : MonthOf(transaction.TransactionDate) == month;

    private static bool IsBlockingInconsistency(ImportRecord record) =>
        !string.IsNullOrWhiteSpace(record.Inconsistency)
        && record.Status != ImportRecordStatus.Skipped
        && record.DuplicateReviewDecision != DuplicateReviewDecision.AcceptedLegitimate
        && !InternationalInvoiceNote.Matches(record.Inconsistency);

    private static bool IsUninterpreted(ImportedDocument document) =>
        document.RequiresOcr
        || document.RequiresCsvMapping
        || document.RequiresManualSelection
        || string.IsNullOrWhiteSpace(document.ParserId);

    private static string MonthOf(DateOnly date) => $"{date.Year:D4}-{date.Month:D2}";

    private static string NormalizeMonth(string? competenceMonth)
    {
        var month = string.IsNullOrWhiteSpace(competenceMonth)
            ? MonthOf(BrazilToday())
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

    private sealed record CloseSnapshot(
        string Month,
        MonthlyClose? Close,
        IReadOnlyList<ExpectedDocumentDto> Expected,
        IReadOnlyList<string> PendingInstitutions,
        MonthlyCloseReadiness Readiness,
        IReadOnlyList<string> Notes,
        IReadOnlyList<UnreconciledItemDto> UnreconciledItems);
}
