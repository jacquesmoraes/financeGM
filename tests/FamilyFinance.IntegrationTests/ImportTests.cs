using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FamilyFinance.Application.Contracts;
using FamilyFinance.Core.Enums;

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
        Assert.Equal(TransactionKind.Income, preview.Documents[0].Records.Single(x => x.OriginalDescription == "Salario").Kind);
        Assert.Equal(10.50m, preview.Summary.ExpenseTotal);
        Assert.Equal(1000.00m, preview.Summary.IncomeTotal);
        Assert.Equal(0m, preview.Summary.PendingTotal);
        Assert.True(preview.Summary.PendingReview >= 1);

        var categories = await client.GetFromJsonAsync<List<CategoryDto>>("/api/categories", JsonOptions);
        Assert.Contains(categories!, x => x.Name == "Alimentação");

        var confirm = await client.PostAsync($"/api/imports/{preview.Id}/confirm", null);
        Assert.Equal(HttpStatusCode.OK, confirm.StatusCode);

        var transactions = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions", JsonOptions);
        Assert.Equal(2, transactions!.Count);

        var reverse = await client.PostAsync($"/api/imports/{preview.Id}/reverse", null);
        Assert.Equal(HttpStatusCode.OK, reverse.StatusCode);
        transactions = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions", JsonOptions);
        Assert.Empty(transactions!);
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
