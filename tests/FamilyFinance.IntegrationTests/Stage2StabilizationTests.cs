using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ClosedXML.Excel;
using FamilyFinance.Application.Contracts;
using FamilyFinance.Core.Enums;

namespace FamilyFinance.IntegrationTests;

public sealed class Stage2StabilizationTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public Stage2StabilizationTests(ApiFactory factory)
    {
        _factory = factory;
    }

    public Task InitializeAsync() => _factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Closed_month_keeps_the_frozen_sources_after_a_new_card()
    {
        var client = await AuthenticatedClientAsync();
        var account = await CreateCheckingAsync(client);
        var card = await CreateCardAsync(client, "Cartao janeiro");
        await CoverAndCloseJanuaryAsync(client, account.Id, card.Id);

        var extra = await CreateCardAsync(client, "Cartao marco", validFromMonth: "2026-03");
        var closed = await client.GetFromJsonAsync<MonthlyCloseDto>("/api/monthly-close?competenceMonth=2026-01", JsonOptions);
        Assert.Equal(2, closed!.ExpectedDocuments.Count);
        Assert.DoesNotContain(closed.ExpectedDocuments, x => x.CreditCardId == extra.Id);
        Assert.True(closed.ExpectedDocuments.All(x => x.Imported));
    }

    [Fact]
    public async Task Informed_validity_keeps_a_later_card_out_of_an_open_earlier_month()
    {
        var client = await AuthenticatedClientAsync();
        await CreateCheckingAsync(client);
        await CreateCardAsync(client, "Cartao marco", validFromMonth: "2026-03");
        var january = await client.GetFromJsonAsync<MonthlyCloseDto>("/api/monthly-close?competenceMonth=2026-01", JsonOptions);
        Assert.DoesNotContain(january!.ExpectedDocuments, x => x.TargetName == "Cartao marco");
        var march = await client.GetFromJsonAsync<MonthlyCloseDto>("/api/monthly-close?competenceMonth=2026-03", JsonOptions);
        Assert.Contains(march!.ExpectedDocuments, x => x.TargetName == "Cartao marco");
    }

    [Fact]
    public async Task Omitting_a_unique_debit_blocks_confirm_and_keeps_the_preview()
    {
        var client = await AuthenticatedClientAsync();
        var account = await CreateCheckingAsync(client);
        var preview = await UploadCsvAsync(client, account.Id, """
            data;descricao;valor
            01/01/2026;Saldo Anterior;1000,00
            10/01/2026;Padaria;-100,00
            11/01/2026;Mercado;-200,00
            31/01/2026;Saldo Final;700,00
            """, "omissao.csv");
        var omitted = preview.Documents[0].Records.Single(x => x.OriginalDescription.Contains("Mercado"));
        (await client.PatchAsJsonAsync(
            $"/api/imports/{preview.Id}/records/{omitted.Id}",
            new UpdateImportRecordRequest(false, false, "Linha conferida e deixada de fora."),
            JsonOptions)).EnsureSuccessStatusCode();

        var confirm = await client.PostAsync($"/api/imports/{preview.Id}/confirm", null);
        Assert.Equal(HttpStatusCode.Conflict, confirm.StatusCode);
        var stillPreview = await client.GetFromJsonAsync<ImportPreviewDto>($"/api/imports/{preview.Id}", JsonOptions);
        Assert.Equal(ImportBatchStatus.Preview, stillPreview!.Status);
        Assert.Empty((await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions", JsonOptions))!);
    }

    [Fact]
    public async Task Simultaneous_omit_of_equal_in_and_out_still_blocks_confirm()
    {
        var client = await AuthenticatedClientAsync();
        var account = await CreateCheckingAsync(client);
        var preview = await UploadCsvAsync(client, account.Id, """
            data;descricao;valor
            01/01/2026;Saldo Anterior;100,00
            10/01/2026;Pix recebido;50,00
            11/01/2026;Pix enviado;-50,00
            31/01/2026;Saldo Final;100,00
            """, "compensado.csv");
        foreach (var record in preview.Documents[0].Records)
        {
            (await client.PatchAsJsonAsync(
                $"/api/imports/{preview.Id}/records/{record.Id}",
                new UpdateImportRecordRequest(false, false, "Omissao simultanea de entrada e saida."),
                JsonOptions)).EnsureSuccessStatusCode();
        }

        var confirm = await client.PostAsync($"/api/imports/{preview.Id}/confirm", null);
        Assert.Equal(HttpStatusCode.Conflict, confirm.StatusCode);
    }

    [Fact]
    public async Task Duplicate_already_imported_can_be_omitted_when_the_balance_still_matches()
    {
        var client = await AuthenticatedClientAsync();
        var account = await CreateCheckingAsync(client);
        var first = await UploadCsvAsync(client, account.Id, """
            data;descricao;valor
            01/01/2026;Saldo Anterior;1000,00
            10/01/2026;Padaria;-100,00
            31/01/2026;Saldo Final;900,00
            """, "primeiro.csv");
        (await client.PostAsync($"/api/imports/{first.Id}/confirm", null)).EnsureSuccessStatusCode();

        var second = await UploadCsvAsync(client, account.Id, """
            data;descricao;valor
            01/01/2026;Saldo Anterior;1000,00
            10/01/2026;Padaria;-100,00
            11/01/2026;Mercado;-200,00
            31/01/2026;Saldo Final;700,00
            """, "segundo.csv");
        var duplicate = second.Documents[0].Records.Single(x => x.OriginalDescription.Contains("Padaria"));
        (await client.PatchAsJsonAsync(
            $"/api/imports/{second.Id}/records/{duplicate.Id}",
            new UpdateImportRecordRequest(false, false, "Lancamento ja importado no extrato anterior."),
            JsonOptions)).EnsureSuccessStatusCode();
        (await client.PostAsync($"/api/imports/{second.Id}/confirm", null)).EnsureSuccessStatusCode();

        var transactions = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions", JsonOptions);
        Assert.Equal(2, transactions!.Count);
    }

    [Fact]
    public async Task Accepted_legitimate_duplicates_do_not_block_the_close()
    {
        var client = await AuthenticatedClientAsync();
        var account = await CreateCheckingAsync(client);
        var preview = await UploadCsvAsync(client, account.Id, """
            data;descricao;valor
            01/01/2026;Saldo Anterior;100,00
            10/01/2026;Padaria;-10,00
            10/01/2026;Padaria;-10,00
            31/01/2026;Saldo Final;80,00
            """, "iguais.csv");
        foreach (var record in preview.Documents[0].Records.Where(x => x.Status == ImportRecordStatus.DuplicateSuspect))
        {
            (await client.PatchAsJsonAsync(
                $"/api/imports/{preview.Id}/records/{record.Id}",
                new UpdateImportRecordRequest(true),
                JsonOptions)).EnsureSuccessStatusCode();
        }

        (await client.PostAsync($"/api/imports/{preview.Id}/confirm", null)).EnsureSuccessStatusCode();
        await ConfirmCategoriesAsync(client);
        (await client.PostAsJsonAsync("/api/monthly-close/2026-01/confirm-coverage", new ConfirmCoverageRequest(
            account.Id,
            null,
            FinancialDocumentType.BankStatement,
            CoverageConfirmationKind.PeriodConfirmed,
            "Extrato com duas compras iguais conferido."), JsonOptions)).EnsureSuccessStatusCode();

        var close = await client.GetFromJsonAsync<MonthlyCloseDto>("/api/monthly-close?competenceMonth=2026-01", JsonOptions);
        Assert.Equal(0, close!.Quality.DivergenceCount);
        Assert.Equal(0, close.Quality.PendingDuplicateCount);
        Assert.Equal(2, close.Quality.TransactionCount);
        Assert.True(close.CanClose);
    }

    [Fact]
    public async Task Reverse_requires_reopening_closed_counterpart_months()
    {
        var client = await AuthenticatedClientAsync();
        var origin = await CreateCheckingAsync(client);
        var destination = await CreateCheckingAsync(client, "Conta destino BB");
        var january = await UploadCsvAsync(client, origin.Id, """
            data;descricao;valor
            01/01/2026;Saldo Anterior;1000,00
            31/01/2026;TED ENVIADA;-300,00
            31/01/2026;Saldo Final;700,00
            """, "janeiro.csv");
        (await client.PostAsync($"/api/imports/{january.Id}/confirm", null)).EnsureSuccessStatusCode();
        var february = await UploadCsvAsync(client, destination.Id, """
            data;descricao;valor
            01/02/2026;Saldo Anterior;0,00
            01/02/2026;TED RECEBIDA;300,00
            28/02/2026;Saldo Final;300,00
            """, "fevereiro.csv");
        (await client.PostAsync($"/api/imports/{february.Id}/confirm", null)).EnsureSuccessStatusCode();
        await ConfirmCategoriesAsync(client);

        var suggestions = await (await client.PostAsync("/api/reconciliations/suggest", null))
            .Content.ReadFromJsonAsync<List<ReconciliationDto>>(JsonOptions);
        var pair = Assert.Single(suggestions!, x => x.Kind == ReconciliationKind.InternalTransfer);
        (await client.PostAsync($"/api/reconciliations/{pair.Id}/confirm", null)).EnsureSuccessStatusCode();

        await ConfirmCoverageAsync(client, origin.Id, "2026-01");
        await ConfirmCoverageAsync(client, destination.Id, "2026-01");
        await ConfirmCoverageAsync(client, origin.Id, "2026-02");
        await ConfirmCoverageAsync(client, destination.Id, "2026-02");
        (await client.PostAsync("/api/monthly-close/2026-01/close", null)).EnsureSuccessStatusCode();
        (await client.PostAsync("/api/monthly-close/2026-02/close", null)).EnsureSuccessStatusCode();

        var blocked = await client.PostAsync($"/api/imports/{january.Id}/reverse", null);
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        var februaryClosed = await client.GetFromJsonAsync<MonthlyCloseDto>("/api/monthly-close?competenceMonth=2026-02", JsonOptions);
        Assert.Equal(MonthlyCloseStatus.Closed, februaryClosed!.Status);

        (await client.PostAsync("/api/monthly-close/2026-01/reopen", null)).EnsureSuccessStatusCode();
        (await client.PostAsync("/api/monthly-close/2026-02/reopen", null)).EnsureSuccessStatusCode();
        (await client.PostAsync($"/api/imports/{january.Id}/reverse", null)).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task Incomplete_investment_position_does_not_cover_the_month_or_complete_net_worth()
    {
        var client = await AuthenticatedClientAsync();
        var institutions = await client.GetFromJsonAsync<List<InstitutionDto>>("/api/institutions", JsonOptions);
        var accountResponse = await client.PostAsJsonAsync("/api/accounts", new UpsertAccountRequest(
            institutions!.First(x => x.Code == "XP").Id,
            "Investimentos XP",
            AccountKind.Investment,
            AccountOwnership.Joint,
            null), JsonOptions);
        accountResponse.EnsureSuccessStatusCode();
        var account = await accountResponse.Content.ReadFromJsonAsync<AccountDto>(JsonOptions);
        await ImportIncompletePositionAsync(client, account!.Id);

        var close = await client.GetFromJsonAsync<MonthlyCloseDto>("/api/monthly-close?competenceMonth=2026-01", JsonOptions);
        Assert.Contains(close!.ExpectedDocuments, x => x.DocumentType == FinancialDocumentType.InvestmentPosition && !x.Imported);
        Assert.False(close.CanClose);

        var netWorth = await client.GetFromJsonAsync<NetWorthOverviewDto>("/api/net-worth?asOf=2026-01-31", JsonOptions);
        Assert.True(netWorth!.IndicatorsPartial);
        Assert.Contains(netWorth.Notes, x => x.Contains("incompleta", StringComparison.OrdinalIgnoreCase));
    }

    private static async Task CoverAndCloseJanuaryAsync(HttpClient client, Guid accountId, Guid cardId)
    {
        var statement = await UploadCsvAsync(client, accountId, """
            data;descricao;valor
            01/01/2026;Saldo Anterior;100,00
            15/01/2026;Padaria;-10,50
            31/01/2026;Saldo Final;89,50
            """, "extrato.csv");
        (await client.PostAsync($"/api/imports/{statement.Id}/confirm", null)).EnsureSuccessStatusCode();
        var invoice = await UploadInvoiceAsync(client, cardId);
        (await client.PostAsync($"/api/imports/{invoice.Id}/confirm", null)).EnsureSuccessStatusCode();
        await ConfirmCategoriesAsync(client);
        (await client.PostAsJsonAsync("/api/monthly-close/2026-01/confirm-coverage", new ConfirmCoverageRequest(
            null,
            cardId,
            FinancialDocumentType.CreditCardInvoice,
            CoverageConfirmationKind.InvoiceTotalException,
            "Fatura sintetica conferida."), JsonOptions)).EnsureSuccessStatusCode();
        (await client.PostAsync("/api/monthly-close/2026-01/close", null)).EnsureSuccessStatusCode();
    }

    private static async Task ConfirmCoverageAsync(HttpClient client, Guid accountId, string month)
    {
        (await client.PostAsJsonAsync($"/api/monthly-close/{month}/confirm-coverage", new ConfirmCoverageRequest(
            accountId,
            null,
            FinancialDocumentType.BankStatement,
            CoverageConfirmationKind.PeriodConfirmed,
            "Extrato sintetico conferido."), JsonOptions)).EnsureSuccessStatusCode();
    }

    private static async Task ConfirmCategoriesAsync(HttpClient client)
    {
        var pending = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions?pendingOnly=true", JsonOptions);
        var categories = await client.GetFromJsonAsync<List<CategoryDto>>("/api/categories", JsonOptions);
        var categoryId = categories!.First(x => x.ParentId is not null).Id;
        foreach (var item in pending ?? [])
        {
            (await client.PostAsJsonAsync($"/api/transactions/{item.Id}/category", new AssignCategoryRequest(categoryId, false), JsonOptions))
                .EnsureSuccessStatusCode();
        }
    }

    private static async Task<AccountDto> CreateCheckingAsync(HttpClient client, string name = "Conta conjunta BB")
    {
        var institutions = await client.GetFromJsonAsync<List<InstitutionDto>>("/api/institutions", JsonOptions);
        var response = await client.PostAsJsonAsync("/api/accounts", new UpsertAccountRequest(
            institutions!.First(x => x.Code == "BB").Id,
            name,
            AccountKind.Checking,
            AccountOwnership.Joint,
            null), JsonOptions);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<AccountDto>(JsonOptions))!;
    }

    private static async Task<CreditCardDto> CreateCardAsync(HttpClient client, string name, string? validFromMonth = null)
    {
        var institutions = await client.GetFromJsonAsync<List<InstitutionDto>>("/api/institutions", JsonOptions);
        var members = await client.GetFromJsonAsync<List<MemberDto>>("/api/members", JsonOptions);
        var response = await client.PostAsJsonAsync("/api/credit-cards", new UpsertCreditCardRequest(
            institutions!.First(x => x.Code == "BRADESCO").Id,
            members![0].UserId,
            name,
            "1234",
            1000m,
            10,
            17,
            true,
            validFromMonth), JsonOptions);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<CreditCardDto>(JsonOptions))!;
    }

    private static async Task<ImportPreviewDto> UploadCsvAsync(HttpClient client, Guid accountId, string csv, string fileName)
    {
        using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(csv));
        file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        content.Add(file, "files", fileName);
        content.Add(new StringContent(accountId.ToString()), "accountId");
        var upload = await client.PostAsync("/api/imports", content);
        upload.EnsureSuccessStatusCode();
        return (await upload.Content.ReadFromJsonAsync<ImportPreviewDto>(JsonOptions))!;
    }

    private static async Task<ImportPreviewDto> UploadInvoiceAsync(HttpClient client, Guid cardId)
    {
        using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes("""
            data;descricao;valor
            05/01/2026;Mercado;-30,00
            """));
        file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        content.Add(file, "files", "fatura.csv");
        content.Add(new StringContent(cardId.ToString()), "creditCardId");
        content.Add(new StringContent(FinancialDocumentType.CreditCardInvoice.ToString()), "documentType");
        var upload = await client.PostAsync("/api/imports", content);
        upload.EnsureSuccessStatusCode();
        return (await upload.Content.ReadFromJsonAsync<ImportPreviewDto>(JsonOptions))!;
    }

    private static async Task ImportIncompletePositionAsync(HttpClient client, Guid accountId)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet("Sua carteira");
        sheet.Range("F1:G1").Merge();
        sheet.Cell(1, 6).Value = "Conta: 000 | 15/01/2026, 10:00";
        sheet.Cell(3, 1).Value = "posicao-incompleta.xlsx";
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
        sheet.Cell(9, 6).Value = "90,00";
        sheet.Cell(9, 7).Value = "95,00";
        sheet.Range("A12:F12").Merge();
        sheet.Cell(12, 1).Value = "Ações";
        sheet.Cell(14, 1).Value = "5% | Renda Variável Brasil";
        sheet.Cell(14, 2).Value = "Saldo";
        sheet.Cell(14, 3).Value = "% Alocação";
        sheet.Cell(14, 7).Value = "Qtd. total";
        sheet.Cell(15, 1).Value = "ABCD3";
        sheet.Cell(15, 2).Value = "50,00";
        sheet.Cell(15, 7).Value = "5";
        sheet.Range("A18:F18").Merge();
        sheet.Cell(18, 1).Value = "Tesouro Direto";

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(stream.ToArray());
        file.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
        content.Add(file, "files", "posicao-incompleta.xlsx");
        content.Add(new StringContent(accountId.ToString()), "accountId");
        content.Add(new StringContent(FinancialDocumentType.InvestmentPosition.ToString()), "documentType");
        var upload = await client.PostAsync("/api/imports", content);
        upload.EnsureSuccessStatusCode();
        var preview = await upload.Content.ReadFromJsonAsync<ImportPreviewDto>(JsonOptions);
        (await client.PostAsync($"/api/imports/{preview!.Id}/confirm", null)).EnsureSuccessStatusCode();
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
