using FamilyFinance.Application.Abstractions;
using FamilyFinance.Application.Common;
using FamilyFinance.Application.Contracts;
using FamilyFinance.Core.Entities;
using FamilyFinance.Core.Enums;
using FamilyFinance.Core.NetWorth;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace FamilyFinance.Application.Services;

public sealed class NetWorthService
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IAuditService _audit;
    private readonly IUserDirectory _users;
    private readonly InvestmentPortfolioService _investments;
    private readonly IValidator<UpsertPatrimonialAssetRequest> _assetValidator;
    private readonly IValidator<UpsertLiabilityRequest> _liabilityValidator;
    private readonly IValidator<UpsertValuationRequest> _valuationValidator;

    public NetWorthService(
        IAppDbContext db,
        ICurrentUser currentUser,
        IAuditService audit,
        IUserDirectory users,
        InvestmentPortfolioService investments,
        IValidator<UpsertPatrimonialAssetRequest> assetValidator,
        IValidator<UpsertLiabilityRequest> liabilityValidator,
        IValidator<UpsertValuationRequest> valuationValidator)
    {
        _db = db;
        _currentUser = currentUser;
        _audit = audit;
        _users = users;
        _investments = investments;
        _assetValidator = assetValidator;
        _liabilityValidator = liabilityValidator;
        _valuationValidator = valuationValidator;
    }

    public async Task<NetWorthOverviewDto> GetAsync(DateOnly? asOf, CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        var snapshotDate = asOf ?? BrazilToday();
        var composition = await ComposeAsync(snapshotDate, cancellationToken);
        var assets = await LoadAssetsAsync(snapshotDate, cancellationToken);
        var liabilities = await LoadLiabilitiesAsync(snapshotDate, cancellationToken);
        var evolution = await BuildEvolutionAsync(snapshotDate, cancellationToken);

        return new NetWorthOverviewDto(
            snapshotDate,
            composition.HasData,
            composition.IndicatorsPartial,
            composition.HasData ? composition.TotalAssets : null,
            composition.HasData ? composition.TotalLiabilities : null,
            composition.HasData ? composition.NetWorth : null,
            composition.BankCash,
            composition.Investments,
            composition.ManualAssets,
            composition.ReferencedAssets,
            assets,
            liabilities,
            evolution,
            composition.Notes);
    }

    public async Task<NetWorthReportSectionDto> GetReportSectionAsync(int year, int? month, CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        var to = month is int selectedMonth
            ? new DateOnly(year, selectedMonth, DateTime.DaysInMonth(year, selectedMonth))
            : new DateOnly(year, 12, 31);
        var overview = await GetAsync(to, cancellationToken);
        if (!overview.HasData)
        {
            return new NetWorthReportSectionDto(
                false,
                "Ainda não há patrimônio líquido para este período. Cadastre um bem ou um passivo, ou importe uma posição de investimentos.",
                null,
                null,
                null,
                null,
                null);
        }

        return new NetWorthReportSectionDto(
            true,
            "O patrimônio líquido usa o fim do período. Investimentos entram por referência. Conta corrente e poupança não entram no total.",
            overview.TotalAssets,
            overview.TotalLiabilities,
            overview.NetWorth,
            overview.BankCash,
            overview.Investments);
    }

    public async Task<PatrimonialAssetDto> CreateAssetAsync(UpsertPatrimonialAssetRequest request, CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        await ValidationHelper.ValidateAsync(_assetValidator, request, cancellationToken);
        await EnsureOwnerAsync(request.OwnerUserId, cancellationToken);
        EnsureInitialValuation(request.Amount, request.ReferenceDate);
        var now = DateTimeOffset.UtcNow;
        var entity = new PatrimonialAsset
        {
            Id = Guid.NewGuid(),
            WorkspaceId = _currentUser.WorkspaceId!.Value,
            OwnerUserId = request.OwnerUserId,
            Name = request.Name.Trim(),
            Kind = request.Kind,
            IsActive = request.IsActive,
            CreatedAt = now,
            UpdatedAt = now
        };
        _db.PatrimonialAssets.Add(entity);
        AddAssetValuation(entity, request.Amount!.Value, request.ReferenceDate!.Value, request.Note, now);
        await _db.SaveChangesAsync(cancellationToken);
        await _audit.WriteAsync("asset.created", nameof(PatrimonialAsset), entity.Id, cancellationToken);
        return (await LoadAssetsAsync(BrazilToday(), cancellationToken)).First(x => x.Id == entity.Id);
    }

    public async Task<PatrimonialAssetDto> UpdateAssetAsync(Guid id, UpsertPatrimonialAssetRequest request, CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        await ValidationHelper.ValidateAsync(_assetValidator, request, cancellationToken);
        await EnsureOwnerAsync(request.OwnerUserId, cancellationToken);
        var entity = await _db.PatrimonialAssets.FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
            ?? throw new NotFoundException("Bem não encontrado.");
        entity.Name = request.Name.Trim();
        entity.Kind = request.Kind;
        entity.OwnerUserId = request.OwnerUserId;
        entity.IsActive = request.IsActive;
        entity.UpdatedAt = DateTimeOffset.UtcNow;
        if (request.Amount is not null || request.ReferenceDate is not null)
        {
            EnsureInitialValuation(request.Amount, request.ReferenceDate);
            await UpsertAssetValuationAsync(entity.Id, request.ReferenceDate!.Value, request.Amount!.Value, request.Note, cancellationToken);
        }

        await _db.SaveChangesAsync(cancellationToken);
        await _audit.WriteAsync("asset.updated", nameof(PatrimonialAsset), entity.Id, cancellationToken);
        return (await LoadAssetsAsync(BrazilToday(), cancellationToken)).First(x => x.Id == entity.Id);
    }

    public async Task<PatrimonialAssetDto> AddAssetValuationAsync(Guid id, UpsertValuationRequest request, CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        await ValidationHelper.ValidateAsync(_valuationValidator, request, cancellationToken);
        var entity = await _db.PatrimonialAssets.FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
            ?? throw new NotFoundException("Bem não encontrado.");
        await UpsertAssetValuationAsync(entity.Id, request.ReferenceDate, request.Amount, request.Note, cancellationToken);
        entity.UpdatedAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);
        await _audit.WriteAsync("asset.valued", nameof(PatrimonialAsset), entity.Id, cancellationToken);
        return (await LoadAssetsAsync(BrazilToday(), cancellationToken)).First(x => x.Id == entity.Id);
    }

    public async Task<LiabilityDto> CreateLiabilityAsync(UpsertLiabilityRequest request, CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        await ValidationHelper.ValidateAsync(_liabilityValidator, request, cancellationToken);
        await EnsureOwnerAsync(request.OwnerUserId, cancellationToken);
        EnsureInitialValuation(request.Amount, request.ReferenceDate);
        var now = DateTimeOffset.UtcNow;
        var entity = new Liability
        {
            Id = Guid.NewGuid(),
            WorkspaceId = _currentUser.WorkspaceId!.Value,
            OwnerUserId = request.OwnerUserId,
            Name = request.Name.Trim(),
            Kind = request.Kind,
            IsActive = request.IsActive,
            CreatedAt = now,
            UpdatedAt = now
        };
        _db.Liabilities.Add(entity);
        AddLiabilityValuation(entity, request.Amount!.Value, request.ReferenceDate!.Value, request.Note, now);
        await _db.SaveChangesAsync(cancellationToken);
        await _audit.WriteAsync("liability.created", nameof(Liability), entity.Id, cancellationToken);
        return (await LoadLiabilitiesAsync(BrazilToday(), cancellationToken)).First(x => x.Id == entity.Id);
    }

    public async Task<LiabilityDto> UpdateLiabilityAsync(Guid id, UpsertLiabilityRequest request, CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        await ValidationHelper.ValidateAsync(_liabilityValidator, request, cancellationToken);
        await EnsureOwnerAsync(request.OwnerUserId, cancellationToken);
        var entity = await _db.Liabilities.FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
            ?? throw new NotFoundException("Passivo não encontrado.");
        entity.Name = request.Name.Trim();
        entity.Kind = request.Kind;
        entity.OwnerUserId = request.OwnerUserId;
        entity.IsActive = request.IsActive;
        entity.UpdatedAt = DateTimeOffset.UtcNow;
        if (request.Amount is not null || request.ReferenceDate is not null)
        {
            EnsureInitialValuation(request.Amount, request.ReferenceDate);
            await UpsertLiabilityValuationAsync(entity.Id, request.ReferenceDate!.Value, request.Amount!.Value, request.Note, cancellationToken);
        }

        await _db.SaveChangesAsync(cancellationToken);
        await _audit.WriteAsync("liability.updated", nameof(Liability), entity.Id, cancellationToken);
        return (await LoadLiabilitiesAsync(BrazilToday(), cancellationToken)).First(x => x.Id == entity.Id);
    }

    public async Task<LiabilityDto> AddLiabilityValuationAsync(Guid id, UpsertValuationRequest request, CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        await ValidationHelper.ValidateAsync(_valuationValidator, request, cancellationToken);
        var entity = await _db.Liabilities.FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
            ?? throw new NotFoundException("Passivo não encontrado.");
        await UpsertLiabilityValuationAsync(entity.Id, request.ReferenceDate, request.Amount, request.Note, cancellationToken);
        entity.UpdatedAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);
        await _audit.WriteAsync("liability.valued", nameof(Liability), entity.Id, cancellationToken);
        return (await LoadLiabilitiesAsync(BrazilToday(), cancellationToken)).First(x => x.Id == entity.Id);
    }

    private async Task<Composition> ComposeAsync(DateOnly asOf, CancellationToken cancellationToken)
    {
        var referenced = new List<ReferencedItemDto>();
        var notes = new List<string>
        {
            "Patrimônio líquido = total de ativos − total de passivos.",
            "O patrimônio soma investimentos e bens. Conta corrente e poupança ficam de fora: o saldo positivo é capital de giro e o negativo será reposto.",
            "O excedente só entra no patrimônio depois do aporte em investimentos.",
            "O caixa da conta de investimentos já entra no patrimônio financeiro da carteira e não é somado de novo como saldo bancário.",
            "Faturas de cartão não entram automaticamente. Cadastre-as como obrigação se quiser incluí-las.",
            "O patrimônio deste workspace permanece separado de qualquer ambiente empresarial."
        };

        var bank = await ResolveBankCashAsync(asOf, cancellationToken);
        if (bank.Items.Count > 0)
        {
            notes.Add("O saldo de conta corrente e poupança aparece à parte e não entra no patrimônio.");
        }

        var portfolio = await _investments.GetAsync(asOf, cancellationToken);
        decimal? investments = null;
        if (portfolio.HasPositions || portfolio.AvailableCash != 0m)
        {
            investments = portfolio.FinancialWealth;
            referenced.Add(new ReferencedItemDto(
                "Investments",
                null,
                "Carteira de investimentos",
                portfolio.FinancialWealth,
                portfolio.AsOf,
                "Valor de mercado e saldo disponível da posição confirmada."));
        }

        var assets = await _db.PatrimonialAssets.Include(x => x.Valuations).ToListAsync(cancellationToken);
        var liabilities = await _db.Liabilities.Include(x => x.Valuations).ToListAsync(cancellationToken);
        var valuedAssets = assets
            .Select(item => (Item: item, Valuation: LatestAssetValuation(item, asOf)))
            .Where(item => item.Valuation is not null || (item.Item.IsActive && BrazilDate(item.Item.CreatedAt) <= asOf))
            .ToList();
        var valuedLiabilities = liabilities
            .Select(item => (Item: item, Valuation: LatestLiabilityValuation(item, asOf)))
            .Where(item => item.Valuation is not null || (item.Item.IsActive && BrazilDate(item.Item.CreatedAt) <= asOf))
            .ToList();
        var missingAssetValuations = valuedAssets.Count(x => x.Valuation is null);
        var missingLiabilityValuations = valuedLiabilities.Count(x => x.Valuation is null);
        if (missingAssetValuations > 0)
        {
            notes.Add($"{missingAssetValuations} bem(ns) ainda não têm avaliação até esta data.");
        }

        if (missingLiabilityValuations > 0)
        {
            notes.Add($"{missingLiabilityValuations} passivo(s) ainda não têm saldo até esta data.");
        }

        var inTransit = await ResolveInTransitAsync(asOf, cancellationToken);
        if (inTransit != 0m)
        {
            referenced.Add(new ReferencedItemDto(
                "InTransit",
                null,
                "Transferência em trânsito",
                inTransit,
                asOf,
                "Valor já saiu ou ainda não entrou na conta de investimentos. Evita oscilação artificial do patrimônio entre as duas datas."));
            notes.Add("Há transferência conciliada com a conta de investimentos em datas diferentes. O valor em trânsito entra no patrimônio até a segunda ponta.");
        }

        var manualAssets = valuedAssets.Where(x => x.Valuation is not null).Sum(x => x.Valuation!.Amount);
        var manualLiabilities = valuedLiabilities.Where(x => x.Valuation is not null).Sum(x => x.Valuation!.Amount);
        var bankCash = bank.Items.Count == 0 ? (decimal?)null : bank.Items.Sum(x => x.Amount);
        var totalAssets = (investments ?? 0m) + manualAssets + inTransit;
        var totalLiabilities = manualLiabilities;
        var hasData = investments is not null
            || inTransit != 0m
            || valuedAssets.Any(x => x.Valuation is not null)
            || valuedLiabilities.Any(x => x.Valuation is not null);
        var partial = missingAssetValuations > 0
            || missingLiabilityValuations > 0
            || portfolio.HasIncompletePositions;
        if (portfolio.HasIncompletePositions)
        {
            notes.Add("Há posição de investimentos incompleta. Os valores identificados entram como patrimônio parcial até a validação.");
        }
        if (!hasData)
        {
            notes.Add("Ainda não há bem, passivo ou posição de investimentos neste workspace.");
        }

        return new Composition(
            hasData,
            partial,
            totalAssets,
            totalLiabilities,
            NetWorthMath.NetWorth(totalAssets, totalLiabilities),
            bankCash,
            investments,
            manualAssets,
            referenced,
            notes);
    }

    private async Task<IReadOnlyList<NetWorthEvolutionPointDto>> BuildEvolutionAsync(DateOnly asOf, CancellationToken cancellationToken)
    {
        var dates = new SortedSet<DateOnly> { asOf };
        var start = new DateOnly(asOf.Year, asOf.Month, 1).AddMonths(-11);
        for (var cursor = start; cursor <= asOf; cursor = cursor.AddMonths(1))
        {
            var monthEnd = new DateOnly(cursor.Year, cursor.Month, DateTime.DaysInMonth(cursor.Year, cursor.Month));
            dates.Add(monthEnd < asOf ? monthEnd : asOf);
        }

        var assetDates = await _db.AssetValuations.Where(x => x.ReferenceDate <= asOf).Select(x => x.ReferenceDate).ToListAsync(cancellationToken);
        var liabilityDates = await _db.LiabilityValuations.Where(x => x.ReferenceDate <= asOf).Select(x => x.ReferenceDate).ToListAsync(cancellationToken);
        foreach (var date in assetDates.Concat(liabilityDates))
        {
            dates.Add(date);
        }

        var points = new List<NetWorthEvolutionPointDto>();
        foreach (var date in dates)
        {
            var composition = await ComposeAsync(date, cancellationToken);
            if (!composition.HasData)
            {
                continue;
            }

            points.Add(new NetWorthEvolutionPointDto(date, composition.TotalAssets, composition.TotalLiabilities, composition.NetWorth));
        }

        return points;
    }

    private async Task<BankCashSnapshot> ResolveBankCashAsync(DateOnly asOf, CancellationToken cancellationToken)
    {
        var accounts = await _db.Accounts
            .Where(x => x.Kind == AccountKind.Checking || x.Kind == AccountKind.Savings)
            .ToListAsync(cancellationToken);
        var accountIds = accounts.Select(x => x.Id).ToList();
        var confirmedBatchIds = await _db.ImportBatches
            .Where(x => x.Status == ImportBatchStatus.Confirmed)
            .Select(x => x.Id)
            .ToListAsync(cancellationToken);
        var documents = await _db.ImportedDocuments
            .Where(x => confirmedBatchIds.Contains(x.ImportBatchId)
                && x.AccountId != null
                && accountIds.Contains(x.AccountId.Value)
                && x.ClosingBalanceDate != null
                && x.ClosingBalanceDate <= asOf
                && (x.ClosingBalance != null || x.AvailableBalance != null))
            .ToListAsync(cancellationToken);
        var latest = documents
            .GroupBy(x => x.AccountId!.Value)
            .Select(group => group.OrderByDescending(x => x.ClosingBalanceDate).ThenByDescending(x => x.CreatedAt).First())
            .ToList();
        var valuedAccountIds = latest.Select(x => x.AccountId!.Value).ToHashSet();
        accounts = accounts
            .Where(x => valuedAccountIds.Contains(x.Id) || (x.IsActive && BrazilDate(x.CreatedAt) <= asOf))
            .ToList();
        var items = latest.Select(document =>
        {
            var account = accounts.First(x => x.Id == document.AccountId);
            var amount = document.ClosingBalance ?? document.AvailableBalance!.Value;
            return new ReferencedItemDto(
                "BankCash",
                account.Id,
                account.Name,
                amount,
                document.ClosingBalanceDate,
                document.ClosingBalance is not null
                    ? "Saldo final declarado no extrato confirmado."
                    : "Saldo disponível declarado no extrato confirmado.");
        }).ToList();
        return new BankCashSnapshot(items, accounts.Count - items.Count);
    }

    private async Task<IReadOnlyList<PatrimonialAssetDto>> LoadAssetsAsync(DateOnly asOf, CancellationToken cancellationToken)
    {
        var assets = await _db.PatrimonialAssets.Include(x => x.Valuations).OrderBy(x => x.Name).ToListAsync(cancellationToken);
        var owners = await LoadOwnersAsync(assets.Where(x => x.OwnerUserId.HasValue).Select(x => x.OwnerUserId!.Value), cancellationToken);
        return assets.Select(item =>
        {
            var current = LatestAssetValuation(item, asOf);
            return new PatrimonialAssetDto(
                item.Id,
                item.Name,
                item.Kind,
                item.OwnerUserId,
                item.OwnerUserId is Guid ownerId && owners.TryGetValue(ownerId, out var owner) ? owner : null,
                item.IsActive,
                current?.Amount,
                current?.ReferenceDate,
                item.Valuations.OrderByDescending(x => x.ReferenceDate).Select(ToValuationDto).ToList());
        }).ToList();
    }

    private async Task<IReadOnlyList<LiabilityDto>> LoadLiabilitiesAsync(DateOnly asOf, CancellationToken cancellationToken)
    {
        var liabilities = await _db.Liabilities.Include(x => x.Valuations).OrderBy(x => x.Name).ToListAsync(cancellationToken);
        var owners = await LoadOwnersAsync(liabilities.Where(x => x.OwnerUserId.HasValue).Select(x => x.OwnerUserId!.Value), cancellationToken);
        return liabilities.Select(item =>
        {
            var current = LatestLiabilityValuation(item, asOf);
            return new LiabilityDto(
                item.Id,
                item.Name,
                item.Kind,
                item.OwnerUserId,
                item.OwnerUserId is Guid ownerId && owners.TryGetValue(ownerId, out var owner) ? owner : null,
                item.IsActive,
                current?.Amount,
                current?.ReferenceDate,
                item.Valuations.OrderByDescending(x => x.ReferenceDate).Select(ToValuationDto).ToList());
        }).ToList();
    }

    private async Task<Dictionary<Guid, string>> LoadOwnersAsync(IEnumerable<Guid> ownerIds, CancellationToken cancellationToken)
    {
        var ids = ownerIds.Distinct().ToList();
        if (ids.Count == 0)
        {
            return [];
        }

        var users = await _users.FindByIdsAsync(ids, cancellationToken);
        return users.ToDictionary(x => x.Id, x => x.DisplayName);
    }

    private async Task UpsertAssetValuationAsync(Guid assetId, DateOnly referenceDate, decimal amount, string? note, CancellationToken cancellationToken)
    {
        var existing = await _db.AssetValuations.FirstOrDefaultAsync(
            x => x.AssetId == assetId && x.ReferenceDate == referenceDate,
            cancellationToken);
        var now = DateTimeOffset.UtcNow;
        if (existing is null)
        {
            _db.AssetValuations.Add(new AssetValuation
            {
                Id = Guid.NewGuid(),
                WorkspaceId = _currentUser.WorkspaceId!.Value,
                AssetId = assetId,
                ReferenceDate = referenceDate,
                Amount = amount,
                Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim(),
                CreatedAt = now,
                UpdatedAt = now
            });
            return;
        }

        existing.Amount = amount;
        existing.Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        existing.UpdatedAt = now;
    }

    private async Task UpsertLiabilityValuationAsync(Guid liabilityId, DateOnly referenceDate, decimal amount, string? note, CancellationToken cancellationToken)
    {
        var existing = await _db.LiabilityValuations.FirstOrDefaultAsync(
            x => x.LiabilityId == liabilityId && x.ReferenceDate == referenceDate,
            cancellationToken);
        var now = DateTimeOffset.UtcNow;
        if (existing is null)
        {
            _db.LiabilityValuations.Add(new LiabilityValuation
            {
                Id = Guid.NewGuid(),
                WorkspaceId = _currentUser.WorkspaceId!.Value,
                LiabilityId = liabilityId,
                ReferenceDate = referenceDate,
                Amount = amount,
                Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim(),
                CreatedAt = now,
                UpdatedAt = now
            });
            return;
        }

        existing.Amount = amount;
        existing.Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        existing.UpdatedAt = now;
    }

    private void AddAssetValuation(PatrimonialAsset asset, decimal amount, DateOnly referenceDate, string? note, DateTimeOffset now)
    {
        _db.AssetValuations.Add(new AssetValuation
        {
            Id = Guid.NewGuid(),
            WorkspaceId = asset.WorkspaceId,
            AssetId = asset.Id,
            ReferenceDate = referenceDate,
            Amount = amount,
            Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim(),
            CreatedAt = now,
            UpdatedAt = now
        });
    }

    private void AddLiabilityValuation(Liability liability, decimal amount, DateOnly referenceDate, string? note, DateTimeOffset now)
    {
        _db.LiabilityValuations.Add(new LiabilityValuation
        {
            Id = Guid.NewGuid(),
            WorkspaceId = liability.WorkspaceId,
            LiabilityId = liability.Id,
            ReferenceDate = referenceDate,
            Amount = amount,
            Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim(),
            CreatedAt = now,
            UpdatedAt = now
        });
    }

    private async Task EnsureOwnerAsync(Guid? ownerUserId, CancellationToken cancellationToken)
    {
        if (ownerUserId is null)
        {
            return;
        }

        var isMember = await _db.WorkspaceMembers.AnyAsync(x => x.UserId == ownerUserId, cancellationToken);
        if (!isMember)
        {
            throw new ValidationAppException(new Dictionary<string, string[]>
            {
                ["ownerUserId"] = ["O titular precisa ser membro do workspace."]
            });
        }
    }

    private static void EnsureInitialValuation(decimal? amount, DateOnly? referenceDate)
    {
        if (amount is null || referenceDate is null)
        {
            throw new ValidationAppException(new Dictionary<string, string[]>
            {
                ["amount"] = ["Informe o valor e a data da avaliação."]
            });
        }
    }

    private async Task<decimal> ResolveInTransitAsync(DateOnly asOf, CancellationToken cancellationToken)
    {
        var accounts = await _db.Accounts.ToDictionaryAsync(x => x.Id, cancellationToken);
        var links = await _db.TransactionReconciliations
            .Where(x => x.Status == ReconciliationStatus.Confirmed && x.Kind == ReconciliationKind.InternalTransfer)
            .ToListAsync(cancellationToken);
        if (links.Count == 0)
        {
            return 0m;
        }

        var ids = links.SelectMany(x => new[] { x.LeftTransactionId, x.RightTransactionId }).Distinct().ToList();
        var transactions = await _db.Transactions
            .Where(x => ids.Contains(x.Id) && !x.IsReversed)
            .ToDictionaryAsync(x => x.Id, cancellationToken);
        decimal total = 0m;
        foreach (var link in links)
        {
            if (!transactions.TryGetValue(link.LeftTransactionId, out var left)
                || !transactions.TryGetValue(link.RightTransactionId, out var right)
                || left.AccountId is not Guid leftAccountId
                || right.AccountId is not Guid rightAccountId
                || !accounts.ContainsKey(leftAccountId)
                || !accounts.ContainsKey(rightAccountId))
            {
                continue;
            }

            if (left.TransactionDate == right.TransactionDate
                || leftAccountId == rightAccountId)
            {
                continue;
            }

            var leftKind = accounts[leftAccountId].Kind;
            var rightKind = accounts[rightAccountId].Kind;
            if (leftKind != AccountKind.Investment && rightKind != AccountKind.Investment)
            {
                continue;
            }

            var earlier = left.TransactionDate < right.TransactionDate ? left.TransactionDate : right.TransactionDate;
            var later = left.TransactionDate < right.TransactionDate ? right.TransactionDate : left.TransactionDate;
            if (asOf >= earlier && asOf < later)
            {
                total += link.Amount > 0 ? link.Amount : Math.Min(left.Amount, right.Amount);
            }
        }

        return total;
    }

    private static AssetValuation? LatestAssetValuation(PatrimonialAsset asset, DateOnly asOf)
        => asset.Valuations.Where(x => x.ReferenceDate <= asOf).OrderByDescending(x => x.ReferenceDate).FirstOrDefault();

    private static LiabilityValuation? LatestLiabilityValuation(Liability liability, DateOnly asOf)
        => liability.Valuations.Where(x => x.ReferenceDate <= asOf).OrderByDescending(x => x.ReferenceDate).FirstOrDefault();

    private static ValuationDto ToValuationDto(AssetValuation valuation)
        => new(valuation.Id, valuation.ReferenceDate, valuation.Amount, valuation.Note);

    private static ValuationDto ToValuationDto(LiabilityValuation valuation)
        => new(valuation.Id, valuation.ReferenceDate, valuation.Amount, valuation.Note);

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

    private static DateOnly BrazilDate(DateTimeOffset value)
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

        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(value, zone).DateTime);
    }

    private void EnsureWorkspace()
    {
        if (_currentUser.WorkspaceId is null)
        {
            throw new ForbiddenException("Workspace não selecionado.");
        }
    }

    private sealed record Composition(
        bool HasData,
        bool IndicatorsPartial,
        decimal TotalAssets,
        decimal TotalLiabilities,
        decimal NetWorth,
        decimal? BankCash,
        decimal? Investments,
        decimal ManualAssets,
        IReadOnlyList<ReferencedItemDto> ReferencedAssets,
        IReadOnlyList<string> Notes);

    private sealed record BankCashSnapshot(IReadOnlyList<ReferencedItemDto> Items, int MissingAccounts);
}
