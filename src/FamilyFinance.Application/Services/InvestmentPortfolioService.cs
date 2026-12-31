using FamilyFinance.Application.Abstractions;
using FamilyFinance.Application.Common;
using FamilyFinance.Application.Contracts;
using FamilyFinance.Core.Entities;
using FamilyFinance.Core.Enums;
using FamilyFinance.Core.Import;
using FamilyFinance.Core.Investments;
using FamilyFinance.Core.Reporting;
using Microsoft.EntityFrameworkCore;

namespace FamilyFinance.Application.Services;

public sealed class InvestmentPortfolioService
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IAuditService _audit;
    private readonly DocumentCoverageService _coverage;

    public InvestmentPortfolioService(
        IAppDbContext db,
        ICurrentUser currentUser,
        IAuditService audit,
        DocumentCoverageService coverage)
    {
        _db = db;
        _currentUser = currentUser;
        _audit = audit;
        _coverage = coverage;
    }

    public async Task EnsureReplacementAllowedAsync(ImportBatch batch, bool replacePositions, CancellationToken cancellationToken)
    {
        foreach (var document in batch.Documents.Where(x => x.DocumentType == FinancialDocumentType.InvestmentPosition && x.AccountId is not null))
        {
            var referenceDate = document.Records
                .Where(x => x.IncludeOnConfirm && x.TransactionDate is not null)
                .Select(x => x.TransactionDate!.Value)
                .DefaultIfEmpty()
                .Max();
            if (referenceDate == default)
            {
                continue;
            }

            var current = await CurrentSnapshotAsync(document.AccountId!.Value, referenceDate, cancellationToken);
            if (current is not null && !replacePositions)
            {
                throw new ConflictException(
                    "Já existe posição vigente para esta conta e data. Revise a comparação e confirme a substituição explícita.");
            }
        }
    }

    public async Task<PositionReplacementPreviewDto> GetReplacementPreviewAsync(ImportBatch batch, CancellationToken cancellationToken)
    {
        var accounts = await _db.Accounts.ToDictionaryAsync(x => x.Id, x => x.Name, cancellationToken);
        var items = new List<PositionReplacementItemDto>();
        foreach (var document in batch.Documents.Where(x => x.DocumentType == FinancialDocumentType.InvestmentPosition && x.AccountId is not null))
        {
            var incoming = document.Records
                .Where(x => x.IncludeOnConfirm && x.Amount is not null && x.TransactionDate is not null)
                .ToList();
            if (incoming.Count == 0)
            {
                continue;
            }

            var referenceDate = incoming.Max(x => x.TransactionDate!.Value);
            var current = await CurrentSnapshotAsync(document.AccountId!.Value, referenceDate, cancellationToken);
            var currentHoldings = current is null
                ? []
                : await _db.InvestmentPositions
                    .Include(x => x.Asset)
                    .Where(x => x.SnapshotId == current.Id && !x.IsReversed)
                    .Select(x => new PositionReplacementHoldingDto(x.Asset.Name, x.MarketValue, x.Quantity, x.AppliedAmount))
                    .ToListAsync(cancellationToken);
            items.Add(new PositionReplacementItemDto(
                document.AccountId!.Value,
                accounts.GetValueOrDefault(document.AccountId.Value, "Conta de investimentos"),
                referenceDate,
                current is not null,
                currentHoldings.Sum(x => x.MarketValue),
                incoming.Sum(x => x.Amount!.Value),
                currentHoldings,
                incoming.Select(x => new PositionReplacementHoldingDto(x.OriginalDescription, x.Amount!.Value, x.Quantity, x.AppliedAmount)).ToList()));
        }

        return new PositionReplacementPreviewDto(items.Any(x => x.RequiresReplacement), items);
    }

    public async Task PersistConfirmedBatchAsync(Guid batchId, bool replacePositions, CancellationToken cancellationToken)
    {
        var batch = await _db.ImportBatches
            .Include(x => x.Documents)
            .ThenInclude(x => x.Records)
            .FirstAsync(x => x.Id == batchId, cancellationToken);
        var accounts = await _db.Accounts.ToDictionaryAsync(x => x.Id, cancellationToken);
        var now = DateTimeOffset.UtcNow;

        foreach (var document in batch.Documents.Where(x => x.DocumentType == FinancialDocumentType.InvestmentPosition && x.AccountId is not null))
        {
            var account = accounts[document.AccountId!.Value];
            var records = document.Records
                .Where(x => x.Status == ImportRecordStatus.Confirmed && x.Amount is not null && x.TransactionDate is not null)
                .ToList();
            if (records.Count == 0)
            {
                continue;
            }

            var referenceDate = records.Max(x => x.TransactionDate!.Value);
            var current = await CurrentSnapshotAsync(account.Id, referenceDate, cancellationToken);
            if (current is not null && current.ImportBatchId == batch.Id)
            {
                throw new ConflictException(
                    "O mesmo lote não pode gravar duas posições vigentes da mesma conta e data. Envie um arquivo por conta e data.");
            }

            if (current is not null && !replacePositions)
            {
                throw new ConflictException(
                    "Já existe posição vigente para esta conta e data. Revise a comparação e confirme a substituição explícita.");
            }

            var snapshot = new InvestmentPositionSnapshot
            {
                Id = Guid.NewGuid(),
                WorkspaceId = batch.WorkspaceId,
                AccountId = account.Id,
                ReferenceDate = referenceDate,
                ImportedDocumentId = document.Id,
                ImportBatchId = batch.Id,
                IsCurrent = true,
                Completeness = IsIncompletePosition(document.Notes)
                    ? PositionCompleteness.IncompleteUnrecognizedSection
                    : PositionCompleteness.Complete,
                CreatedAt = now,
                UpdatedAt = now
            };
            _db.InvestmentPositionSnapshots.Add(snapshot);

            if (current is not null)
            {
                current.IsCurrent = false;
                current.UpdatedAt = now;
                await _db.SaveChangesAsync(cancellationToken);
                current.ReplacedBySnapshotId = snapshot.Id;
                snapshot.ReplacedSnapshotId = current.Id;
                await _audit.WriteAsync("investment.position.replaced", nameof(InvestmentPositionSnapshot), snapshot.Id, cancellationToken);
            }

            foreach (var record in records)
            {
                var asset = await FindOrCreateAssetAsync(account, record, now, cancellationToken);
                var existing = await _db.InvestmentPositions.FirstOrDefaultAsync(
                    x => x.ImportRecordId == record.Id,
                    cancellationToken);
                if (existing is not null)
                {
                    existing.SnapshotId = snapshot.Id;
                    existing.IsReversed = false;
                    existing.UpdatedAt = now;
                    continue;
                }

                _db.InvestmentPositions.Add(new InvestmentPosition
                {
                    Id = Guid.NewGuid(),
                    WorkspaceId = batch.WorkspaceId,
                    AssetId = asset.Id,
                    AccountId = account.Id,
                    SnapshotId = snapshot.Id,
                    ReferenceDate = record.TransactionDate!.Value,
                    Quantity = record.Quantity,
                    AppliedAmount = record.AppliedAmount,
                    MarketValue = record.Amount!.Value,
                    NetAmount = record.NetAmount,
                    AllocationPercent = record.AllocationPercent,
                    ImportedDocumentId = document.Id,
                    ImportRecordId = record.Id,
                    ImportBatchId = batch.Id,
                    CreatedAt = now,
                    UpdatedAt = now
                });
            }
        }

        var investmentAccountIds = accounts.Values.Where(x => x.Kind == AccountKind.Investment).Select(x => x.Id).ToHashSet();
        var transactions = await _db.Transactions
            .Where(x => x.ImportBatchId == batch.Id && !x.IsReversed && x.AccountId != null && investmentAccountIds.Contains(x.AccountId.Value))
            .ToListAsync(cancellationToken);
        var contribution = await CalculateContributionsAsync(null, null, cancellationToken);
        foreach (var transaction in transactions)
        {
            if (await _db.InvestmentTransactions.AnyAsync(x => x.TransactionId == transaction.Id, cancellationToken))
            {
                continue;
            }

            _db.InvestmentTransactions.Add(new InvestmentTransaction
            {
                Id = Guid.NewGuid(),
                WorkspaceId = batch.WorkspaceId,
                AccountId = transaction.AccountId!.Value,
                TransactionId = transaction.Id,
                TransactionDate = transaction.TransactionDate,
                Amount = transaction.Amount,
                Direction = transaction.Direction,
                Kind = Classify(transaction, contribution),
                Description = transaction.OriginalDescription,
                ImportedDocumentId = transaction.ImportedDocumentId,
                ImportBatchId = batch.Id,
                CreatedAt = now,
                UpdatedAt = now
            });
        }

        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task ReverseBatchAsync(Guid batchId, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var snapshots = await _db.InvestmentPositionSnapshots.Where(x => x.ImportBatchId == batchId && !x.IsReversed).ToListAsync(cancellationToken);
        foreach (var snapshot in snapshots)
        {
            var laterCurrent = await _db.InvestmentPositionSnapshots.FirstOrDefaultAsync(
                x => x.AccountId == snapshot.AccountId
                    && x.ReferenceDate == snapshot.ReferenceDate
                    && x.IsCurrent
                    && !x.IsReversed
                    && x.Id != snapshot.Id,
                cancellationToken);
            if (laterCurrent is not null)
            {
                throw new ConflictException(
                    "Há uma posição posterior vigente nesta conta e data. Reverta a versão atual antes de reverter uma substituição intermediária.");
            }
        }

        foreach (var snapshot in snapshots)
        {
            snapshot.IsReversed = true;
            snapshot.IsCurrent = false;
            snapshot.UpdatedAt = now;
        }

        if (snapshots.Count > 0)
        {
            await _db.SaveChangesAsync(cancellationToken);
        }

        foreach (var snapshot in snapshots)
        {
            var previous = await _db.InvestmentPositionSnapshots
                .Where(x => x.AccountId == snapshot.AccountId
                    && x.ReferenceDate == snapshot.ReferenceDate
                    && !x.IsReversed
                    && x.Id != snapshot.Id)
                .OrderByDescending(x => x.CreatedAt)
                .ThenByDescending(x => x.Id)
                .FirstOrDefaultAsync(cancellationToken);
            if (previous is not null)
            {
                previous.IsCurrent = true;
                previous.ReplacedBySnapshotId = null;
                previous.UpdatedAt = now;
                await _audit.WriteAsync("investment.position.replacement-reversed", nameof(InvestmentPositionSnapshot), previous.Id, cancellationToken);
            }
        }

        var positions = await _db.InvestmentPositions.Where(x => x.ImportBatchId == batchId && !x.IsReversed).ToListAsync(cancellationToken);
        foreach (var position in positions)
        {
            position.IsReversed = true;
            position.UpdatedAt = now;
        }

        var movements = await _db.InvestmentTransactions.Where(x => x.ImportBatchId == batchId && !x.IsReversed).ToListAsync(cancellationToken);
        foreach (var movement in movements)
        {
            movement.IsReversed = true;
            movement.UpdatedAt = now;
        }

        if (positions.Count > 0 || movements.Count > 0 || snapshots.Count > 0)
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
    }

    public async Task ValidateCompletenessAsync(
        Guid snapshotId,
        ValidatePositionCompletenessRequest request,
        CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        if (string.IsNullOrWhiteSpace(request.Reason) || string.IsNullOrWhiteSpace(request.Evidence))
        {
            throw new ValidationAppException(new Dictionary<string, string[]>
            {
                ["reason"] = ["Informe a justificativa e a evidência da validação."]
            });
        }

        var snapshot = await _db.InvestmentPositionSnapshots.FirstOrDefaultAsync(x => x.Id == snapshotId && x.IsCurrent && !x.IsReversed, cancellationToken)
            ?? throw new NotFoundException("Posição não encontrada.");
        if (snapshot.Completeness != PositionCompleteness.IncompleteUnrecognizedSection)
        {
            throw new ConflictException("Só é possível validar uma posição vigente marcada como incompleta.");
        }

        var documentId = request.DocumentId ?? snapshot.ImportedDocumentId;
        if (documentId is Guid evidenceDocument)
        {
            var exists = await _db.ImportedDocuments.AnyAsync(x => x.Id == evidenceDocument, cancellationToken);
            if (!exists)
            {
                throw new NotFoundException("Documento de evidência não encontrado.");
            }
        }

        snapshot.Completeness = PositionCompleteness.ManuallyValidated;
        snapshot.CompletenessValidatedAt = DateTimeOffset.UtcNow;
        snapshot.CompletenessValidatedByUserId = _currentUser.UserId;
        snapshot.CompletenessValidationReason = request.Reason.Trim();
        snapshot.CompletenessValidationEvidence = request.Evidence.Trim();
        snapshot.CompletenessEvidenceDocumentId = documentId;
        snapshot.UpdatedAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);
        await _audit.WriteAsync("investment.position.completeness-validated", nameof(InvestmentPositionSnapshot), snapshot.Id, cancellationToken);
    }

    public async Task<IReadOnlyList<PositionSnapshotHistoryDto>> GetHistoryAsync(CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        var snapshots = await _db.InvestmentPositionSnapshots
            .OrderByDescending(x => x.ReferenceDate)
            .ThenByDescending(x => x.CreatedAt)
            .ToListAsync(cancellationToken);
        var accounts = await _db.Accounts.ToDictionaryAsync(x => x.Id, x => x.Name, cancellationToken);
        var positions = await _db.InvestmentPositions.Where(x => !x.IsReversed).ToListAsync(cancellationToken);
        return snapshots.Select(snapshot => new PositionSnapshotHistoryDto(
            snapshot.Id,
            snapshot.AccountId,
            accounts.GetValueOrDefault(snapshot.AccountId, "Conta de investimentos"),
            snapshot.ReferenceDate,
            snapshot.IsCurrent,
            snapshot.IsReversed,
            snapshot.Completeness.ToString(),
            snapshot.CreatedAt,
            positions.Where(x => x.SnapshotId == snapshot.Id).Sum(x => x.MarketValue))).ToList();
    }

    public async Task<InvestmentOverviewDto> GetAsync(DateOnly? asOf, CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        var snapshot = await LoadSnapshotAsync(asOf, cancellationToken);
        return snapshot.Overview;
    }

    public async Task<InvestmentReportSectionDto> GetReportSectionAsync(int year, int? month, CancellationToken cancellationToken)
    {
        var from = month is int selected ? new DateOnly(year, selected, 1) : new DateOnly(year, 1, 1);
        var to = month is int selectedMonth
            ? new DateOnly(year, selectedMonth, DateTime.DaysInMonth(year, selectedMonth))
            : new DateOnly(year, 12, 31);
        var overview = (await LoadSnapshotAsync(to, cancellationToken)).Overview;
        var periodContributions = await CalculateContributionsAsync(from, to, cancellationToken);
        if (!overview.HasPositions)
        {
            return new InvestmentReportSectionDto(
                false,
                "Ainda não há posição de investimentos confirmada.",
                null,
                null,
                null,
                periodContributions.Net,
                overview.NetContributions,
                null,
                null);
        }

        return new InvestmentReportSectionDto(
            true,
            overview.ReturnNote ?? "A carteira usa a última posição confirmada até o fim do período.",
            overview.MarketValue,
            overview.AppliedAmount,
            overview.FinancialWealth,
            periodContributions.Net,
            overview.NetContributions,
            overview.PeriodGain,
            overview.PeriodReturnPercent);
    }

    private async Task<(InvestmentOverviewDto Overview, IReadOnlyList<HoldingState> Holdings)> LoadSnapshotAsync(
        DateOnly? asOf,
        CancellationToken cancellationToken)
    {
        var accounts = await _db.Accounts.Include(x => x.Institution).ToListAsync(cancellationToken);
        var persisted = await LoadPersistedHoldingsAsync(cancellationToken);
        var persistedRecordIds = (await _db.InvestmentPositions
            .Where(x => x.ImportRecordId != null)
            .Select(x => x.ImportRecordId!.Value)
            .ToListAsync(cancellationToken)).ToHashSet();
        var reconstructed = await LoadRecordHoldingsAsync(persistedRecordIds, cancellationToken);
        var holdings = persisted.Concat(reconstructed)
            .Where(x => asOf is null || x.ReferenceDate <= asOf)
            .ToList();
        var latestDate = holdings.Count == 0 ? (DateOnly?)null : holdings.Max(x => x.ReferenceDate);
        var current = latestDate is DateOnly date
            ? holdings
                .GroupBy(x => x.AccountId)
                .SelectMany(group =>
                {
                    var accountDate = group.Max(x => x.ReferenceDate);
                    return group.Where(x => x.ReferenceDate == accountDate);
                })
                .ToList()
            : [];

        var documents = await _db.ImportedDocuments
            .Where(x => x.DocumentType == FinancialDocumentType.InvestmentPosition)
            .ToListAsync(cancellationToken);
        var confirmedBatchIds = await _db.ImportBatches
            .Where(x => x.Status == ImportBatchStatus.Confirmed)
            .Select(x => x.Id)
            .ToListAsync(cancellationToken);
        var confirmed = confirmedBatchIds.ToHashSet();
        var currentDocumentIds = current
            .Select(x => x.ImportedDocumentId)
            .Where(x => x is not null)
            .Select(x => x!.Value)
            .ToHashSet();
        var availableCash = documents
            .Where(x => confirmed.Contains(x.ImportBatchId)
                && x.AvailableBalance is not null
                && (currentDocumentIds.Count == 0
                    ? asOf is null || (x.ClosingBalanceDate ?? DateOnly.MinValue) <= asOf
                    : currentDocumentIds.Contains(x.Id)))
            .GroupBy(x => x.AccountId)
            .Select(group => group.OrderByDescending(x => x.ClosingBalanceDate).First())
            .Sum(x => x.AvailableBalance ?? 0m);

        var contribution = await CalculateContributionsAsync(null, asOf, cancellationToken);
        var movements = await LoadMovementsAsync(asOf, contribution, cancellationToken);
        var market = current.Sum(x => x.MarketValue);
        var appliedValues = current.Where(x => x.AppliedAmount is not null).Select(x => x.AppliedAmount!.Value).ToList();
        decimal? applied = appliedValues.Count == 0 ? null : appliedValues.Sum();
        var previousDate = holdings.Select(x => x.ReferenceDate).Where(x => latestDate is null || x < latestDate).DefaultIfEmpty().Max();
        decimal? gain = null;
        decimal? percent = null;
        string? returnNote = "A rentabilidade só aparece quando houver duas posições confirmadas e os fluxos externos do intervalo.";
        var incomplete = await HasIncompleteCurrentPositionsAsync(asOf, cancellationToken);
        if (latestDate is DateOnly end && previousDate != default && previousDate < end && !contribution.IsPartial && !incomplete)
        {
            var startHoldings = holdings
                .GroupBy(x => x.AccountId)
                .SelectMany(group =>
                {
                    var accountDate = group.Where(x => x.ReferenceDate <= previousDate).Select(x => x.ReferenceDate).DefaultIfEmpty().Max();
                    return accountDate == default ? [] : group.Where(x => x.ReferenceDate == accountDate);
                })
                .ToList();
            if (startHoldings.Count > 0)
            {
                var startAccounts = startHoldings.Select(x => x.AccountId).ToHashSet();
                var endAccounts = current.Select(x => x.AccountId).ToHashSet();
                if (!startAccounts.SetEquals(endAccounts))
                {
                    returnNote = "A rentabilidade fica indisponível porque as duas posições não cobrem as mesmas contas.";
                }
                else if (!await InvestmentMovementsCoveredAsync(previousDate, end, startAccounts, cancellationToken))
                {
                    returnNote = "A rentabilidade fica indisponível porque o extrato de movimentações do intervalo ainda não está conferido. Ausência de extrato não comprova fluxo zero.";
                }
                else
                {
                    var startCash = await AvailableCashAsync(previousDate, cancellationToken);
                    var startWealth = startHoldings.Sum(x => x.MarketValue) + startCash;
                    var endWealth = market + availableCash;
                    var netFlow = await CalculateContributionsAsync(previousDate.AddDays(1), end, cancellationToken);
                    gain = InvestmentMath.Gain(startWealth, endWealth, netFlow.Net);
                    percent = InvestmentMath.PeriodReturnPercent(startWealth, endWealth, netFlow.Net);
                    returnNote = InvestmentMath.MethodologyNote;
                }
            }
        }
        else if (latestDate is not null && previousDate != default && previousDate >= latestDate)
        {
            returnNote = "A rentabilidade fica indisponível porque não há duas posições distintas e comparáveis.";
        }
        else if (incomplete)
        {
            returnNote = "A posição pode estar incompleta. A rentabilidade definitiva só aparece depois da validação.";
        }

        var notes = new List<string>
        {
            "A posição usa o relatório confirmado da conta de investimentos. Quantidade, valor aplicado e classe só aparecem quando o arquivo observado os informa.",
            "Aportes e resgates externos seguem o mesmo critério do dashboard. Aplicação, resgate interno, rendimento e dividendo não entram como dinheiro novo."
        };
        if (current.Count == 0)
        {
            notes.Add("Ainda não há posição confirmada. Importe o relatório de investimentos para acompanhar a carteira.");
        }

        if (contribution.IsPartial)
        {
            notes.Add("Os aportes ficam parciais enquanto houver natureza pendente ou data da conta de investimento ausente.");
        }

        if (incomplete)
        {
            notes.Add("Há seção não reconhecida na posição. A carteira não deve ser tratada como integralmente conferida sem validação.");
        }

        notes.Add(InvestmentMath.MethodologyNote);

        var overview = new InvestmentOverviewDto(
            latestDate,
            current.Count > 0,
            contribution.IsPartial,
            incomplete,
            market,
            applied,
            availableCash,
            market + availableCash,
            contribution.Gross,
            contribution.ExternalRedemptions,
            contribution.Net,
            movements.Where(x => x.Kind == InvestmentMovementKind.Yield).Sum(x => x.Amount),
            movements.Where(x => x.Kind == InvestmentMovementKind.Dividend).Sum(x => x.Amount),
            gain,
            percent,
            returnNote,
            current.Select(ToHoldingDto).ToList(),
            Slice(current, x => x.AssetClass),
            Slice(current, x => x.InstitutionName),
            BuildEvolution(holdings, movements),
            movements,
            notes);
        return (overview, current);
    }

    private async Task<List<HoldingState>> LoadPersistedHoldingsAsync(CancellationToken cancellationToken)
    {
        var currentSnapshotIds = await _db.InvestmentPositionSnapshots
            .Where(x => x.IsCurrent && !x.IsReversed)
            .Select(x => x.Id)
            .ToListAsync(cancellationToken);
        var currentIds = currentSnapshotIds.ToHashSet();
        var rows = await _db.InvestmentPositions
            .Where(x => !x.IsReversed && (x.SnapshotId == null || currentIds.Contains(x.SnapshotId.Value)))
            .Include(x => x.Asset)
            .ThenInclude(x => x.Account)
            .ThenInclude(x => x.Institution)
            .ToListAsync(cancellationToken);
        var documents = await _db.ImportedDocuments.ToDictionaryAsync(x => x.Id, x => x.OriginalFileName, cancellationToken);
        return rows.Select(x => new HoldingState(
            x.AssetId,
            x.AccountId,
            x.Asset.Account.Name,
            x.Asset.InstitutionId,
            x.Asset.Account.Institution.Name,
            x.Asset.HolderUserId,
            x.Asset.Name,
            x.Asset.AssetClass,
            x.ReferenceDate,
            x.Quantity,
            x.AppliedAmount,
            x.MarketValue,
            x.NetAmount,
            x.AllocationPercent,
            x.ImportedDocumentId,
            x.ImportedDocumentId is Guid documentId && documents.TryGetValue(documentId, out var fileName) ? fileName : null,
            x.ImportRecordId)).ToList();
    }

    private async Task<List<HoldingState>> LoadRecordHoldingsAsync(HashSet<Guid> persistedRecordIds, CancellationToken cancellationToken)
    {
        var batches = await _db.ImportBatches
            .Where(x => x.Status == ImportBatchStatus.Confirmed)
            .Select(x => x.Id)
            .ToListAsync(cancellationToken);
        var confirmed = batches.ToHashSet();
        var documents = await _db.ImportedDocuments
            .Include(x => x.Records)
            .Where(x => x.DocumentType == FinancialDocumentType.InvestmentPosition && x.AccountId != null)
            .ToListAsync(cancellationToken);
        var snapshottedDocuments = (await _db.InvestmentPositionSnapshots
            .Where(x => x.ImportedDocumentId != null)
            .Select(x => x.ImportedDocumentId!.Value)
            .ToListAsync(cancellationToken)).ToHashSet();
        var accounts = await _db.Accounts.Include(x => x.Institution).ToDictionaryAsync(x => x.Id, cancellationToken);
        var holdings = new List<HoldingState>();
        foreach (var document in documents.Where(x => confirmed.Contains(x.ImportBatchId) && !snapshottedDocuments.Contains(x.Id)))
        {
            if (!accounts.TryGetValue(document.AccountId!.Value, out var account))
            {
                continue;
            }

            foreach (var record in document.Records.Where(x => x.Status == ImportRecordStatus.Confirmed && x.Amount is not null && x.TransactionDate is not null && !persistedRecordIds.Contains(x.Id)))
            {
                holdings.Add(new HoldingState(
                    record.Id,
                    account.Id,
                    account.Name,
                    account.InstitutionId,
                    account.Institution.Name,
                    account.OwnerUserId,
                    record.OriginalDescription,
                    string.IsNullOrWhiteSpace(record.AssetClass) ? "Classe não informada" : record.AssetClass,
                    record.TransactionDate!.Value,
                    record.Quantity,
                    record.AppliedAmount,
                    record.Amount!.Value,
                    record.NetAmount,
                    record.AllocationPercent,
                    document.Id,
                    document.OriginalFileName,
                    record.Id));
            }
        }

        return holdings
            .GroupBy(x => new { x.AccountId, x.ReferenceDate })
            .SelectMany(group =>
            {
                var documentId = group.Select(x => x.ImportedDocumentId).FirstOrDefault(x => x is not null);
                return documentId is null ? group : group.Where(x => x.ImportedDocumentId == documentId);
            })
            .ToList();
    }

    private async Task<List<InvestmentMovementDto>> LoadMovementsAsync(
        DateOnly? asOf,
        ExternalContributionResult contribution,
        CancellationToken cancellationToken)
    {
        var accounts = await _db.Accounts.ToDictionaryAsync(x => x.Id, x => x.Name, cancellationToken);
        var documents = await _db.ImportedDocuments.ToDictionaryAsync(x => x.Id, x => x.OriginalFileName, cancellationToken);
        var investmentAccountIds = (await _db.Accounts.Where(x => x.Kind == AccountKind.Investment).Select(x => x.Id).ToListAsync(cancellationToken)).ToHashSet();
        var persisted = await _db.InvestmentTransactions
            .Where(x => !x.IsReversed && (asOf == null || x.TransactionDate <= asOf))
            .ToListAsync(cancellationToken);
        var persistedByTransaction = persisted
            .Where(x => x.TransactionId is not null)
            .GroupBy(x => x.TransactionId!.Value)
            .ToDictionary(group => group.Key, group => group.OrderByDescending(x => x.CreatedAt).First());
        var transactions = await _db.Transactions
            .Where(x => !x.IsReversed && x.AccountId != null && investmentAccountIds.Contains(x.AccountId.Value) && (asOf == null || x.TransactionDate <= asOf))
            .ToListAsync(cancellationToken);
        var liveIds = transactions.Select(x => x.Id).ToHashSet();
        var movements = transactions
            .Select(transaction =>
            {
                persistedByTransaction.TryGetValue(transaction.Id, out var persistedRow);
                return ToMovementDto(transaction, persistedRow, contribution, accounts, documents);
            })
            .ToList();
        var missingIds = persisted
            .Where(x => x.TransactionId is Guid id && !liveIds.Contains(id))
            .Select(x => x.TransactionId!.Value)
            .Distinct()
            .ToList();
        var linked = missingIds.Count == 0
            ? new Dictionary<Guid, Transaction>()
            : await _db.Transactions.Where(x => missingIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, cancellationToken);

        foreach (var orphan in persisted.Where(x => x.TransactionId is null || !liveIds.Contains(x.TransactionId.Value)))
        {
            if (orphan.TransactionId is Guid transactionId)
            {
                if (!linked.TryGetValue(transactionId, out var transaction) || transaction.IsReversed)
                {
                    continue;
                }

                movements.Add(ToMovementDto(transaction, orphan, contribution, accounts, documents));
                continue;
            }

            movements.Add(new InvestmentMovementDto(
                orphan.Id,
                orphan.TransactionDate,
                orphan.Description,
                orphan.Amount,
                orphan.Direction,
                orphan.Kind,
                accounts.GetValueOrDefault(orphan.AccountId, "Conta de investimentos"),
                orphan.TransactionId,
                orphan.ImportedDocumentId,
                orphan.ImportedDocumentId is Guid documentId && documents.TryGetValue(documentId, out var fileName) ? fileName : null));
        }

        return movements
            .OrderByDescending(x => x.TransactionDate)
            .ThenBy(x => x.Description)
            .ToList();
    }

    private static InvestmentMovementDto ToMovementDto(
        Transaction transaction,
        InvestmentTransaction? persisted,
        ExternalContributionResult contribution,
        IReadOnlyDictionary<Guid, string> accounts,
        IReadOnlyDictionary<Guid, string> documents)
    {
        var kind = Classify(transaction, contribution);
        var amount = kind is InvestmentMovementKind.Contribution or InvestmentMovementKind.ExternalRedemption
            ? contribution.RecognizedAmount(transaction.Id, transaction.Amount)
            : transaction.Amount;
        return new(
            persisted?.Id ?? transaction.Id,
            transaction.TransactionDate,
            transaction.OriginalDescription,
            amount,
            transaction.Direction,
            kind,
            accounts.GetValueOrDefault(transaction.AccountId!.Value, "Conta de investimentos"),
            transaction.Id,
            transaction.ImportedDocumentId,
            transaction.ImportedDocumentId is Guid documentId && documents.TryGetValue(documentId, out var fileName) ? fileName : null);
    }

    private async Task<ExternalContributionResult> CalculateContributionsAsync(DateOnly? from, DateOnly? to, CancellationToken cancellationToken)
    {
        var accounts = await _db.Accounts.ToDictionaryAsync(x => x.Id, cancellationToken);
        var transactions = await _db.Transactions.Where(x => !x.IsReversed && x.AccountId != null).ToListAsync(cancellationToken);
        var links = await _db.TransactionReconciliations
            .Where(x => x.Status == ReconciliationStatus.Confirmed && x.Kind == ReconciliationKind.InternalTransfer)
            .ToListAsync(cancellationToken);
        var movements = transactions.Select(x => ContributionReviewService.ToMovement(x, accounts)).ToList();
        return ExternalContributionCalculator.Calculate(
            movements,
            links.Select(x => new ContributionLink(x.LeftTransactionId, x.RightTransactionId, x.Kind, x.Status, x.Amount)).ToList(),
            from,
            to);
    }

    private async Task<InvestmentPositionSnapshot?> CurrentSnapshotAsync(
        Guid accountId,
        DateOnly referenceDate,
        CancellationToken cancellationToken)
        => await _db.InvestmentPositionSnapshots.FirstOrDefaultAsync(
            x => x.AccountId == accountId && x.ReferenceDate == referenceDate && x.IsCurrent && !x.IsReversed,
            cancellationToken);

    private static bool IsIncompletePosition(string? notes)
        => !string.IsNullOrWhiteSpace(notes)
            && notes.Contains("ainda não possui layout observado", StringComparison.OrdinalIgnoreCase);

    private async Task<bool> InvestmentMovementsCoveredAsync(
        DateOnly from,
        DateOnly to,
        IReadOnlyCollection<Guid> accountIds,
        CancellationToken cancellationToken)
    {
        foreach (var accountId in accountIds)
        {
            var cursor = new DateOnly(from.Year, from.Month, 1);
            var last = new DateOnly(to.Year, to.Month, 1);
            while (cursor <= last)
            {
                var month = $"{cursor.Year:D4}-{cursor.Month:D2}";
                var source = (await _coverage.EvaluateMonthAsync(month, cancellationToken))
                    .FirstOrDefault(x => x.AccountId == accountId && x.DocumentType == FinancialDocumentType.InvestmentMovements);
                if (source is null || !source.Covered)
                {
                    return false;
                }

                cursor = cursor.AddMonths(1);
            }
        }

        return accountIds.Count > 0;
    }

    private async Task<bool> HasIncompleteCurrentPositionsAsync(DateOnly? asOf, CancellationToken cancellationToken)
    {
        var snapshots = await _db.InvestmentPositionSnapshots
            .Where(x => !x.IsReversed && (asOf == null || x.ReferenceDate <= asOf))
            .ToListAsync(cancellationToken);
        return snapshots
            .GroupBy(x => x.AccountId)
            .Select(group => group.OrderByDescending(x => x.ReferenceDate).ThenByDescending(x => x.CreatedAt).First())
            .Any(x => x.Completeness == PositionCompleteness.IncompleteUnrecognizedSection);
    }

    private async Task<decimal> AvailableCashAsync(DateOnly asOf, CancellationToken cancellationToken)
    {
        var snapshots = await _db.InvestmentPositionSnapshots
            .Where(x => x.IsCurrent && !x.IsReversed && x.ReferenceDate <= asOf)
            .ToListAsync(cancellationToken);
        var latest = snapshots
            .GroupBy(x => x.AccountId)
            .Select(group => group.OrderByDescending(x => x.ReferenceDate).First())
            .ToList();
        var documentIds = latest.Where(x => x.ImportedDocumentId is not null).Select(x => x.ImportedDocumentId!.Value).ToList();
        if (documentIds.Count == 0)
        {
            return 0m;
        }

        return await _db.ImportedDocuments
            .Where(x => documentIds.Contains(x.Id) && x.AvailableBalance != null)
            .SumAsync(x => x.AvailableBalance ?? 0m, cancellationToken);
    }

    private async Task<InvestmentAsset> FindOrCreateAssetAsync(
        FinancialAccount account,
        ImportRecord record,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var name = record.OriginalDescription;
        var assetClass = string.IsNullOrWhiteSpace(record.AssetClass) ? "Classe não informada" : record.AssetClass;
        var asset = await _db.InvestmentAssets.FirstOrDefaultAsync(
            x => x.AccountId == account.Id && x.Name == name,
            cancellationToken);
        if (asset is null)
        {
            asset = new InvestmentAsset
            {
                Id = Guid.NewGuid(),
                WorkspaceId = account.WorkspaceId,
                AccountId = account.Id,
                InstitutionId = account.InstitutionId,
                HolderUserId = account.OwnerUserId,
                Name = name,
                AssetClass = assetClass,
                CreatedAt = now,
                UpdatedAt = now
            };
            _db.InvestmentAssets.Add(asset);
            await _db.SaveChangesAsync(cancellationToken);
            return asset;
        }

        asset.AssetClass = assetClass;
        asset.HolderUserId = account.OwnerUserId;
        asset.UpdatedAt = now;
        return asset;
    }

    private static InvestmentMovementKind Classify(Transaction transaction, ExternalContributionResult contribution)
    {
        if (contribution.GrossIds.Contains(transaction.Id))
        {
            return InvestmentMovementKind.Contribution;
        }

        if (contribution.RedemptionIds.Contains(transaction.Id))
        {
            return InvestmentMovementKind.ExternalRedemption;
        }

        var normalized = transaction.NormalizedDescription;
        if (FinancialNatureRules.LooksLikeInvestmentDividend(normalized))
        {
            return InvestmentMovementKind.Dividend;
        }

        if (FinancialNatureRules.LooksLikeInvestmentYield(normalized))
        {
            return InvestmentMovementKind.Yield;
        }

        if (FinancialNatureRules.LooksLikeInvestmentMaturity(normalized))
        {
            return InvestmentMovementKind.Maturity;
        }

        if (FinancialNatureRules.LooksLikeInvestmentApplication(normalized))
        {
            return InvestmentMovementKind.Application;
        }

        if (FinancialNatureRules.LooksLikeInvestmentRedemption(normalized))
        {
            return InvestmentMovementKind.InternalRedemption;
        }

        if (FinancialNatureRules.LooksLikeInternalTransfer(normalized) || transaction.Kind == TransactionKind.Transfer)
        {
            return InvestmentMovementKind.Transfer;
        }

        return InvestmentMovementKind.Other;
    }

    private static IReadOnlyList<InvestmentSliceDto> Slice(IReadOnlyList<HoldingState> holdings, Func<HoldingState, string> key)
    {
        var total = holdings.Sum(x => x.MarketValue);
        return holdings
            .GroupBy(key)
            .Select(group =>
            {
                var amount = group.Sum(x => x.MarketValue);
                var share = total == 0 ? 0 : Math.Round(amount / total * 100m, 1, MidpointRounding.AwayFromZero);
                return new InvestmentSliceDto(group.Key, amount, share);
            })
            .OrderByDescending(x => x.Amount)
            .ToList();
    }

    private static IReadOnlyList<InvestmentEvolutionPointDto> BuildEvolution(
        IReadOnlyList<HoldingState> holdings,
        IReadOnlyList<InvestmentMovementDto> movements)
    {
        return holdings
            .GroupBy(x => x.ReferenceDate)
            .OrderBy(x => x.Key)
            .Select(group =>
            {
                var applied = group.Where(x => x.AppliedAmount is not null).Select(x => x.AppliedAmount!.Value).ToList();
                var contributed = movements
                    .Where(x => x.TransactionDate <= group.Key && x.Kind is InvestmentMovementKind.Contribution or InvestmentMovementKind.ExternalRedemption)
                    .Sum(x => x.Kind == InvestmentMovementKind.Contribution ? x.Amount : -x.Amount);
                return new InvestmentEvolutionPointDto(
                    group.Key,
                    group.Sum(x => x.MarketValue),
                    applied.Count == 0 ? null : applied.Sum(),
                    contributed);
            })
            .ToList();
    }

    private static InvestmentHoldingDto ToHoldingDto(HoldingState holding) =>
        new(
            holding.AssetId,
            holding.AccountId,
            holding.AccountName,
            holding.InstitutionId,
            holding.InstitutionName,
            holding.HolderUserId,
            holding.Name,
            holding.AssetClass,
            holding.ReferenceDate,
            holding.Quantity,
            holding.AppliedAmount,
            holding.MarketValue,
            holding.NetAmount,
            holding.AllocationPercent,
            holding.ImportedDocumentId,
            holding.OriginalFileName);

    private void EnsureWorkspace()
    {
        if (_currentUser.WorkspaceId is null)
        {
            throw new ForbiddenException("Workspace não selecionado.");
        }
    }

    private sealed record HoldingState(
        Guid AssetId,
        Guid AccountId,
        string AccountName,
        Guid InstitutionId,
        string InstitutionName,
        Guid? HolderUserId,
        string Name,
        string AssetClass,
        DateOnly ReferenceDate,
        decimal? Quantity,
        decimal? AppliedAmount,
        decimal MarketValue,
        decimal? NetAmount,
        decimal? AllocationPercent,
        Guid? ImportedDocumentId,
        string? OriginalFileName,
        Guid? ImportRecordId);
}
