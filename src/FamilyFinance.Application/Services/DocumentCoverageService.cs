using FamilyFinance.Application.Abstractions;
using FamilyFinance.Core.Closing;
using FamilyFinance.Core.Entities;
using FamilyFinance.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace FamilyFinance.Application.Services;

public sealed class DocumentCoverageService
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;

    public DocumentCoverageService(IAppDbContext db, ICurrentUser currentUser)
    {
        _db = db;
        _currentUser = currentUser;
    }

    public async Task<IReadOnlyList<ExpectedSourceState>> EvaluateMonthAsync(string month, CancellationToken cancellationToken)
    {
        var sources = await LoadExpectedSourcesAsync(month, cancellationToken);
        var documents = await ConfirmedDocumentsAsync(cancellationToken);
        var records = await _db.ImportRecords.ToListAsync(cancellationToken);
        var recordsByDocument = records.GroupBy(x => x.ImportedDocumentId).ToDictionary(x => x.Key, x => x.ToList());
        var confirmations = await _db.MonthlyCoverageConfirmations
            .Where(x => x.CompetenceMonth == month)
            .ToListAsync(cancellationToken);
        var invoices = await _db.CreditCardInvoices.Where(x => x.CompetenceMonth == month).ToListAsync(cancellationToken);
        var snapshots = await _db.InvestmentPositionSnapshots
            .Where(x => x.IsCurrent && !x.IsReversed)
            .ToListAsync(cancellationToken);

        return sources.Select(source => EvaluateSource(source, month, documents, recordsByDocument, confirmations, invoices, snapshots)).ToList();
    }

    public Task<bool> PeriodHasCoverageAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken)
        => PeriodHasCoverageAsync(from, to, null, null, null, null, cancellationToken);

    public async Task<bool> PeriodHasCoverageAsync(
        DateOnly from,
        DateOnly to,
        Guid? accountId,
        Guid? creditCardId,
        Guid? institutionId,
        Guid? holderUserId,
        CancellationToken cancellationToken)
    {
        var accounts = holderUserId is null ? [] : await _db.Accounts.ToListAsync(cancellationToken);
        var cards = holderUserId is null ? [] : await _db.CreditCards.ToListAsync(cancellationToken);
        var cursor = new DateOnly(from.Year, from.Month, 1);
        var last = new DateOnly(to.Year, to.Month, 1);
        while (cursor <= last)
        {
            var month = $"{cursor.Year:D4}-{cursor.Month:D2}";
            var sources = (await EvaluateMonthAsync(month, cancellationToken))
                .Where(source => MatchesFilter(source, accountId, creditCardId, institutionId, holderUserId, accounts, cards))
                .ToList();
            if (sources.Count == 0 || sources.Any(x => !x.Covered))
            {
                return false;
            }

            cursor = cursor.AddMonths(1);
        }

        return true;
    }

    public async Task EnsureExpectedSourcesAsync(CancellationToken cancellationToken)
    {
        if (_currentUser.WorkspaceId is null)
        {
            return;
        }

        var month = MonthOf(BrazilToday());
        await PersistExpectedSourcesAsync(month, cancellationToken);
    }

    public async Task PersistExpectedSourcesAsync(string month, CancellationToken cancellationToken)
    {
        var computed = await ComputeCurrentSourcesAsync(month, cancellationToken);
        var existing = await _db.MonthlyExpectedSources.Where(x => x.CompetenceMonth == month).ToListAsync(cancellationToken);
        var now = DateTimeOffset.UtcNow;
        foreach (var source in computed)
        {
            if (existing.Any(x => x.SourceKey == SourceKey(source.AccountId, source.CreditCardId, source.DocumentType)))
            {
                continue;
            }

            _db.MonthlyExpectedSources.Add(new MonthlyExpectedSource
            {
                Id = Guid.NewGuid(),
                WorkspaceId = _currentUser.WorkspaceId!.Value,
                CompetenceMonth = month,
                SourceKey = SourceKey(source.AccountId, source.CreditCardId, source.DocumentType),
                InstitutionId = source.InstitutionId,
                AccountId = source.AccountId,
                CreditCardId = source.CreditCardId,
                TargetName = source.TargetName,
                DocumentType = source.DocumentType,
                CreatedAt = now
            });
        }

        await _db.SaveChangesAsync(cancellationToken);
    }

    private async Task<IReadOnlyList<ExpectedSourceState>> LoadExpectedSourcesAsync(string month, CancellationToken cancellationToken)
    {
        var computed = await ComputeCurrentSourcesAsync(month, cancellationToken);
        var stored = await _db.MonthlyExpectedSources.Where(x => x.CompetenceMonth == month).ToListAsync(cancellationToken);
        if (stored.Count == 0)
        {
            return computed;
        }

        var institutions = await _db.Institutions.ToDictionaryAsync(x => x.Id, x => x.Name, cancellationToken);
        var merged = stored.Select(x => new ExpectedSourceState(
            x.InstitutionId,
            institutions.GetValueOrDefault(x.InstitutionId, "Instituição"),
            x.AccountId,
            x.CreditCardId,
            x.TargetName,
            x.DocumentType,
            false,
            null,
            null,
            null)).ToList();
        foreach (var source in computed)
        {
            if (merged.All(x => SourceKey(x.AccountId, x.CreditCardId, x.DocumentType) != SourceKey(source.AccountId, source.CreditCardId, source.DocumentType)))
            {
                merged.Add(source);
            }
        }

        return merged;
    }

    private async Task<IReadOnlyList<ExpectedSourceState>> ComputeCurrentSourcesAsync(string month, CancellationToken cancellationToken)
    {
        var institutions = await _db.Institutions.ToDictionaryAsync(x => x.Id, x => x.Name, cancellationToken);
        var accounts = await _db.Accounts.ToListAsync(cancellationToken);
        var cards = await _db.CreditCards.ToListAsync(cancellationToken);
        var sources = new List<ExpectedSourceState>();
        foreach (var account in accounts.Where(x => SourceApplies(x.CreatedAt, x.UpdatedAt, x.IsActive, month)))
        {
            var type = account.Kind == AccountKind.Investment
                ? FinancialDocumentType.InvestmentMovements
                : FinancialDocumentType.BankStatement;
            sources.Add(new ExpectedSourceState(
                account.InstitutionId,
                institutions.GetValueOrDefault(account.InstitutionId, "Instituição"),
                account.Id,
                null,
                account.Name,
                type,
                false,
                null,
                null,
                null));
            if (account.Kind == AccountKind.Investment)
            {
                sources.Add(new ExpectedSourceState(
                    account.InstitutionId,
                    institutions.GetValueOrDefault(account.InstitutionId, "Instituição"),
                    account.Id,
                    null,
                    account.Name,
                    FinancialDocumentType.InvestmentPosition,
                    false,
                    null,
                    null,
                    null));
            }
        }

        foreach (var card in cards.Where(x => SourceApplies(x.CreatedAt, x.UpdatedAt, x.IsActive, month)))
        {
            sources.Add(new ExpectedSourceState(
                card.InstitutionId,
                institutions.GetValueOrDefault(card.InstitutionId, "Instituição"),
                null,
                card.Id,
                card.Name,
                FinancialDocumentType.CreditCardInvoice,
                false,
                null,
                null,
                null));
        }

        return sources;
    }

    private ExpectedSourceState EvaluateSource(
        ExpectedSourceState source,
        string month,
        IReadOnlyList<ImportedDocument> documents,
        IReadOnlyDictionary<Guid, List<ImportRecord>> recordsByDocument,
        IReadOnlyList<MonthlyCoverageConfirmation> confirmations,
        IReadOnlyList<CreditCardInvoice> invoices,
        IReadOnlyList<InvestmentPositionSnapshot> snapshots)
    {
        var matching = documents.Where(document =>
            document.AccountId == source.AccountId
            && document.CreditCardId == source.CreditCardId
            && (document.DocumentType == source.DocumentType || document.DocumentType == FinancialDocumentType.Unknown)).ToList();
        var confirmation = confirmations.FirstOrDefault(x =>
            x.AccountId == source.AccountId
            && x.CreditCardId == source.CreditCardId
            && x.DocumentType == source.DocumentType);
        var year = int.Parse(month[..4]);
        var monthNumber = int.Parse(month[5..]);

        if (source.DocumentType == FinancialDocumentType.CreditCardInvoice)
        {
            var invoice = invoices.FirstOrDefault(x => x.CreditCardId == source.CreditCardId);
            var invoiceDocument = matching.FirstOrDefault(document => DocumentTouchesMonth(document, recordsByDocument, month));
            var totalsChecked = invoiceDocument is not null
                && invoiceDocument.BalanceValidationStatus == BalanceValidationStatus.Matched
                && invoice is not null;
            var declaredOnly = invoiceDocument?.BalanceValidationStatus == BalanceValidationStatus.DeclaredOnly;
            var covered = confirmation is not null || totalsChecked;

            return source with
            {
                Covered = covered,
                ImportedDocumentId = invoiceDocument?.Id,
                ImportBatchId = invoiceDocument?.ImportBatchId,
                CoverageNote = covered
                    ? confirmation?.Reason
                    : declaredOnly
                        ? "O total da fatura foi declarado e ainda não foi conferido."
                        : "A fatura da competência ainda não está conferida."
            };
        }

        if (source.DocumentType == FinancialDocumentType.InvestmentPosition)
        {
            var snapshot = snapshots.FirstOrDefault(x =>
                x.AccountId == source.AccountId
                && MonthOf(x.ReferenceDate) == month);
            var positionDocument = matching.FirstOrDefault(document => DocumentTouchesMonth(document, recordsByDocument, month));
            var covered = confirmation is not null || snapshot is not null || positionDocument is not null;
            return source with
            {
                Covered = covered,
                ImportedDocumentId = positionDocument?.Id ?? snapshot?.ImportedDocumentId,
                ImportBatchId = positionDocument?.ImportBatchId ?? snapshot?.ImportBatchId,
                CoverageNote = covered ? confirmation?.Reason : "A posição do mês ainda não foi confirmada."
            };
        }

        var intervals = matching
            .Where(x => x.CoverageStartDate is not null && x.CoverageEndDate is not null)
            .Select(x => (x.CoverageStartDate!.Value, x.CoverageEndDate!.Value))
            .ToList();
        var declaredCovered = CoverageIntervalMerger.CoversMonth(intervals, year, monthNumber);
        var present = matching.FirstOrDefault(document => DocumentTouchesMonth(document, recordsByDocument, month) || DeclaredTouchesMonth(document, month));
        var coveredPeriod = confirmation is not null || declaredCovered;
        return source with
        {
            Covered = coveredPeriod,
            ImportedDocumentId = present?.Id,
            ImportBatchId = present?.ImportBatchId,
            CoverageNote = coveredPeriod
                ? confirmation?.Reason
                : present is null
                    ? "Ainda não há documento confirmado para esta fonte."
                    : "O documento não declara o mês inteiro. Confirme a cobertura ou envie o período complementar."
        };
    }

    private async Task<List<ImportedDocument>> ConfirmedDocumentsAsync(CancellationToken cancellationToken)
    {
        var confirmed = await _db.ImportBatches
            .Where(x => x.Status == ImportBatchStatus.Confirmed)
            .Select(x => x.Id)
            .ToListAsync(cancellationToken);
        return await _db.ImportedDocuments.Where(x => confirmed.Contains(x.ImportBatchId)).ToListAsync(cancellationToken);
    }

    private static bool DocumentTouchesMonth(
        ImportedDocument document,
        IReadOnlyDictionary<Guid, List<ImportRecord>> recordsByDocument,
        string month)
    {
        if (DeclaredTouchesMonth(document, month))
        {
            return true;
        }

        if (document.ClosingBalanceDate is DateOnly closing && MonthOf(closing) == month)
        {
            return true;
        }

        return recordsByDocument.TryGetValue(document.Id, out var records)
            && records.Any(record => RecordInMonth(record, month));
    }

    private static bool DeclaredTouchesMonth(ImportedDocument document, string month) =>
        document.CoverageStartDate is DateOnly start
        && document.CoverageEndDate is DateOnly end
        && MonthOf(start).CompareTo(month) <= 0
        && MonthOf(end).CompareTo(month) >= 0;

    private static bool RecordInMonth(ImportRecord record, string month)
    {
        if (record.CreditCardId is not null && !string.IsNullOrWhiteSpace(record.CompetenceMonth))
        {
            return record.CompetenceMonth == month;
        }

        return record.TransactionDate is DateOnly date && MonthOf(date) == month;
    }

    private static bool SourceApplies(DateTimeOffset createdAt, DateTimeOffset updatedAt, bool isActive, string month)
    {
        _ = createdAt;
        if (isActive)
        {
            return true;
        }

        return MonthOf(DateOnly.FromDateTime(updatedAt.UtcDateTime)).CompareTo(month) >= 0;
    }

    private static bool MatchesFilter(
        ExpectedSourceState source,
        Guid? accountId,
        Guid? creditCardId,
        Guid? institutionId,
        Guid? holderUserId,
        IReadOnlyList<FinancialAccount> accounts,
        IReadOnlyList<CreditCard> cards)
    {
        if (accountId is Guid account && source.AccountId != account)
        {
            return false;
        }

        if (creditCardId is Guid card && source.CreditCardId != card)
        {
            return false;
        }

        if (institutionId is Guid institution && source.InstitutionId != institution)
        {
            return false;
        }

        if (holderUserId is not Guid holder)
        {
            return true;
        }

        if (source.AccountId is Guid sourceAccount)
        {
            var accountEntity = accounts.FirstOrDefault(x => x.Id == sourceAccount);
            return accountEntity is not null && (accountEntity.Ownership == AccountOwnership.Joint || accountEntity.OwnerUserId == holder);
        }

        return source.CreditCardId is Guid sourceCard && cards.Any(x => x.Id == sourceCard && x.HolderUserId == holder);
    }

    public static string SourceKey(Guid? accountId, Guid? creditCardId, FinancialDocumentType documentType) =>
        $"{(accountId is Guid account ? $"account:{account}" : $"card:{creditCardId}")}:{documentType}";

    private static string MonthOf(DateOnly date) => $"{date.Year:D4}-{date.Month:D2}";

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
}

public sealed record ExpectedSourceState(
    Guid InstitutionId,
    string InstitutionName,
    Guid? AccountId,
    Guid? CreditCardId,
    string TargetName,
    FinancialDocumentType DocumentType,
    bool Covered,
    Guid? ImportedDocumentId,
    Guid? ImportBatchId,
    string? CoverageNote);
