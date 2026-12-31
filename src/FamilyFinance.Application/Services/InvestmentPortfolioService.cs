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

    public InvestmentPortfolioService(IAppDbContext db, ICurrentUser currentUser)
    {
        _db = db;
        _currentUser = currentUser;
    }

    public async Task PersistConfirmedBatchAsync(Guid batchId, CancellationToken cancellationToken)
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
            foreach (var record in document.Records.Where(x => x.Status == ImportRecordStatus.Confirmed && x.Amount is not null && x.TransactionDate is not null))
            {
                var asset = await FindOrCreateAssetAsync(account, record, now, cancellationToken);
                var existing = await _db.InvestmentPositions.FirstOrDefaultAsync(
                    x => x.ImportRecordId == record.Id,
                    cancellationToken);
                if (existing is not null)
                {
                    continue;
                }

                _db.InvestmentPositions.Add(new InvestmentPosition
                {
                    Id = Guid.NewGuid(),
                    WorkspaceId = batch.WorkspaceId,
                    AssetId = asset.Id,
                    AccountId = account.Id,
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

        if (positions.Count > 0 || movements.Count > 0)
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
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
        if (!overview.HasPositions)
        {
            return new InvestmentReportSectionDto(
                false,
                "Ainda não há posição de investimentos confirmada.",
                null,
                null,
                null,
                overview.NetContributions,
                null,
                null);
        }

        var start = await LoadSnapshotAsync(from.AddDays(-1), cancellationToken);
        decimal? gain = null;
        decimal? percent = null;
        var note = overview.ReturnNote ?? "A carteira usa a última posição confirmada até o fim do período.";
        if (start.Overview.HasPositions)
        {
            var netFlow = overview.NetContributions - start.Overview.NetContributions;
            gain = InvestmentMath.Gain(start.Overview.MarketValue, overview.MarketValue, netFlow);
            percent = InvestmentMath.PeriodReturnPercent(start.Overview.MarketValue, overview.MarketValue, netFlow);
            note = "A rentabilidade desconta aportes e resgates externos. A variação patrimonial sozinha não entra como rendimento.";
        }

        return new InvestmentReportSectionDto(
            true,
            note,
            overview.MarketValue,
            overview.AppliedAmount,
            overview.FinancialWealth,
            overview.NetContributions,
            gain,
            percent);
    }

    private async Task<(InvestmentOverviewDto Overview, IReadOnlyList<HoldingState> Holdings)> LoadSnapshotAsync(
        DateOnly? asOf,
        CancellationToken cancellationToken)
    {
        var accounts = await _db.Accounts.Include(x => x.Institution).ToListAsync(cancellationToken);
        var persisted = await LoadPersistedHoldingsAsync(cancellationToken);
        var reconstructed = await LoadRecordHoldingsAsync(persisted.Select(x => x.ImportRecordId).Where(x => x is not null).Select(x => x!.Value).ToHashSet(), cancellationToken);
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
        var availableCash = documents
            .Where(x => confirmed.Contains(x.ImportBatchId) && x.AvailableBalance is not null && (asOf is null || (x.ClosingBalanceDate ?? DateOnly.MinValue) <= asOf))
            .GroupBy(x => x.AccountId)
            .Select(group => group.OrderByDescending(x => x.ClosingBalanceDate).First())
            .Sum(x => x.AvailableBalance ?? 0m);

        var movements = await LoadMovementsAsync(asOf, cancellationToken);
        var contribution = await CalculateContributionsAsync(null, asOf, cancellationToken);
        var market = current.Sum(x => x.MarketValue);
        var appliedValues = current.Where(x => x.AppliedAmount is not null).Select(x => x.AppliedAmount!.Value).ToList();
        decimal? applied = appliedValues.Count == 0 ? null : appliedValues.Sum();
        var previousDate = holdings.Select(x => x.ReferenceDate).Where(x => latestDate is null || x < latestDate).DefaultIfEmpty().Max();
        decimal? gain = null;
        decimal? percent = null;
        string? returnNote = "A rentabilidade só aparece quando houver duas posições confirmadas e os fluxos externos do intervalo.";
        if (latestDate is DateOnly end && previousDate != default)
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
                var startValue = startHoldings.Sum(x => x.MarketValue);
                var startContributions = await CalculateContributionsAsync(null, previousDate, cancellationToken);
                var netFlow = contribution.Net - startContributions.Net;
                gain = InvestmentMath.Gain(startValue, market, netFlow);
                percent = InvestmentMath.PeriodReturnPercent(startValue, market, netFlow);
                returnNote = "A rentabilidade do intervalo desconta aportes e resgates externos. A variação do saldo sozinha não é tratada como rendimento.";
            }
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
            notes.Add("Os aportes ficam parciais enquanto houver natureza pendente.");
        }

        var overview = new InvestmentOverviewDto(
            latestDate,
            current.Count > 0,
            contribution.IsPartial,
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
        var rows = await _db.InvestmentPositions
            .Where(x => !x.IsReversed)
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
        var accounts = await _db.Accounts.Include(x => x.Institution).ToDictionaryAsync(x => x.Id, cancellationToken);
        var holdings = new List<HoldingState>();
        foreach (var document in documents.Where(x => confirmed.Contains(x.ImportBatchId)))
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

        return holdings;
    }

    private async Task<List<InvestmentMovementDto>> LoadMovementsAsync(DateOnly? asOf, CancellationToken cancellationToken)
    {
        var persisted = await _db.InvestmentTransactions.Where(x => !x.IsReversed && (asOf == null || x.TransactionDate <= asOf)).ToListAsync(cancellationToken);
        var accounts = await _db.Accounts.ToDictionaryAsync(x => x.Id, x => x.Name, cancellationToken);
        var documents = await _db.ImportedDocuments.ToDictionaryAsync(x => x.Id, x => x.OriginalFileName, cancellationToken);
        if (persisted.Count > 0)
        {
            return persisted
                .OrderByDescending(x => x.TransactionDate)
                .Select(x => new InvestmentMovementDto(
                    x.Id,
                    x.TransactionDate,
                    x.Description,
                    x.Amount,
                    x.Direction,
                    x.Kind,
                    accounts.GetValueOrDefault(x.AccountId, "Conta de investimentos"),
                    x.TransactionId,
                    x.ImportedDocumentId,
                    x.ImportedDocumentId is Guid documentId && documents.TryGetValue(documentId, out var fileName) ? fileName : null))
                .ToList();
        }

        var investmentAccountIds = (await _db.Accounts.Where(x => x.Kind == AccountKind.Investment).Select(x => x.Id).ToListAsync(cancellationToken)).ToHashSet();
        var contribution = await CalculateContributionsAsync(null, asOf, cancellationToken);
        var transactions = await _db.Transactions
            .Where(x => !x.IsReversed && x.AccountId != null && investmentAccountIds.Contains(x.AccountId.Value) && (asOf == null || x.TransactionDate <= asOf))
            .ToListAsync(cancellationToken);
        return transactions
            .OrderByDescending(x => x.TransactionDate)
            .Select(x => new InvestmentMovementDto(
                x.Id,
                x.TransactionDate,
                x.OriginalDescription,
                x.Amount,
                x.Direction,
                Classify(x, contribution),
                accounts.GetValueOrDefault(x.AccountId!.Value, "Conta de investimentos"),
                x.Id,
                x.ImportedDocumentId,
                x.ImportedDocumentId is Guid documentId && documents.TryGetValue(documentId, out var fileName) ? fileName : null))
            .ToList();
    }

    private async Task<ExternalContributionResult> CalculateContributionsAsync(DateOnly? from, DateOnly? to, CancellationToken cancellationToken)
    {
        var accounts = await _db.Accounts.ToDictionaryAsync(x => x.Id, cancellationToken);
        var query = _db.Transactions.Where(x => !x.IsReversed && x.AccountId != null);
        if (from is DateOnly start)
        {
            query = query.Where(x => x.TransactionDate >= start);
        }

        if (to is DateOnly end)
        {
            query = query.Where(x => x.TransactionDate <= end);
        }

        var transactions = await query.ToListAsync(cancellationToken);
        var ids = transactions.Select(x => x.Id).ToHashSet();
        var links = await _db.TransactionReconciliations
            .Where(x => x.Status == ReconciliationStatus.Confirmed && x.Kind == ReconciliationKind.InternalTransfer)
            .Where(x => ids.Contains(x.LeftTransactionId) || ids.Contains(x.RightTransactionId))
            .ToListAsync(cancellationToken);
        var relatedIds = links.SelectMany(x => new[] { x.LeftTransactionId, x.RightTransactionId }).Where(id => !ids.Contains(id)).Distinct().ToList();
        var related = relatedIds.Count == 0
            ? []
            : await _db.Transactions.Where(x => relatedIds.Contains(x.Id) && !x.IsReversed).ToListAsync(cancellationToken);
        var movements = transactions.Concat(related).Select(x => ContributionReviewService.ToMovement(x, accounts)).ToList();
        return ExternalContributionCalculator.Calculate(
            movements,
            links.Select(x => new ContributionLink(x.LeftTransactionId, x.RightTransactionId, x.Kind, x.Status, x.Amount)).ToList());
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
