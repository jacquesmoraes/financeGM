using System.Security.Cryptography;
using System.Text.Json;
using FamilyFinance.Application.Abstractions;
using FamilyFinance.Application.Common;
using FamilyFinance.Application.Contracts;
using FamilyFinance.Application.Import;
using FamilyFinance.Core.Entities;
using FamilyFinance.Core.Enums;
using FamilyFinance.Core.Import;
using FamilyFinance.Core.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FamilyFinance.Application.Services;

public sealed record UploadedImportFile(string FileName, string ContentType, Stream Content);

public sealed class ImportService
{
    private const long MaxFileSize = 15 * 1024 * 1024;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IAuditService _audit;
    private readonly IFileStorage _storage;
    private readonly IDocumentFormatDetector _detector;
    private readonly IPdfTextExtractor _pdfTextExtractor;
    private readonly IReadOnlyList<IDocumentParser> _parsers;
    private readonly CategorizationService _categorization;
    private readonly ReconciliationService _reconciliation;
    private readonly InvoiceService _invoices;
    private readonly MonthlyCloseService _monthlyCloses;

    public ImportService(
        IAppDbContext db,
        ICurrentUser currentUser,
        IAuditService audit,
        IFileStorage storage,
        IDocumentFormatDetector detector,
        IPdfTextExtractor pdfTextExtractor,
        IEnumerable<IDocumentParser> parsers,
        CategorizationService categorization,
        ReconciliationService reconciliation,
        InvoiceService invoices,
        MonthlyCloseService monthlyCloses)
    {
        _db = db;
        _currentUser = currentUser;
        _audit = audit;
        _storage = storage;
        _detector = detector;
        _pdfTextExtractor = pdfTextExtractor;
        _parsers = parsers.ToList();
        _categorization = categorization;
        _reconciliation = reconciliation;
        _invoices = invoices;
        _monthlyCloses = monthlyCloses;
    }

    public async Task<IReadOnlyList<ImportBatchSummaryDto>> ListAsync(CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        var batches = await _db.ImportBatches
            .Include(x => x.Documents)
            .ThenInclude(x => x.Records)
            .OrderByDescending(x => x.CreatedAt)
            .ToListAsync(cancellationToken);

        return batches.Select(ToSummary).ToList();
    }

    public async Task<ImportPreviewDto> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        var batch = await LoadBatchAsync(id, cancellationToken);
        if (batch.Status == ImportBatchStatus.Preview)
        {
            await CategorizeBatchAsync(batch, cancellationToken);
            await _db.SaveChangesAsync(cancellationToken);
            batch = await LoadBatchAsync(id, cancellationToken);
        }

        return ToPreview(batch);
    }

    public async Task<ImportPreviewDto> UploadAsync(
        IReadOnlyList<UploadedImportFile> files,
        Guid? accountId,
        Guid? creditCardId,
        Guid? institutionId,
        FinancialDocumentType? documentType,
        CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        if (files.Count == 0)
        {
            throw new ValidationAppException(new Dictionary<string, string[]> { ["files"] = ["Envie ao menos um arquivo."] });
        }

        await EnsureTargetAsync(accountId, creditCardId, institutionId, cancellationToken);

        var now = DateTimeOffset.UtcNow;
        var batch = new ImportBatch
        {
            Id = Guid.NewGuid(),
            WorkspaceId = _currentUser.WorkspaceId!.Value,
            CreatedByUserId = _currentUser.UserId,
            Status = ImportBatchStatus.Preview,
            CreatedAt = now,
            UpdatedAt = now
        };
        _db.ImportBatches.Add(batch);
        await _db.SaveChangesAsync(cancellationToken);

        try
        {
            foreach (var file in files)
            {
                await AddDocumentAsync(batch, file, accountId, creditCardId, institutionId, documentType, cancellationToken);
            }
        }
        catch
        {
            batch.Status = ImportBatchStatus.Cancelled;
            batch.UpdatedAt = DateTimeOffset.UtcNow;
            await _db.SaveChangesAsync(cancellationToken);
            throw;
        }

        await _audit.WriteAsync("import.preview", nameof(ImportBatch), batch.Id, cancellationToken);
        return await GetAsync(batch.Id, cancellationToken);
    }

    public async Task<ImportPreviewDto> SelectTargetAsync(
        Guid batchId,
        Guid documentId,
        SelectImportTargetRequest request,
        CancellationToken cancellationToken)
    {
        var document = await LoadDocumentAsync(batchId, documentId, cancellationToken);
        EnsurePreview(document.ImportBatch);
        await EnsureTargetAsync(request.AccountId, request.CreditCardId, request.InstitutionId, cancellationToken);
        if (request.AccountId is null && request.CreditCardId is null)
        {
            throw new ValidationAppException(new Dictionary<string, string[]>
            {
                ["accountId"] = ["Selecione a conta ou o cartão de destino."]
            });
        }

        EnsureCompatibleTarget(request.DocumentType, request.AccountId, request.CreditCardId, document.OriginalFileName);

        document.InstitutionId = request.InstitutionId;
        document.AccountId = request.AccountId;
        document.CreditCardId = request.CreditCardId;
        document.DocumentType = request.DocumentType;
        document.RequiresManualSelection = false;
        await ReparseAsync(document, cancellationToken);
        await ApplyTargetToRecordsAsync(document, cancellationToken);
        await FlagDuplicatesAsync(document.ImportBatch, cancellationToken);
        await CategorizeBatchAsync(document.ImportBatch, cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);
        return await GetAsync(batchId, cancellationToken);
    }

    public async Task<ImportPreviewDto> ApplyCsvMappingAsync(
        Guid batchId,
        Guid documentId,
        CsvColumnMappingDto mapping,
        CancellationToken cancellationToken)
    {
        var document = await LoadDocumentAsync(batchId, documentId, cancellationToken);
        EnsurePreview(document.ImportBatch);
        document.CsvMappingJson = JsonSerializer.Serialize(mapping, JsonOptions);
        document.RequiresCsvMapping = false;
        await ReparseAsync(document, cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);
        await FlagDuplicatesAsync(document.ImportBatch, cancellationToken);
        await CategorizeBatchAsync(document.ImportBatch, cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);
        return await GetAsync(batchId, cancellationToken);
    }

    public async Task<ImportPreviewDto> UpdateRecordAsync(
        Guid batchId,
        Guid recordId,
        UpdateImportRecordRequest request,
        CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        var record = await _db.ImportRecords.FirstOrDefaultAsync(x => x.Id == recordId, cancellationToken)
            ?? throw new NotFoundException("Registro não encontrado.");
        var document = await LoadDocumentAsync(batchId, record.ImportedDocumentId, cancellationToken);
        EnsurePreview(document.ImportBatch);

        if (record.Status is ImportRecordStatus.Invalid or ImportRecordStatus.NeedsMapping)
        {
            record.IncludeOnConfirm = false;
        }
        else
        {
            record.IncludeOnConfirm = request.IncludeOnConfirm;
        }

        await _db.SaveChangesAsync(cancellationToken);
        return await GetAsync(batchId, cancellationToken);
    }

    public async Task<ImportPreviewDto> ConfirmAsync(Guid batchId, CancellationToken cancellationToken)
    {
        var batch = await LoadBatchAsync(batchId, cancellationToken);
        EnsurePreview(batch);

        foreach (var document in batch.Documents)
        {
            await _invoices.ApplyCardRulesAsync(document, cancellationToken);
            if (document.RequiresManualSelection || document.AccountId is null && document.CreditCardId is null)
            {
                throw new ConflictException($"Selecione a conta ou o cartão de {document.OriginalFileName}.");
            }

            EnsureCompatibleTarget(document.DocumentType, document.AccountId, document.CreditCardId, document.OriginalFileName);

            if (document.RequiresCsvMapping)
            {
                throw new ConflictException($"Informe o mapeamento de colunas de {document.OriginalFileName}.");
            }

            if (document.RequiresOcr)
            {
                throw new ConflictException($"{document.OriginalFileName} precisa de OCR e não pode ser confirmado.");
            }

            if (document.Format == DocumentFormat.Pdf && document.Records.Count == 0)
            {
                throw new ConflictException($"{document.OriginalFileName} ainda não possui parser institucional. Use OFX/CSV ou um PDF com layout reconhecido.");
            }

            if (document.BalanceValidationStatus == BalanceValidationStatus.Divergent)
            {
                throw new ConflictException($"{document.OriginalFileName}: o saldo informado no documento não fecha com os lançamentos extraídos.");
            }
        }

        var includable = batch.Documents.SelectMany(x => x.Records)
            .Where(x => x.IncludeOnConfirm && x.Status is ImportRecordStatus.Ready or ImportRecordStatus.DuplicateSuspect)
            .ToList();

        if (includable.Count == 0)
        {
            throw new ConflictException("Não há lançamentos válidos para confirmar.");
        }

        if (includable.Any(x => x.TransactionDate is null || x.Amount is null))
        {
            throw new ConflictException("Há lançamentos inconsistentes marcados para confirmação.");
        }

        var now = DateTimeOffset.UtcNow;
        var accountOwners = await _db.Accounts.ToDictionaryAsync(x => x.Id, x => x.OwnerUserId, cancellationToken);
        var cardHolders = await _db.CreditCards.ToDictionaryAsync(x => x.Id, x => x.HolderUserId, cancellationToken);
        foreach (var record in includable)
        {
            Guid? holderUserId = null;
            if (record.CreditCardId is Guid cardId && cardHolders.TryGetValue(cardId, out var cardHolder))
            {
                holderUserId = cardHolder;
            }
            else if (record.AccountId is Guid accountId && accountOwners.TryGetValue(accountId, out var owner))
            {
                holderUserId = owner;
            }

            _db.Transactions.Add(new Transaction
            {
                Id = Guid.NewGuid(),
                WorkspaceId = batch.WorkspaceId,
                AccountId = record.AccountId,
                CreditCardId = record.CreditCardId,
                HolderUserId = holderUserId,
                ExternalId = record.ExternalId,
                TransactionDate = record.TransactionDate!.Value,
                PostedDate = record.PostedDate,
                CompetenceMonth = record.CompetenceMonth,
                OriginalDescription = record.OriginalDescription,
                NormalizedDescription = record.NormalizedDescription,
                Amount = record.Amount!.Value,
                Currency = record.Currency,
                Kind = record.Kind,
                Direction = record.Direction,
                InstallmentNumber = record.InstallmentNumber,
                InstallmentTotal = record.InstallmentTotal,
                ImportedDocumentId = record.ImportedDocumentId,
                ImportRecordId = record.Id,
                SourcePage = record.SourcePage,
                ImportBatchId = batch.Id,
                ReviewStatus = record.NeedsCategoryReview ? ReviewStatus.Pending : ReviewStatus.Confirmed,
                CategoryId = record.CategoryId,
                CategoryConfidence = record.CategoryConfidence,
                CategorizationSource = record.CategorizationSource,
                Fingerprint = record.Fingerprint,
                CreatedAt = now,
                UpdatedAt = now
            });
            record.Status = ImportRecordStatus.Confirmed;
        }

        foreach (var skipped in batch.Documents.SelectMany(x => x.Records).Where(x => x.Status != ImportRecordStatus.Confirmed))
        {
            skipped.Status = ImportRecordStatus.Skipped;
        }

        batch.Status = ImportBatchStatus.Confirmed;
        batch.ConfirmedAt = now;
        batch.UpdatedAt = now;
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConflictException("Esta importação já foi confirmada ou alterada por outra operação.");
        }

        await _audit.WriteAsync("import.confirmed", nameof(ImportBatch), batch.Id, cancellationToken);
        await _reconciliation.SuggestAsync(cancellationToken);
        await _invoices.RebuildAsync(cancellationToken);
        await _monthlyCloses.ReopenMonthsTouchedByBatchAsync(batch.Id, cancellationToken);
        return await GetAsync(batch.Id, cancellationToken);
    }

    public async Task<ImportPreviewDto> CancelAsync(Guid batchId, CancellationToken cancellationToken)
    {
        var batch = await LoadBatchAsync(batchId, cancellationToken);
        EnsurePreview(batch);
        batch.Status = ImportBatchStatus.Cancelled;
        batch.UpdatedAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);
        await _audit.WriteAsync("import.cancelled", nameof(ImportBatch), batch.Id, cancellationToken);
        return await GetAsync(batch.Id, cancellationToken);
    }

    public async Task<ImportPreviewDto> ReverseAsync(Guid batchId, CancellationToken cancellationToken)
    {
        var batch = await LoadBatchAsync(batchId, cancellationToken);
        if (batch.Status != ImportBatchStatus.Confirmed)
        {
            throw new ConflictException("Somente importações confirmadas podem ser revertidas.");
        }

        var now = DateTimeOffset.UtcNow;
        var transactions = await _db.Transactions.Where(x => x.ImportBatchId == batch.Id && !x.IsReversed).ToListAsync(cancellationToken);
        foreach (var transaction in transactions)
        {
            transaction.IsReversed = true;
            transaction.ReversedAt = now;
            transaction.UpdatedAt = now;
        }

        batch.Status = ImportBatchStatus.Reversed;
        batch.ReversedAt = now;
        batch.UpdatedAt = now;
        await _db.SaveChangesAsync(cancellationToken);
        await _audit.WriteAsync("import.reversed", nameof(ImportBatch), batch.Id, cancellationToken);
        await _invoices.RebuildAsync(cancellationToken);
        await _monthlyCloses.ReopenMonthsTouchedByBatchAsync(batch.Id, cancellationToken);
        return await GetAsync(batch.Id, cancellationToken);
    }

    private async Task AddDocumentAsync(
        ImportBatch batch,
        UploadedImportFile file,
        Guid? accountId,
        Guid? creditCardId,
        Guid? institutionId,
        FinancialDocumentType? documentType,
        CancellationToken cancellationToken)
    {
        await using var buffer = new MemoryStream();
        await file.Content.CopyToAsync(buffer, cancellationToken);
        if (buffer.Length == 0 || buffer.Length > MaxFileSize)
        {
            throw new ValidationAppException(new Dictionary<string, string[]>
            {
                ["files"] = [$"{file.FileName} está vazio ou ultrapassa 15 MB."]
            });
        }

        var bytes = buffer.ToArray();
        DocumentDetection detection;
        try
        {
            detection = _detector.Detect(file.FileName, bytes.AsSpan(0, Math.Min(bytes.Length, 512)));
        }
        catch (InvalidOperationException ex)
        {
            throw new ValidationAppException(new Dictionary<string, string[]> { ["files"] = [ex.Message] });
        }

        var sha256 = Convert.ToHexString(SHA256.HashData(bytes));
        await EnsureDocumentNotRepeatedAsync(sha256, file.FileName, cancellationToken);

        var document = new ImportedDocument
        {
            Id = Guid.NewGuid(),
            WorkspaceId = batch.WorkspaceId,
            ImportBatchId = batch.Id,
            InstitutionId = institutionId,
            AccountId = accountId,
            CreditCardId = creditCardId,
            OriginalFileName = Path.GetFileName(file.FileName),
            ContentType = string.IsNullOrWhiteSpace(file.ContentType) ? "application/octet-stream" : file.ContentType,
            Sha256 = sha256,
            SizeBytes = bytes.Length,
            Format = detection.Format,
            DocumentType = documentType ?? FinancialDocumentType.Unknown,
            CreatedAt = DateTimeOffset.UtcNow
        };

        var extension = detection.Format switch
        {
            DocumentFormat.Pdf => ".pdf",
            DocumentFormat.Ofx => ".ofx",
            _ => ".csv"
        };

        await using var saveStream = new MemoryStream(bytes);
        document.StoragePath = await _storage.SaveAsync(batch.WorkspaceId, batch.Id, document.Id, extension, saveStream, cancellationToken);
        _db.ImportedDocuments.Add(document);
        await _db.SaveChangesAsync(cancellationToken);

        await ReparseAsync(document, cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);
        await FlagDuplicatesAsync(batch, cancellationToken);
        await CategorizeBatchAsync(batch, cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task<ImportPreviewDto> AssignRecordCategoryAsync(
        Guid batchId,
        Guid recordId,
        AssignCategoryRequest request,
        CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        var record = await _db.ImportRecords.FirstOrDefaultAsync(x => x.Id == recordId, cancellationToken)
            ?? throw new NotFoundException("Registro não encontrado.");
        var document = await LoadDocumentAsync(batchId, record.ImportedDocumentId, cancellationToken);
        EnsurePreview(document.ImportBatch);
        if (!await _db.Categories.AnyAsync(x => x.Id == request.CategoryId, cancellationToken))
        {
            throw new NotFoundException("Categoria não encontrada.");
        }

        await _categorization.AssignRecordAsync(record, request.CategoryId, cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);
        return await GetAsync(batchId, cancellationToken);
    }

    private async Task CategorizeBatchAsync(ImportBatch batch, CancellationToken cancellationToken)
    {
        if (_currentUser.WorkspaceId is Guid workspaceId)
        {
            await CategoryCatalogSeeder.EnsureAsync(_db, workspaceId, cancellationToken);
        }

        var loaded = batch.Documents.Count > 0 && batch.Documents.All(x => x.Records is not null)
            ? batch
            : await LoadBatchAsync(batch.Id, cancellationToken);
        await _categorization.ApplyToBatchAsync(loaded, cancellationToken);
    }

    private async Task ReparseAsync(ImportedDocument document, CancellationToken cancellationToken)
    {
        await using var stored = await _storage.OpenReadAsync(document.StoragePath, cancellationToken);
        await using var buffer = new MemoryStream();
        await stored.CopyToAsync(buffer, cancellationToken);
        buffer.Position = 0;
        var sample = document.Format == DocumentFormat.Pdf
            ? _pdfTextExtractor.Extract(buffer).Text
            : ReadSample(buffer);
        buffer.Position = 0;

        var parser = _parsers
            .Select(item => new ParserScore(item, item.Score(document.OriginalFileName, document.Format, sample)))
            .Where(x => x.Confidence > 0)
            .OrderByDescending(x => x.Confidence)
            .FirstOrDefault()?.Parser
            ?? throw new ConflictException($"Nenhum parser disponível para {document.OriginalFileName}.");

        CsvColumnMapping? mapping = null;
        if (!string.IsNullOrWhiteSpace(document.CsvMappingJson))
        {
            var dto = JsonSerializer.Deserialize<CsvColumnMappingDto>(document.CsvMappingJson, JsonOptions);
            if (dto is not null)
            {
                mapping = new CsvColumnMapping(dto.DateColumn, dto.DescriptionColumn, dto.AmountColumn, dto.DebitColumn, dto.CreditColumn, dto.ExternalIdColumn);
            }
        }

        var result = await parser.ParseAsync(new ParseRequest(buffer, document.OriginalFileName, document.Format, mapping), cancellationToken);
        document.ParserId = parser.ParserId;
        document.LayoutVersion = parser.LayoutVersion;
        document.DetectionConfidence = parser.Score(document.OriginalFileName, document.Format, sample);
        document.DocumentType = document.DocumentType == FinancialDocumentType.Unknown ? result.DocumentType : document.DocumentType;
        document.RequiresOcr = result.RequiresOcr;
        document.RequiresCsvMapping = result.RequiresCsvMapping;
        document.DetectedCsvHeaders = result.CsvHeaders is null ? null : JsonSerializer.Serialize(result.CsvHeaders, JsonOptions);
        document.ExtractedTextPreview = result.ExtractedTextPreview;
        document.Notes = string.Join(" ", result.Warnings);
        if (!IsCompatibleTarget(document.DocumentType, document.AccountId, document.CreditCardId))
        {
            document.AccountId = null;
            document.CreditCardId = null;
        }

        document.RequiresManualSelection = document.AccountId is null && document.CreditCardId is null;

        if (document.InstitutionId is null && result.InstitutionCode is not null)
        {
            var institution = await _db.Institutions.FirstOrDefaultAsync(x => x.Code == result.InstitutionCode, cancellationToken);
            document.InstitutionId = institution?.Id;
        }

        var previous = await _db.ImportRecords.Where(x => x.ImportedDocumentId == document.Id).ToListAsync(cancellationToken);
        _db.ImportRecords.RemoveRange(previous);

        if (result.RequiresCsvMapping)
        {
            ClearDeclaredBalances(document);
            return;
        }

        foreach (var parsed in result.Transactions)
        {
            var record = CreateRecord(document, parsed);
            document.Records.Add(record);
            _db.ImportRecords.Add(record);
        }

        foreach (var rejected in result.RejectedLines ?? [])
        {
            var record = CreateInvalidRecord(document, rejected);
            document.Records.Add(record);
            _db.ImportRecords.Add(record);
        }

        ApplyDeclaredBalances(document, result);

        if (result.Transactions.Count == 0 && result.Warnings.Count > 0 && document.Format != DocumentFormat.Pdf)
        {
            document.Notes = string.Join(" ", result.Warnings);
        }

        await _invoices.ApplyCardRulesAsync(document, cancellationToken);
    }

    private ImportRecord CreateRecord(ImportedDocument document, ParsedTransaction parsed)
    {
        var documentType = document.DocumentType == FinancialDocumentType.Unknown && document.CreditCardId is not null
            ? FinancialDocumentType.CreditCardInvoice
            : document.DocumentType;
        var classified = TransactionClassifier.Classify(parsed.SignedAmount, parsed.SourceType, documentType);
        var kind = classified.Kind;
        var normalized = DescriptionNormalizer.Normalize(parsed.Description);
        var competence = CompetenceMonth.From(parsed.Date).ToString();
        return new ImportRecord
        {
            Id = Guid.NewGuid(),
            WorkspaceId = document.WorkspaceId,
            ImportedDocumentId = document.Id,
            AccountId = document.AccountId,
            CreditCardId = document.CreditCardId,
            ExternalId = parsed.ExternalId,
            TransactionDate = parsed.Date,
            PostedDate = parsed.PostedDate,
            CompetenceMonth = competence,
            OriginalDescription = parsed.Description,
            NormalizedDescription = normalized,
            Amount = classified.AbsoluteAmount,
            Currency = parsed.Currency,
            Kind = kind,
            Direction = classified.Direction,
            InstallmentNumber = parsed.InstallmentNumber,
            InstallmentTotal = parsed.InstallmentTotal,
            SourcePage = parsed.SourcePage,
            Status = ImportRecordStatus.Ready,
            IncludeOnConfirm = true,
            Fingerprint = TransactionFingerprint.Create(
                document.WorkspaceId,
                document.AccountId,
                document.CreditCardId,
                parsed.Date,
                classified.AbsoluteAmount,
                normalized,
                parsed.ExternalId)
        };
    }

    private async Task FlagDuplicatesAsync(ImportBatch batch, CancellationToken cancellationToken)
    {
        var records = await _db.ImportRecords.Where(x => x.ImportedDocument.ImportBatchId == batch.Id).ToListAsync(cancellationToken);
        var fingerprints = records.Select(x => x.Fingerprint).Where(x => x.Length > 0).Distinct().ToList();
        var existing = await _db.Transactions
            .Where(x => !x.IsReversed && fingerprints.Contains(x.Fingerprint))
            .Select(x => x.Fingerprint)
            .ToListAsync(cancellationToken);

        var seen = new HashSet<string>(existing);
        foreach (var record in records.Where(x => x.Status is ImportRecordStatus.Ready or ImportRecordStatus.DuplicateSuspect))
        {
            var duplicate = !seen.Add(record.Fingerprint)
                || existing.Contains(record.Fingerprint)
                || await HasLooseDuplicateAsync(record, cancellationToken);

            if (duplicate)
            {
                record.Status = ImportRecordStatus.DuplicateSuspect;
                record.IncludeOnConfirm = false;
                record.Inconsistency = "Possível duplicidade. Marque incluir somente se o lançamento for legítimo.";
            }
            else
            {
                record.Status = ImportRecordStatus.Ready;
                record.Inconsistency = null;
            }
        }
    }

    private async Task<bool> HasLooseDuplicateAsync(ImportRecord record, CancellationToken cancellationToken)
    {
        if (record.TransactionDate is null || record.Amount is null)
        {
            return false;
        }

        var query = _db.Transactions.Where(x =>
            !x.IsReversed
            && x.TransactionDate == record.TransactionDate
            && x.Amount == record.Amount
            && x.NormalizedDescription == record.NormalizedDescription
            && x.AccountId == record.AccountId
            && x.CreditCardId == record.CreditCardId
            && x.InstallmentNumber == record.InstallmentNumber
            && x.InstallmentTotal == record.InstallmentTotal);

        if (!string.IsNullOrWhiteSpace(record.ExternalId))
        {
            query = query.Where(x => x.ExternalId == record.ExternalId || x.ExternalId == null);
        }

        return await query.AnyAsync(cancellationToken);
    }

    private async Task ApplyTargetToRecordsAsync(ImportedDocument document, CancellationToken cancellationToken)
    {
        var records = await _db.ImportRecords.Where(x => x.ImportedDocumentId == document.Id).ToListAsync(cancellationToken);
        foreach (var record in records)
        {
            record.AccountId = document.AccountId;
            record.CreditCardId = document.CreditCardId;
            if (record.TransactionDate is DateOnly date && record.Amount is decimal amount)
            {
                record.Fingerprint = TransactionFingerprint.Create(
                    document.WorkspaceId,
                    document.AccountId,
                    document.CreditCardId,
                    date,
                    amount,
                    record.NormalizedDescription,
                    record.ExternalId);
            }
        }

        document.Records = records;
        await _invoices.ApplyCardRulesAsync(document, cancellationToken);
    }

    private async Task EnsureTargetAsync(Guid? accountId, Guid? creditCardId, Guid? institutionId, CancellationToken cancellationToken)
    {
        if (accountId is not null && creditCardId is not null)
        {
            throw new ValidationAppException(new Dictionary<string, string[]>
            {
                ["accountId"] = ["Escolha uma conta ou um cartão, não ambos."]
            });
        }

        if (accountId is Guid account && !await _db.Accounts.AnyAsync(x => x.Id == account, cancellationToken))
        {
            throw new NotFoundException("Conta não encontrada.");
        }

        if (creditCardId is Guid card && !await _db.CreditCards.AnyAsync(x => x.Id == card, cancellationToken))
        {
            throw new NotFoundException("Cartão não encontrado.");
        }

        if (institutionId is Guid institution && !await _db.Institutions.AnyAsync(x => x.Id == institution, cancellationToken))
        {
            throw new NotFoundException("Instituição não encontrada.");
        }
    }

    private async Task EnsureDocumentNotRepeatedAsync(string sha256, string fileName, CancellationToken cancellationToken)
    {
        var repeated = await _db.ImportedDocuments
            .Where(x => x.Sha256 == sha256)
            .Join(
                _db.ImportBatches,
                document => document.ImportBatchId,
                batch => batch.Id,
                (document, batch) => batch.Status)
            .AnyAsync(status => status == ImportBatchStatus.Preview || status == ImportBatchStatus.Confirmed, cancellationToken);

        if (repeated)
        {
            throw new ConflictException($"{Path.GetFileName(fileName)} já foi enviado e ainda está em prévia ou confirmado. Cancele ou reverta a importação anterior para reenviar.");
        }
    }

    private static void EnsureCompatibleTarget(
        FinancialDocumentType documentType,
        Guid? accountId,
        Guid? creditCardId,
        string fileName)
    {
        if (!IsCompatibleTarget(documentType, accountId, creditCardId))
        {
            throw new ValidationAppException(new Dictionary<string, string[]>
            {
                ["accountId"] = [$"{fileName}: extrato exige conta e fatura exige cartão."]
            });
        }
    }

    private static bool IsCompatibleTarget(FinancialDocumentType documentType, Guid? accountId, Guid? creditCardId)
    {
        if (accountId is null && creditCardId is null)
        {
            return true;
        }

        return documentType switch
        {
            FinancialDocumentType.BankStatement or FinancialDocumentType.InvestmentMovements or FinancialDocumentType.InvestmentPosition
                => accountId is not null && creditCardId is null,
            FinancialDocumentType.CreditCardInvoice
                => creditCardId is not null && accountId is null,
            _ => true
        };
    }

    private static ImportRecord CreateInvalidRecord(ImportedDocument document, RejectedParseLine rejected)
    {
        var description = string.IsNullOrWhiteSpace(rejected.Content) ? $"Linha {rejected.LineNumber}" : rejected.Content.Trim();
        if (description.Length > 500)
        {
            description = description[..500];
        }

        return new ImportRecord
        {
            Id = Guid.NewGuid(),
            WorkspaceId = document.WorkspaceId,
            ImportedDocumentId = document.Id,
            AccountId = document.AccountId,
            CreditCardId = document.CreditCardId,
            OriginalDescription = description,
            NormalizedDescription = DescriptionNormalizer.Normalize(description),
            CompetenceMonth = string.Empty,
            Currency = "BRL",
            Kind = TransactionKind.Other,
            Direction = CashDirection.Outflow,
            Status = ImportRecordStatus.Invalid,
            IncludeOnConfirm = false,
            Inconsistency = $"Linha {rejected.LineNumber}: {rejected.Reason}",
            Fingerprint = string.Empty
        };
    }

    private async Task<ImportBatch> LoadBatchAsync(Guid id, CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        return await _db.ImportBatches
            .Include(x => x.Documents)
            .ThenInclude(x => x.Records)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
            ?? throw new NotFoundException("Importação não encontrada.");
    }

    private async Task<ImportedDocument> LoadDocumentAsync(Guid batchId, Guid documentId, CancellationToken cancellationToken)
    {
        var batch = await LoadBatchAsync(batchId, cancellationToken);
        EnsurePreview(batch);
        return batch.Documents.FirstOrDefault(x => x.Id == documentId)
            ?? throw new NotFoundException("Documento não encontrado.");
    }

    private static void EnsurePreview(ImportBatch batch)
    {
        if (batch.Status != ImportBatchStatus.Preview)
        {
            throw new ConflictException("Esta importação não está mais em prévia.");
        }
    }

    private static string? ReadSample(MemoryStream buffer)
    {
        buffer.Position = 0;
        using var reader = new StreamReader(buffer, leaveOpen: true);
        var sample = reader.ReadToEnd();
        buffer.Position = 0;
        return sample.Length > 4000 ? sample[..4000] : sample;
    }

    private static ImportBatchSummaryDto ToSummary(ImportBatch batch)
    {
        var records = batch.Documents.SelectMany(x => x.Records).ToList();
        return new ImportBatchSummaryDto(
            batch.Id,
            batch.Status,
            batch.CreatedAt,
            batch.ConfirmedAt,
            batch.ReversedAt,
            batch.Documents.Count,
            records.Count,
            records.Count(x => x.Status == ImportRecordStatus.DuplicateSuspect),
            CountInconsistencies(batch));
    }

    private static ImportPreviewDto ToPreview(ImportBatch batch)
    {
        var records = batch.Documents.SelectMany(x => x.Records).ToList();
        var included = records.Where(x => x.IncludeOnConfirm && x.Amount is not null).ToList();
        var summary = new ImportPreviewSummaryDto(
            records.Count,
            records.Count(x => x.Status == ImportRecordStatus.Ready),
            records.Count(x => x.Status == ImportRecordStatus.DuplicateSuspect),
            records.Count(x => x.CategoryId is not null && !x.NeedsCategoryReview),
            records.Count(x => x.NeedsCategoryReview),
            included.Where(x => x.Kind == TransactionKind.Income).Sum(x => x.Amount ?? 0),
            included.Where(x => x.Kind is TransactionKind.Expense or TransactionKind.Fee).Sum(x => x.Amount ?? 0),
            included.Where(x => x.Kind is TransactionKind.Transfer or TransactionKind.InvoicePayment).Sum(x => x.Amount ?? 0),
            CountInconsistencies(batch),
            batch.Documents.Count(x => x.RequiresManualSelection),
            included.Where(x => x.Kind is TransactionKind.Other or TransactionKind.Refund).Sum(x => x.Amount ?? 0),
            included.Where(x => x.Kind == TransactionKind.InvoicePayment).Sum(x => x.Amount ?? 0));

        return new ImportPreviewDto(
            batch.Id,
            batch.Status,
            batch.CreatedAt,
            batch.ConfirmedAt,
            batch.ReversedAt,
            summary,
            batch.Documents.Select(ToDocument).ToList());
    }

    private static ImportedDocumentDto ToDocument(ImportedDocument document)
    {
        var headers = string.IsNullOrWhiteSpace(document.DetectedCsvHeaders)
            ? []
            : JsonSerializer.Deserialize<List<string>>(document.DetectedCsvHeaders, JsonOptions) ?? [];
        var mapping = string.IsNullOrWhiteSpace(document.CsvMappingJson)
            ? null
            : JsonSerializer.Deserialize<CsvColumnMappingDto>(document.CsvMappingJson, JsonOptions);

        return new ImportedDocumentDto(
            document.Id,
            document.OriginalFileName,
            document.Format,
            document.DocumentType,
            document.ParserId,
            document.LayoutVersion,
            document.DetectionConfidence,
            document.RequiresManualSelection,
            document.RequiresOcr,
            document.RequiresCsvMapping,
            headers,
            mapping,
            document.InstitutionId,
            document.AccountId,
            document.CreditCardId,
            document.ExtractedTextPreview,
            document.Notes,
            document.Sha256,
            document.OpeningBalance,
            document.ClosingBalance,
            document.ClosingBalanceDate,
            document.AvailableBalance,
            document.MovementNet,
            document.ExpectedClosingBalance,
            document.BalanceDivergence,
            document.BalanceValidationStatus,
            document.Records.OrderBy(x => x.TransactionDate).Select(record => new ImportRecordDto(
                record.Id,
                record.AccountId,
                record.CreditCardId,
                record.ExternalId,
                record.TransactionDate,
                record.CompetenceMonth,
                record.OriginalDescription,
                record.Amount,
                record.Currency,
                record.Kind,
                record.Direction,
                record.Status,
                record.Inconsistency,
                record.IncludeOnConfirm,
                record.CategoryId,
                record.CategoryConfidence,
                record.CategorizationSource,
                record.NeedsCategoryReview)).ToList());
    }

    private static void ApplyDeclaredBalances(ImportedDocument document, ParseResult result)
    {
        document.OpeningBalance = result.Balances?.OpeningBalance;
        document.ClosingBalance = result.Balances?.ClosingBalance;
        document.ClosingBalanceDate = result.Balances?.ClosingBalanceDate;
        document.AvailableBalance = result.Balances?.AvailableBalance;

        var check = DocumentBalanceCheck.Evaluate(
            document.OpeningBalance,
            document.ClosingBalance,
            result.Transactions.Select(x => x.SignedAmount));
        document.MovementNet = check.MovementNet;
        document.ExpectedClosingBalance = check.ExpectedClosingBalance;
        document.BalanceDivergence = check.Divergence;
        document.BalanceValidationStatus = check.Status;
    }

    private static void ClearDeclaredBalances(ImportedDocument document)
    {
        document.OpeningBalance = null;
        document.ClosingBalance = null;
        document.ClosingBalanceDate = null;
        document.AvailableBalance = null;
        document.MovementNet = null;
        document.ExpectedClosingBalance = null;
        document.BalanceDivergence = null;
        document.BalanceValidationStatus = BalanceValidationStatus.NotProvided;
    }

    private static int CountInconsistencies(ImportBatch batch) =>
        batch.Documents.SelectMany(x => x.Records).Count(x => x.Status is ImportRecordStatus.Invalid or ImportRecordStatus.NeedsMapping)
        + batch.Documents.Count(x => x.RequiresOcr || x.RequiresCsvMapping || x.BalanceValidationStatus == BalanceValidationStatus.Divergent);

    private void EnsureWorkspace()
    {
        if (_currentUser.WorkspaceId is null)
        {
            throw new ForbiddenException("Workspace não selecionado.");
        }
    }
}
