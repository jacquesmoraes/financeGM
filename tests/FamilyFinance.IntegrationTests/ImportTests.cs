using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FamilyFinance.Application.Contracts;
using FamilyFinance.Core.Entities;
using FamilyFinance.Core.Enums;
using FamilyFinance.Core.Import;
using FamilyFinance.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FamilyFinance.IntegrationTests;

public sealed class ImportTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public ImportTests(ApiFactory factory)
    {
        _factory = factory;
    }

    public Task InitializeAsync() => _factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Csv_preview_confirm_and_reverse_work()
    {
        var client = await AuthenticatedClientAsync();
        var institutions = await client.GetFromJsonAsync<List<InstitutionDto>>("/api/institutions", JsonOptions);
        var accountResponse = await client.PostAsJsonAsync("/api/accounts", new UpsertAccountRequest(
            institutions!.First(x => x.Code == "BB").Id,
            "Conta conjunta BB",
            AccountKind.Checking,
            AccountOwnership.Joint,
            null), JsonOptions);
        var account = await accountResponse.Content.ReadFromJsonAsync<AccountDto>(JsonOptions);

        using var content = new MultipartFormDataContent();
        var csv = """
            data;descricao;valor
            15/01/2026;Padaria;-10,50
            16/01/2026;Salario;1000,00
            """;
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(csv));
        file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        content.Add(file, "files", "extrato.csv");
        content.Add(new StringContent(account!.Id.ToString()), "accountId");

        var upload = await client.PostAsync("/api/imports", content);
        Assert.Equal(HttpStatusCode.OK, upload.StatusCode);
        var preview = await upload.Content.ReadFromJsonAsync<ImportPreviewDto>(JsonOptions);
        Assert.NotNull(preview);
        Assert.Equal(ImportBatchStatus.Preview, preview!.Status);
        Assert.Equal(2, preview.Summary.Found);
        Assert.Equal(TransactionKind.Expense, preview.Documents[0].Records.Single(x => x.OriginalDescription == "Padaria").Kind);
        var salary = preview.Documents[0].Records.Single(x => x.OriginalDescription == "Salario");
        Assert.Equal(TransactionKind.Income, salary.Kind);
        Assert.Null(salary.CategoryId);
        Assert.False(salary.NeedsCategoryReview);
        Assert.True(preview.Documents[0].Records.Single(x => x.OriginalDescription == "Padaria").NeedsCategoryReview);
        Assert.Equal(10.50m, preview.Summary.ExpenseTotal);
        Assert.Equal(1000.00m, preview.Summary.IncomeTotal);
        Assert.Equal(0m, preview.Summary.PendingTotal);
        Assert.Equal(1, preview.Summary.PendingReview);

        var categories = await client.GetFromJsonAsync<List<CategoryDto>>("/api/categories", JsonOptions);
        Assert.Contains(categories!, x => x.Name == "Alimentação");

        var confirm = await client.PostAsync($"/api/imports/{preview.Id}/confirm", null);
        Assert.Equal(HttpStatusCode.OK, confirm.StatusCode);

        var transactions = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions", JsonOptions);
        Assert.Equal(2, transactions!.Count);
        var importedSalary = transactions.Single(x => x.OriginalDescription == "Salario");
        Assert.Equal(ReviewStatus.Confirmed, importedSalary.ReviewStatus);
        Assert.Null(importedSalary.CategoryId);
        Assert.Equal(ReviewStatus.Pending, transactions.Single(x => x.OriginalDescription == "Padaria").ReviewStatus);

        var reverse = await client.PostAsync($"/api/imports/{preview.Id}/reverse", null);
        Assert.Equal(HttpStatusCode.NoContent, reverse.StatusCode);
        transactions = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions", JsonOptions);
        Assert.Empty(transactions!);
        var listed = await client.GetFromJsonAsync<List<ImportBatchSummaryDto>>("/api/imports", JsonOptions);
        Assert.DoesNotContain(listed!, batch => batch.Id == preview.Id);
        var missing = await client.GetAsync($"/api/imports/{preview.Id}");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task Confirmed_preview_follows_later_transaction_category()
    {
        var client = await AuthenticatedClientAsync();
        var institutions = await client.GetFromJsonAsync<List<InstitutionDto>>("/api/institutions", JsonOptions);
        var accountResponse = await client.PostAsJsonAsync("/api/accounts", new UpsertAccountRequest(
            institutions!.First(x => x.Code == "BB").Id,
            "Conta conjunta BB",
            AccountKind.Checking,
            AccountOwnership.Joint,
            null), JsonOptions);
        var account = await accountResponse.Content.ReadFromJsonAsync<AccountDto>(JsonOptions);
        var preview = await UploadCsvAsync(client, account!.Id, "15/01/2026;Padaria;-10,50");
        Assert.True(Assert.Single(preview.Documents[0].Records).NeedsCategoryReview);

        (await client.PostAsync($"/api/imports/{preview.Id}/confirm", null)).EnsureSuccessStatusCode();
        var confirmed = await client.GetFromJsonAsync<ImportPreviewDto>($"/api/imports/{preview.Id}", JsonOptions);
        Assert.Equal(1, confirmed!.Summary.PendingReview);
        Assert.True(Assert.Single(confirmed.Documents[0].Records).NeedsCategoryReview);

        var imported = Assert.Single((await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions", JsonOptions))!);
        var categories = await client.GetFromJsonAsync<List<CategoryDto>>("/api/categories", JsonOptions);
        var categoryId = categories!.First(x => x.Name == "Alimentação").Id;
        (await client.PostAsJsonAsync(
            $"/api/transactions/{imported.Id}/category",
            new AssignCategoryRequest(categoryId, false),
            JsonOptions)).EnsureSuccessStatusCode();

        var pending = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions?pendingOnly=true", JsonOptions);
        Assert.Empty(pending!);

        var updated = await client.GetFromJsonAsync<ImportPreviewDto>($"/api/imports/{preview.Id}", JsonOptions);
        var record = Assert.Single(updated!.Documents[0].Records);
        Assert.Equal(0, updated.Summary.PendingReview);
        Assert.Equal(categoryId, record.CategoryId);
        Assert.False(record.NeedsCategoryReview);
    }

    [Fact]
    public async Task Created_rule_prefills_same_merchant_on_next_preview()
    {
        var client = await AuthenticatedClientAsync();
        var institutions = await client.GetFromJsonAsync<List<InstitutionDto>>("/api/institutions", JsonOptions);
        var accountResponse = await client.PostAsJsonAsync("/api/accounts", new UpsertAccountRequest(
            institutions!.First(x => x.Code == "BB").Id,
            "Conta conjunta BB",
            AccountKind.Checking,
            AccountOwnership.Joint,
            null), JsonOptions);
        var account = await accountResponse.Content.ReadFromJsonAsync<AccountDto>(JsonOptions);
        var categories = await client.GetFromJsonAsync<List<CategoryDto>>("/api/categories", JsonOptions);
        var categoryId = categories!.First(x => x.Name == "Alimentação").Id;

        var firstPreview = await UploadCsvAsync(client, account!.Id, "15/01/2026;Pix - Enviado - 15/01 12:18 Loja Teste;-32,10");
        var confirm = await client.PostAsync($"/api/imports/{firstPreview.Id}/confirm", null);
        Assert.Equal(HttpStatusCode.OK, confirm.StatusCode);

        var transactions = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions", JsonOptions);
        var imported = Assert.Single(transactions!);
        var assigned = await client.PostAsJsonAsync(
            $"/api/transactions/{imported.Id}/category",
            new AssignCategoryRequest(categoryId, true),
            JsonOptions);
        assigned.EnsureSuccessStatusCode();

        var rules = await client.GetFromJsonAsync<List<CategorizationRuleDto>>("/api/categorization-rules", JsonOptions);
        Assert.Contains(rules!, rule => rule.Pattern == "PIX - ENVIADO - LOJA TESTE");

        var secondPreview = await UploadCsvAsync(client, account.Id, "16/02/2026;Pix - Enviado - 16/02 09:10 Loja Teste;-18,40");
        var record = Assert.Single(secondPreview.Documents[0].Records);
        Assert.Equal(categoryId, record.CategoryId);
        Assert.Equal(CategorizationSource.UserRule, record.CategorizationSource);
        Assert.Equal(TransactionKind.Other, record.Kind);
        Assert.True(record.NeedsCategoryReview);
    }

    [Fact]
    public async Task Assign_category_merges_legacy_merchant_names_that_share_a_learning_key()
    {
        var client = await AuthenticatedClientAsync();
        var institutions = await client.GetFromJsonAsync<List<InstitutionDto>>("/api/institutions", JsonOptions);
        var accountResponse = await client.PostAsJsonAsync("/api/accounts", new UpsertAccountRequest(
            institutions!.First(x => x.Code == "BB").Id,
            "Conta conjunta BB",
            AccountKind.Checking,
            AccountOwnership.Joint,
            null), JsonOptions);
        var account = await accountResponse.Content.ReadFromJsonAsync<AccountDto>(JsonOptions);
        var categories = await client.GetFromJsonAsync<List<CategoryDto>>("/api/categories", JsonOptions);
        var firstCategoryId = categories!.First(x => x.Name == "Alimentação").Id;
        var nextCategoryId = categories.First(x => x.Name != "Alimentação" && x.ParentId is not null).Id;

        const string legacyName = "PIX AGENDADO - 15/01 LOJA DUPLICADA 010/999";
        var learningKey = DescriptionNormalizer.StableKey(legacyName);
        var preview = await UploadCsvAsync(client, account!.Id, "15/01/2026;Pix Agendado - 15/01 Loja Duplicada 010/999;-20,00");
        (await client.PostAsync($"/api/imports/{preview.Id}/confirm", null)).EnsureSuccessStatusCode();
        var imported = Assert.Single((await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions", JsonOptions))!);
        (await client.PostAsJsonAsync(
            $"/api/transactions/{imported.Id}/category",
            new AssignCategoryRequest(firstCategoryId, false),
            JsonOptions)).EnsureSuccessStatusCode();

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FamilyFinanceDbContext>();
            var learned = Assert.Single(
                await db.Merchants.IgnoreQueryFilters().ToListAsync(),
                item => DescriptionNormalizer.StableKey(item.NormalizedName) == learningKey);
            db.Merchants.Add(new Merchant
            {
                Id = Guid.NewGuid(),
                WorkspaceId = learned.WorkspaceId,
                Name = "Pix Agendado - 15/01 Loja Duplicada 010/999",
                NormalizedName = legacyName,
                CategoryId = firstCategoryId,
                Origin = MerchantOrigin.Manual,
                CreatedAt = DateTimeOffset.UtcNow.AddDays(-2),
                UpdatedAt = DateTimeOffset.UtcNow.AddDays(-2)
            });
            await db.SaveChangesAsync();
        }

        var assigned = await client.PostAsJsonAsync(
            $"/api/transactions/{imported.Id}/category",
            new AssignCategoryRequest(nextCategoryId, false),
            JsonOptions);
        assigned.EnsureSuccessStatusCode();
        var updated = await assigned.Content.ReadFromJsonAsync<TransactionDto>(JsonOptions);
        Assert.Equal(nextCategoryId, updated!.CategoryId);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FamilyFinanceDbContext>();
            var merchants = (await db.Merchants.IgnoreQueryFilters().ToListAsync())
                .Where(item => DescriptionNormalizer.StableKey(item.NormalizedName) == learningKey)
                .ToList();
            var merchant = Assert.Single(merchants);
            Assert.Equal(nextCategoryId, merchant.CategoryId);
            Assert.Equal(learningKey, merchant.NormalizedName);
        }
    }

    [Fact]
    public async Task Rule_with_kind_stops_same_pix_from_staying_pending()
    {
        var client = await AuthenticatedClientAsync();
        var institutions = await client.GetFromJsonAsync<List<InstitutionDto>>("/api/institutions", JsonOptions);
        var accountResponse = await client.PostAsJsonAsync("/api/accounts", new UpsertAccountRequest(
            institutions!.First(x => x.Code == "BB").Id,
            "Conta conjunta BB",
            AccountKind.Checking,
            AccountOwnership.Joint,
            null), JsonOptions);
        var account = await accountResponse.Content.ReadFromJsonAsync<AccountDto>(JsonOptions);
        var categories = await client.GetFromJsonAsync<List<CategoryDto>>("/api/categories", JsonOptions);
        var categoryId = categories!.First(x => x.Name == "Alimentação").Id;

        var firstPreview = await UploadCsvAsync(client, account!.Id, "15/01/2026;Pix - Enviado - 15/01 12:18 123/456 Loja Teste;-32,10");
        var confirm = await client.PostAsync($"/api/imports/{firstPreview.Id}/confirm", null);
        Assert.Equal(HttpStatusCode.OK, confirm.StatusCode);

        var transactions = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions", JsonOptions);
        var imported = Assert.Single(transactions!);
        Assert.Equal(TransactionKind.Other, imported.Kind);

        var kindAssigned = await client.PostAsJsonAsync(
            $"/api/transactions/{imported.Id}/kind",
            new AssignKindRequest(TransactionKind.Expense),
            JsonOptions);
        kindAssigned.EnsureSuccessStatusCode();

        var assigned = await client.PostAsJsonAsync(
            $"/api/transactions/{imported.Id}/category",
            new AssignCategoryRequest(categoryId, true),
            JsonOptions);
        assigned.EnsureSuccessStatusCode();

        var rules = await client.GetFromJsonAsync<List<CategorizationRuleDto>>("/api/categorization-rules", JsonOptions);
        var rule = Assert.Single(rules!, item => item.Pattern == "PIX - ENVIADO - LOJA TESTE");
        Assert.Equal(TransactionKind.Expense, rule.KindOverride);

        var secondPreview = await UploadCsvAsync(client, account.Id, "16/02/2026;Pix - Enviado - 16/02 09:10 654/321 Loja Teste;-18,40");
        var record = Assert.Single(secondPreview.Documents[0].Records);
        Assert.Equal(categoryId, record.CategoryId);
        Assert.Equal(TransactionKind.Expense, record.Kind);
        Assert.Equal(CategorizationSource.UserRule, record.CategorizationSource);
        Assert.False(record.NeedsCategoryReview);
        Assert.Equal(0, secondPreview.Summary.PendingReview);
    }

    [Fact]
    public async Task Apply_to_similar_recategorizes_matching_open_transactions()
    {
        var client = await AuthenticatedClientAsync();
        var institutions = await client.GetFromJsonAsync<List<InstitutionDto>>("/api/institutions", JsonOptions);
        var accountResponse = await client.PostAsJsonAsync("/api/accounts", new UpsertAccountRequest(
            institutions!.First(x => x.Code == "BB").Id,
            "Conta conjunta BB",
            AccountKind.Checking,
            AccountOwnership.Joint,
            null), JsonOptions);
        var account = await accountResponse.Content.ReadFromJsonAsync<AccountDto>(JsonOptions);
        var categories = await client.GetFromJsonAsync<List<CategoryDto>>("/api/categories", JsonOptions);
        var currentCategoryId = categories!.First(x => x.Name == "Alimentação").Id;
        var nextCategoryId = categories.First(x => x.Name != "Alimentação" && x.ParentId is not null).Id;

        var preview = await UploadCsvAsync(
            client,
            account!.Id,
            """
            15/01/2026;Pix - Enviado - 15/01 12:18 Loja Semelhante;-32,10
            16/02/2026;Pix - Enviado - 16/02 09:10 Loja Semelhante;-18,40
            17/02/2026;Outra Compra Distinta;-11,00
            """);
        var confirm = await client.PostAsync($"/api/imports/{preview.Id}/confirm", null);
        Assert.Equal(HttpStatusCode.OK, confirm.StatusCode);

        var transactions = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions", JsonOptions);
        var similar = transactions!.Where(item => item.OriginalDescription.Contains("Loja Semelhante")).OrderBy(item => item.TransactionDate).ToList();
        var other = Assert.Single(transactions!, item => item.OriginalDescription == "Outra Compra Distinta");
        Assert.Equal(2, similar.Count);

        foreach (var item in similar)
        {
            var assigned = await client.PostAsJsonAsync(
                $"/api/transactions/{item.Id}/category",
                new AssignCategoryRequest(currentCategoryId),
                JsonOptions);
            assigned.EnsureSuccessStatusCode();
        }

        var otherAssigned = await client.PostAsJsonAsync(
            $"/api/transactions/{other.Id}/category",
            new AssignCategoryRequest(currentCategoryId),
            JsonOptions);
        otherAssigned.EnsureSuccessStatusCode();

        var similarCount = await client.GetFromJsonAsync<SimilarTransactionsDto>(
            $"/api/transactions/{similar[0].Id}/similar",
            JsonOptions);
        Assert.Equal(1, similarCount!.OpenCount);
        Assert.Equal(0, similarCount.ClosedCount);

        var withoutSimilar = await client.PostAsJsonAsync(
            $"/api/transactions/{similar[0].Id}/category",
            new AssignCategoryRequest(nextCategoryId),
            JsonOptions);
        withoutSimilar.EnsureSuccessStatusCode();

        var afterSingle = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions", JsonOptions);
        Assert.Equal(nextCategoryId, afterSingle!.Single(item => item.Id == similar[0].Id).CategoryId);
        Assert.Equal(currentCategoryId, afterSingle.Single(item => item.Id == similar[1].Id).CategoryId);

        foreach (var item in similar)
        {
            var restored = await client.PostAsJsonAsync(
                $"/api/transactions/{item.Id}/category",
                new AssignCategoryRequest(currentCategoryId),
                JsonOptions);
            restored.EnsureSuccessStatusCode();
        }

        var applied = await client.PostAsJsonAsync(
            $"/api/transactions/{similar[0].Id}/category",
            new AssignCategoryRequest(nextCategoryId, false, true),
            JsonOptions);
        applied.EnsureSuccessStatusCode();

        var afterSimilar = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions", JsonOptions);
        Assert.Equal(nextCategoryId, afterSimilar!.Single(item => item.Id == similar[0].Id).CategoryId);
        Assert.Equal(nextCategoryId, afterSimilar.Single(item => item.Id == similar[1].Id).CategoryId);
        Assert.Equal(currentCategoryId, afterSimilar.Single(item => item.Id == other.Id).CategoryId);
    }

    [Fact]
    public async Task Apply_to_similar_skips_closed_months()
    {
        var client = await AuthenticatedClientAsync();
        var institutions = await client.GetFromJsonAsync<List<InstitutionDto>>("/api/institutions", JsonOptions);
        var accountResponse = await client.PostAsJsonAsync("/api/accounts", new UpsertAccountRequest(
            institutions!.First(x => x.Code == "BB").Id,
            "Conta conjunta BB",
            AccountKind.Checking,
            AccountOwnership.Joint,
            null), JsonOptions);
        var account = await accountResponse.Content.ReadFromJsonAsync<AccountDto>(JsonOptions);
        var categories = await client.GetFromJsonAsync<List<CategoryDto>>("/api/categories", JsonOptions);
        var currentCategoryId = categories!.First(x => x.Name == "Alimentação").Id;
        var nextCategoryId = categories.First(x => x.Name != "Alimentação" && x.ParentId is not null).Id;

        var preview = await UploadCsvAsync(
            client,
            account!.Id,
            """
            15/01/2026;Servico Semelhante Teste;-32,10
            16/02/2026;Servico Semelhante Teste;-18,40
            """);
        (await client.PostAsync($"/api/imports/{preview.Id}/confirm", null)).EnsureSuccessStatusCode();

        var transactions = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions", JsonOptions);
        var january = Assert.Single(transactions!, item => item.CompetenceMonth == "2026-01");
        var february = Assert.Single(transactions!, item => item.CompetenceMonth == "2026-02");
        foreach (var item in new[] { january, february })
        {
            (await client.PostAsJsonAsync(
                $"/api/transactions/{item.Id}/kind",
                new AssignKindRequest(TransactionKind.Expense),
                JsonOptions)).EnsureSuccessStatusCode();
            (await client.PostAsJsonAsync(
                $"/api/transactions/{item.Id}/category",
                new AssignCategoryRequest(currentCategoryId),
                JsonOptions)).EnsureSuccessStatusCode();
        }

        (await client.PostAsJsonAsync("/api/monthly-close/2026-01/confirm-coverage", new ConfirmCoverageRequest(
            account.Id,
            null,
            FinancialDocumentType.BankStatement,
            CoverageConfirmationKind.PeriodConfirmed,
            "Extrato sintético conferido para janeiro."), JsonOptions)).EnsureSuccessStatusCode();
        (await client.PostAsync("/api/monthly-close/2026-01/close", null)).EnsureSuccessStatusCode();

        var similarCount = await client.GetFromJsonAsync<SimilarTransactionsDto>(
            $"/api/transactions/{february.Id}/similar",
            JsonOptions);
        Assert.Equal(0, similarCount!.OpenCount);
        Assert.Equal(1, similarCount.ClosedCount);

        (await client.PostAsJsonAsync(
            $"/api/transactions/{february.Id}/category",
            new AssignCategoryRequest(nextCategoryId, false, true),
            JsonOptions)).EnsureSuccessStatusCode();

        var after = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions", JsonOptions);
        Assert.Equal(currentCategoryId, after!.Single(item => item.Id == january.Id).CategoryId);
        Assert.Equal(nextCategoryId, after.Single(item => item.Id == february.Id).CategoryId);
    }

    [Fact]
    public async Task Seeded_rule_categorizes_known_merchant_on_preview()
    {
        var client = await AuthenticatedClientAsync();
        var institutions = await client.GetFromJsonAsync<List<InstitutionDto>>("/api/institutions", JsonOptions);
        var accountResponse = await client.PostAsJsonAsync("/api/accounts", new UpsertAccountRequest(
            institutions!.First(x => x.Code == "BB").Id,
            "Conta conjunta BB",
            AccountKind.Checking,
            AccountOwnership.Joint,
            null), JsonOptions);
        var account = await accountResponse.Content.ReadFromJsonAsync<AccountDto>(JsonOptions);

        using var content = new MultipartFormDataContent();
        var csv = "data;descricao;valor\n15/01/2026;SMART MERCADO;-32,10\n";
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(csv));
        file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        content.Add(file, "files", "extrato.csv");
        content.Add(new StringContent(account!.Id.ToString()), "accountId");

        var upload = await client.PostAsync("/api/imports", content);
        var preview = await upload.Content.ReadFromJsonAsync<ImportPreviewDto>(JsonOptions);
        var record = preview!.Documents[0].Records.Single();
        Assert.NotNull(record.CategoryId);
        Assert.False(record.NeedsCategoryReview);
        Assert.Equal(CategorizationSource.UserRule, record.CategorizationSource);
    }

    [Fact]
    public async Task Xlsx_preview_reads_tabular_sheet()
    {
        var client = await AuthenticatedClientAsync();
        var institutions = await client.GetFromJsonAsync<List<InstitutionDto>>("/api/institutions", JsonOptions);
        var accountResponse = await client.PostAsJsonAsync("/api/accounts", new UpsertAccountRequest(
            institutions!.First(x => x.Code == "BB").Id,
            "Conta conjunta BB",
            AccountKind.Checking,
            AccountOwnership.Joint,
            null), JsonOptions);
        var account = await accountResponse.Content.ReadFromJsonAsync<AccountDto>(JsonOptions);

        using var workbook = new ClosedXML.Excel.XLWorkbook();
        var sheet = workbook.AddWorksheet("Extrato");
        sheet.Cell(1, 1).Value = "data";
        sheet.Cell(1, 2).Value = "descricao";
        sheet.Cell(1, 3).Value = "valor";
        sheet.Cell(2, 1).Value = "15/01/2026";
        sheet.Cell(2, 2).Value = "Padaria";
        sheet.Cell(2, 3).Value = "-10,50";
        sheet.Cell(3, 1).Value = "16/01/2026";
        sheet.Cell(3, 2).Value = "Salario";
        sheet.Cell(3, 3).Value = "1000,00";
        await using var xlsx = new MemoryStream();
        workbook.SaveAs(xlsx);

        using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(xlsx.ToArray());
        file.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
        content.Add(file, "files", "extrato.xlsx");
        content.Add(new StringContent(account!.Id.ToString()), "accountId");

        var upload = await client.PostAsync("/api/imports", content);
        Assert.Equal(HttpStatusCode.OK, upload.StatusCode);
        var preview = await upload.Content.ReadFromJsonAsync<ImportPreviewDto>(JsonOptions);
        Assert.NotNull(preview);
        Assert.Equal(FamilyFinance.Core.Enums.DocumentFormat.Xlsx, preview!.Documents[0].Format);
        Assert.Equal("generic-xlsx", preview.Documents[0].ParserId);
        Assert.Equal(2, preview.Summary.Found);
        Assert.Equal(TransactionKind.Expense, preview.Documents[0].Records.Single(x => x.OriginalDescription == "Padaria").Kind);
        Assert.Equal(TransactionKind.Income, preview.Documents[0].Records.Single(x => x.OriginalDescription == "Salario").Kind);
    }

    [Fact]
    public async Task Xp_position_xlsx_preview_does_not_create_cash_transactions()
    {
        var client = await AuthenticatedClientAsync();
        var institutions = await client.GetFromJsonAsync<List<InstitutionDto>>("/api/institutions", JsonOptions);
        var accountResponse = await client.PostAsJsonAsync("/api/accounts", new UpsertAccountRequest(
            institutions!.First(x => x.Code == "XP").Id,
            "Investimentos XP",
            AccountKind.Investment,
            AccountOwnership.Joint,
            null), JsonOptions);
        var account = await accountResponse.Content.ReadFromJsonAsync<AccountDto>(JsonOptions);

        using var workbook = new ClosedXML.Excel.XLWorkbook();
        var sheet = workbook.AddWorksheet("Sua carteira");
        sheet.Range("F1:G1").Merge();
        sheet.Cell(1, 6).Value = "Conta: 000 | 15/01/2026, 10:00";
        sheet.Cell(3, 2).Value = "Total investido";
        sheet.Cell(3, 3).Value = "Saldo Disponível";
        sheet.Cell(4, 2).Value = "150,00";
        sheet.Cell(4, 3).Value = "20,00";
        sheet.Range("A6:F6").Merge();
        sheet.Cell(6, 1).Value = "Fundos de Investimentos";
        sheet.Cell(8, 1).Value = "10% | Renda Fixa";
        sheet.Cell(8, 4).Value = "Saldo";
        sheet.Cell(8, 5).Value = "% Alocação";
        sheet.Cell(8, 6).Value = "Valor aplicado";
        sheet.Cell(8, 7).Value = "Saldo líquido";
        sheet.Cell(9, 1).Value = "Fundo Sintetico RF";
        sheet.Cell(9, 4).Value = "100,00";
        sheet.Cell(9, 7).Value = "95,00";
        sheet.Range("A12:F12").Merge();
        sheet.Cell(12, 1).Value = "Ações";
        sheet.Cell(14, 1).Value = "5% | Renda Variável Brasil";
        sheet.Cell(14, 2).Value = "Saldo";
        sheet.Cell(14, 3).Value = "% Alocação";
        sheet.Cell(15, 1).Value = "ABCD3";
        sheet.Cell(15, 2).Value = "50,00";
        await using var xlsx = new MemoryStream();
        workbook.SaveAs(xlsx);

        using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(xlsx.ToArray());
        file.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
        content.Add(file, "files", "posicao.xlsx");
        content.Add(new StringContent(account!.Id.ToString()), "accountId");
        content.Add(new StringContent(nameof(FinancialDocumentType.InvestmentPosition)), "documentType");

        var upload = await client.PostAsync("/api/imports", content);
        Assert.Equal(HttpStatusCode.OK, upload.StatusCode);
        var preview = await upload.Content.ReadFromJsonAsync<ImportPreviewDto>(JsonOptions);
        Assert.Equal("xp-position-xlsx", preview!.Documents[0].ParserId);
        Assert.Equal(FinancialDocumentType.InvestmentPosition, preview.Documents[0].DocumentType);
        Assert.Equal(2, preview.Summary.Found);
        Assert.False(preview.Documents[0].RequiresCsvMapping);

        var confirm = await client.PostAsync($"/api/imports/{preview.Id}/confirm", null);
        Assert.Equal(HttpStatusCode.OK, confirm.StatusCode);
        var transactions = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions", JsonOptions);
        Assert.Empty(transactions!);
    }

    [Fact]
    public async Task Bb_invoice_ofx_converts_foreign_purchase_and_blocks_until_amount_matches_ledger()
    {
        var client = await AuthenticatedClientAsync();
        var card = await CreateBbCardAsync(client);
        var ofx = BbInvoiceOfx("-120.84");
        var preview = await UploadOfxAsync(client, ofx, card.Id);
        var document = preview.Documents[0];
        var foreign = Assert.Single(document.Records, x => x.ExternalId == "USD1");

        Assert.Equal(106.41m, foreign.Amount);
        Assert.StartsWith("Compra internacional:", foreign.Inconsistency);
        Assert.Equal(BalanceValidationStatus.Divergent, document.BalanceValidationStatus);
        Assert.Equal(120.64m, document.ExpectedClosingBalance);
        Assert.Equal(0.20m, document.BalanceDivergence);

        var blocked = await client.PostAsync($"/api/imports/{preview.Id}/confirm", null);
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);

        var adjustedResponse = await client.PatchAsJsonAsync(
            $"/api/imports/{preview.Id}/records/{foreign.Id}",
            new UpdateImportRecordRequest(true, Amount: 106.61m),
            JsonOptions);
        adjustedResponse.EnsureSuccessStatusCode();
        var adjusted = (await adjustedResponse.Content.ReadFromJsonAsync<ImportPreviewDto>(JsonOptions))!;
        var adjustedDocument = adjusted.Documents[0];
        Assert.Equal(106.61m, adjustedDocument.Records.Single(x => x.ExternalId == "USD1").Amount);
        Assert.Equal(BalanceValidationStatus.Matched, adjustedDocument.BalanceValidationStatus);

        (await client.PostAsync($"/api/imports/{preview.Id}/confirm", null)).EnsureSuccessStatusCode();
        var transactions = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions", JsonOptions);
        Assert.Equal(106.61m, transactions!.Single(x => x.OriginalDescription == "LOJA EXTERIOR").Amount);

        var again = await UploadOfxAsync(client, ofx.Replace("20261005", "20261006"), card.Id);
        var repeated = Assert.Single(again.Documents[0].Records, x => x.ExternalId == "USD1");
        Assert.Equal(ImportRecordStatus.DuplicateSuspect, repeated.Status);
        Assert.False(repeated.IncludeOnConfirm);
    }

    [Fact]
    public async Task Bb_invoice_ofx_keeps_records_and_totals_after_destination_is_associated()
    {
        var client = await AuthenticatedClientAsync();
        var card = await CreateBbCardAsync(client);
        using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(BbInvoiceOfx("-120.84")));
        file.Headers.ContentType = new MediaTypeHeaderValue("application/x-ofx");
        content.Add(file, "files", "fatura-bb.ofx");
        content.Add(new StringContent(nameof(FinancialDocumentType.CreditCardInvoice)), "documentType");

        var upload = await client.PostAsync("/api/imports", content);
        upload.EnsureSuccessStatusCode();
        var preview = (await upload.Content.ReadFromJsonAsync<ImportPreviewDto>(JsonOptions))!;
        var document = preview.Documents[0];
        Assert.True(document.RequiresManualSelection);
        Assert.Equal(4, preview.Summary.Found);
        Assert.Equal(120.64m, document.ExpectedClosingBalance);

        var foreignBeforeTarget = document.Records.Single(x => x.ExternalId == "USD1");
        var adjustedBeforeTarget = await client.PatchAsJsonAsync(
            $"/api/imports/{preview.Id}/records/{foreignBeforeTarget.Id}",
            new UpdateImportRecordRequest(true, Amount: 106.61m),
            JsonOptions);
        adjustedBeforeTarget.EnsureSuccessStatusCode();

        var associatedResponse = await client.PostAsJsonAsync(
            $"/api/imports/{preview.Id}/documents/{document.Id}/target",
            new SelectImportTargetRequest(null, null, card.Id, FinancialDocumentType.CreditCardInvoice),
            JsonOptions);
        associatedResponse.EnsureSuccessStatusCode();
        var associated = (await associatedResponse.Content.ReadFromJsonAsync<ImportPreviewDto>(JsonOptions))!;
        var associatedDocument = associated.Documents[0];

        Assert.Equal(4, associated.Summary.Found);
        Assert.Equal(4, associatedDocument.Records.Count);
        Assert.False(associatedDocument.RequiresManualSelection);
        Assert.Equal(card.Id, associatedDocument.CreditCardId);
        Assert.Equal(120.84m, associatedDocument.ExpectedClosingBalance);
        Assert.Equal(BalanceValidationStatus.Matched, associatedDocument.BalanceValidationStatus);
        Assert.Equal(106.61m, associatedDocument.Records.Single(x => x.ExternalId == "USD1").Amount);
        Assert.StartsWith("Compra internacional:", associatedDocument.Records.Single(x => x.ExternalId == "USD1").Inconsistency);

        var foreign = associatedDocument.Records.Single(x => x.ExternalId == "USD1");
        var adjustedResponse = await client.PatchAsJsonAsync(
            $"/api/imports/{associated.Id}/records/{foreign.Id}",
            new UpdateImportRecordRequest(true, Amount: 106.61m),
            JsonOptions);
        adjustedResponse.EnsureSuccessStatusCode();

        var reassociatedResponse = await client.PostAsJsonAsync(
            $"/api/imports/{associated.Id}/documents/{associatedDocument.Id}/target",
            new SelectImportTargetRequest(null, null, card.Id, FinancialDocumentType.CreditCardInvoice),
            JsonOptions);
        reassociatedResponse.EnsureSuccessStatusCode();
        var reassociated = (await reassociatedResponse.Content.ReadFromJsonAsync<ImportPreviewDto>(JsonOptions))!;
        var preserved = reassociated.Documents[0].Records.Single(x => x.ExternalId == "USD1");
        Assert.Equal(106.61m, preserved.Amount);
        Assert.Equal(BalanceValidationStatus.Matched, reassociated.Documents[0].BalanceValidationStatus);
        Assert.StartsWith("Compra internacional:", preserved.Inconsistency);
    }

    [Fact]
    public async Task Bb_invoice_ofx_without_ledger_can_still_be_confirmed()
    {
        var client = await AuthenticatedClientAsync();
        var card = await CreateBbCardAsync(client);
        var preview = await UploadOfxAsync(client, BbInvoiceOfx(null), card.Id);
        Assert.Equal(BalanceValidationStatus.NotProvided, preview.Documents[0].BalanceValidationStatus);
        (await client.PostAsync($"/api/imports/{preview.Id}/confirm", null)).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task Import_without_target_cannot_be_confirmed()
    {
        var client = await AuthenticatedClientAsync();
        using var content = new MultipartFormDataContent();
        var csv = "data;descricao;valor\n15/01/2026;Padaria;-10,50\n";
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(csv));
        file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        content.Add(file, "files", "extrato.csv");

        var upload = await client.PostAsync("/api/imports", content);
        var preview = await upload.Content.ReadFromJsonAsync<ImportPreviewDto>(JsonOptions);
        var confirm = await client.PostAsync($"/api/imports/{preview!.Id}/confirm", null);
        Assert.Equal(HttpStatusCode.Conflict, confirm.StatusCode);
    }

    [Fact]
    public async Task Transactions_are_isolated_by_workspace()
    {
        var client = await AuthenticatedClientAsync();
        var transactions = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions", JsonOptions);
        Assert.Empty(transactions!);

        client.DefaultRequestHeaders.Remove("X-Workspace-Id");
        client.DefaultRequestHeaders.Add("X-Workspace-Id", Guid.NewGuid().ToString());
        var forbidden = await client.GetAsync("/api/transactions");
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
    }

    private static async Task<ImportPreviewDto> UploadCsvAsync(HttpClient client, Guid accountId, string row)
    {
        using var content = new MultipartFormDataContent();
        var csv = $"data;descricao;valor\n{row}\n";
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(csv));
        file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        content.Add(file, "files", "extrato.csv");
        content.Add(new StringContent(accountId.ToString()), "accountId");
        var upload = await client.PostAsync("/api/imports", content);
        Assert.Equal(HttpStatusCode.OK, upload.StatusCode);
        var preview = await upload.Content.ReadFromJsonAsync<ImportPreviewDto>(JsonOptions);
        Assert.NotNull(preview);
        return preview!;
    }

    private static async Task<CreditCardDto> CreateBbCardAsync(HttpClient client)
    {
        var institutions = await client.GetFromJsonAsync<List<InstitutionDto>>("/api/institutions", JsonOptions);
        var members = await client.GetFromJsonAsync<List<MemberDto>>("/api/members", JsonOptions);
        var response = await client.PostAsJsonAsync("/api/credit-cards", new UpsertCreditCardRequest(
            institutions!.First(x => x.Code == "BB").Id,
            members!.First().UserId,
            "Cartao BB sintetico",
            null,
            null,
            null,
            null), JsonOptions);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<CreditCardDto>(JsonOptions))!;
    }

    private static async Task<ImportPreviewDto> UploadOfxAsync(HttpClient client, string ofx, Guid cardId)
    {
        using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(ofx));
        file.Headers.ContentType = new MediaTypeHeaderValue("application/x-ofx");
        content.Add(file, "files", "fatura-bb.ofx");
        content.Add(new StringContent(cardId.ToString()), "creditCardId");
        content.Add(new StringContent(nameof(FinancialDocumentType.CreditCardInvoice)), "documentType");
        var upload = await client.PostAsync("/api/imports", content);
        upload.EnsureSuccessStatusCode();
        return (await upload.Content.ReadFromJsonAsync<ImportPreviewDto>(JsonOptions))!;
    }

    private static string BbInvoiceOfx(string? ledger)
    {
        var ledgerBlock = ledger is null
            ? string.Empty
            : $"""
            <LEDGERBAL>
            <BALAMT>{ledger}
            <DTASOF>20261005
            </LEDGERBAL>
            """;
        return $"""
            OFXHEADER:100
            <OFX>
            <SIGNONMSGSRSV1><SONRS><FI><ORG>Banco do Brasil</ORG><FID>1</FID></FI></SONRS></SIGNONMSGSRSV1>
            <CREDITCARDMSGSRSV1>
            <CCSTMTTRNRS>
            <CCSTMTRS>
            <CURDEF>BRL
            <CCACCTFROM><ACCTID>999</ACCTID></CCACCTFROM>
            <BANKTRANLIST>
            <STMTTRN>
            <TRNTYPE>CREDIT
            <DTPOSTED>20260901
            <TRNAMT>100.00
            <FITID>PAY1
            <MEMO>PGTO. CASH AG
            </STMTTRN>
            <STMTTRN>
            <TRNTYPE>PAYMENT
            <DTPOSTED>20260902
            <TRNAMT>-10.50
            <FITID>NAC1
            <MEMO>PADARIA
            </STMTTRN>
            <STMTTRN>
            <TRNTYPE>PAYMENT
            <DTPOSTED>20260907
            <TRNAMT>-20.00
            <FITID>USD1
            <MEMO>LOJA EXTERIOR
            <CURRENCY><CURRATE>5.3207</CURRATE><CURSYM>USD</CURSYM></CURRENCY>
            </STMTTRN>
            <STMTTRN>
            <TRNTYPE>PAYMENT
            <DTPOSTED>20260908
            <TRNAMT>-3.73
            <FITID>IOF1
            <MEMO>IOF - COMPRA NO EXTERIOR
            </STMTTRN>
            </BANKTRANLIST>
            {ledgerBlock}
            </CCSTMTRS>
            </CCSTMTTRNRS>
            </CREDITCARDMSGSRSV1>
            </OFX>
            """;
    }

    private async Task<HttpClient> AuthenticatedClientAsync()
    {
        var client = _factory.CreateClient(new() { HandleCookies = true });
        var response = await client.PostAsJsonAsync("/api/setup/bootstrap", new BootstrapRequest(
            "Ana",
            "ana@example.com",
            "Senha123",
            "Família"), JsonOptions);
        response.EnsureSuccessStatusCode();
        var session = await response.Content.ReadFromJsonAsync<AuthResponse>(JsonOptions);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session!.AccessToken);
        client.DefaultRequestHeaders.Add("X-Workspace-Id", session.Workspaces[0].Id.ToString());
        return client;
    }
}
