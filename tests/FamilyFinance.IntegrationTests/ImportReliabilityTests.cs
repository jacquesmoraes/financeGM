using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FamilyFinance.Application.Contracts;
using FamilyFinance.Core.Enums;

namespace FamilyFinance.IntegrationTests;

public sealed class ImportReliabilityTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public ImportReliabilityTests(ApiFactory factory)
    {
        _factory = factory;
    }

    public Task InitializeAsync() => _factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Multi_file_upload_keeps_destinations_independent()
    {
        var client = await AuthenticatedClientAsync();
        var account = await CreateAccountAsync(client, "BB", "Conta BB", AccountKind.Checking);
        var card = await CreateCardAsync(client, "BB", "Mastercard BB");

        using var content = new MultipartFormDataContent();
        AddCsv(content, "extrato.csv", "data;descricao;valor\n15/01/2026;Padaria;-10,50\n");
        AddCsv(content, "fatura.csv", "data;descricao;valor\n16/01/2026;Mercado;-20,00\n");
        content.Add(new StringContent(account.Id.ToString()), "accountId");

        var upload = await client.PostAsync("/api/imports", content);
        upload.EnsureSuccessStatusCode();
        var preview = (await upload.Content.ReadFromJsonAsync<ImportPreviewDto>(JsonOptions))!;
        Assert.Equal(2, preview.Documents.Count);
        Assert.All(preview.Documents, document => Assert.True(document.RequiresManualSelection));
        Assert.All(preview.Documents, document => Assert.Null(document.AccountId));
        Assert.All(preview.Documents, document => Assert.Null(document.CreditCardId));

        var statement = preview.Documents.Single(x => x.OriginalFileName == "extrato.csv");
        var invoice = preview.Documents.Single(x => x.OriginalFileName == "fatura.csv");
        preview = await SelectTargetAsync(client, preview.Id, statement.Id, account.Id, null, FinancialDocumentType.BankStatement);
        preview = await SelectTargetAsync(client, preview.Id, invoice.Id, null, card.Id, FinancialDocumentType.CreditCardInvoice);

        Assert.Equal(account.Id, preview.Documents.Single(x => x.Id == statement.Id).AccountId);
        Assert.Equal(card.Id, preview.Documents.Single(x => x.Id == invoice.Id).CreditCardId);
        Assert.False(preview.Documents.Single(x => x.Id == statement.Id).RequiresManualSelection);
        Assert.False(preview.Documents.Single(x => x.Id == invoice.Id).RequiresManualSelection);
    }

    [Fact]
    public async Task Invoice_cannot_be_silently_assigned_to_another_institution_card()
    {
        var client = await AuthenticatedClientAsync();
        var bradescoCard = await CreateCardAsync(client, "BRADESCO", "Amex Bradesco");
        var bbCard = await CreateCardAsync(client, "BB", "Mastercard BB");

        using var content = new MultipartFormDataContent();
        var ofx = """
            OFXHEADER:100
            <OFX>
            <CREDITCARDMSGSRSV1>
            <CCSTMTRS>
            <CURDEF>BRL
            <CCACCTFROM><ACCTID>999</CCACCTFROM>
            <BANKTRANLIST>
            <STMTTRN>
            <TRNTYPE>DEBIT
            <DTPOSTED>20260115
            <TRNAMT>-10.50
            <FITID>CARD1
            <MEMO>Compra
            </STMTTRN>
            </BANKTRANLIST>
            </CCSTMTRS>
            </CREDITCARDMSGSRSV1>
            </OFX>
            """;
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(ofx.Replace("<CURDEF>BRL", "<CURDEF>BRL\n<BANKID>237")));
        file.Headers.ContentType = new MediaTypeHeaderValue("application/x-ofx");
        content.Add(file, "files", "fatura-bradesco.ofx");

        var upload = await client.PostAsync("/api/imports", content);
        upload.EnsureSuccessStatusCode();
        var preview = (await upload.Content.ReadFromJsonAsync<ImportPreviewDto>(JsonOptions))!;
        var document = preview.Documents[0];

        var mismatch = await client.PostAsJsonAsync(
            $"/api/imports/{preview.Id}/documents/{document.Id}/target",
            new SelectImportTargetRequest(null, null, bbCard.Id, FinancialDocumentType.CreditCardInvoice),
            JsonOptions);
        Assert.Equal(HttpStatusCode.Conflict, mismatch.StatusCode);

        var accepted = await SelectTargetAsync(client, preview.Id, document.Id, null, bradescoCard.Id, FinancialDocumentType.CreditCardInvoice);
        Assert.Equal(bradescoCard.Id, accepted.Documents[0].CreditCardId);
    }

    [Fact]
    public async Task Investment_movements_require_investment_account()
    {
        var client = await AuthenticatedClientAsync();
        var checking = await CreateAccountAsync(client, "XP", "Conta XP", AccountKind.Checking);
        var investment = await CreateAccountAsync(client, "XP", "Investimentos XP", AccountKind.Investment);
        var csv = """
            Data;Hora;Descricao;Valor;Saldo
            23/09/26;07:00:53;Resgate;80,00;80,00
            """;

        using var content = new MultipartFormDataContent();
        AddCsv(content, "xp.csv", csv);
        var upload = await client.PostAsync("/api/imports", content);
        var preview = (await upload.Content.ReadFromJsonAsync<ImportPreviewDto>(JsonOptions))!;
        var document = preview.Documents[0];

        var mismatch = await client.PostAsJsonAsync(
            $"/api/imports/{preview.Id}/documents/{document.Id}/target",
            new SelectImportTargetRequest(null, checking.Id, null, FinancialDocumentType.InvestmentMovements),
            JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, mismatch.StatusCode);

        var accepted = await SelectTargetAsync(client, preview.Id, document.Id, investment.Id, null, FinancialDocumentType.InvestmentMovements);
        Assert.Equal(investment.Id, accepted.Documents[0].AccountId);
    }

    [Fact]
    public async Task Confirm_revalidates_duplicates_from_another_batch()
    {
        var client = await AuthenticatedClientAsync();
        var account = await CreateAccountAsync(client, "BB", "Conta BB", AccountKind.Checking);
        var first = await UploadCsvAsync(client, "data;descricao;valor\n15/01/2026;Padaria;-10,50\n", account.Id, "primeiro.csv");
        var second = await UploadCsvAsync(client, "data;descricao;valor\n15/01/2026;Padaria;-10,50\n\n", account.Id, "segundo.csv");

        (await client.PostAsync($"/api/imports/{first.Id}/confirm", null)).EnsureSuccessStatusCode();
        var confirmSecond = await client.PostAsync($"/api/imports/{second.Id}/confirm", null);
        Assert.Equal(HttpStatusCode.Conflict, confirmSecond.StatusCode);

        var preview = await client.GetFromJsonAsync<ImportPreviewDto>($"/api/imports/{second.Id}", JsonOptions);
        var record = Assert.Single(preview!.Documents[0].Records);
        Assert.Equal(ImportRecordStatus.DuplicateSuspect, record.Status);
        Assert.False(record.IncludeOnConfirm);
    }

    [Fact]
    public async Task Concurrent_confirms_of_overlapping_batches_persist_only_once()
    {
        var client = await AuthenticatedClientAsync();
        var account = await CreateAccountAsync(client, "BB", "Conta BB", AccountKind.Checking);
        var first = await UploadCsvAsync(client, "data;descricao;valor\n15/01/2026;Padaria;-10,50\n", account.Id, "lote-a.csv");
        var second = await UploadCsvAsync(client, "data;descricao;valor\n15/01/2026;Padaria;-10,50\n ", account.Id, "lote-b.csv");

        var results = await Task.WhenAll(
            client.PostAsync($"/api/imports/{first.Id}/confirm", null),
            client.PostAsync($"/api/imports/{second.Id}/confirm", null));

        Assert.Contains(results, response => response.StatusCode == HttpStatusCode.OK);
        Assert.Contains(results, response => response.StatusCode == HttpStatusCode.Conflict);

        var transactions = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions", JsonOptions);
        Assert.Single(transactions!);
    }

    [Fact]
    public async Task Concurrent_uploads_of_the_same_file_keep_a_single_preview()
    {
        var client = await AuthenticatedClientAsync();
        var account = await CreateAccountAsync(client, "BB", "Conta BB", AccountKind.Checking);
        const string csv = "data;descricao;valor\n15/01/2026;Padaria;-10,50\n";

        var results = await Task.WhenAll(
            UploadCsvRawAsync(client, csv, account.Id, "mesmo.csv"),
            UploadCsvRawAsync(client, csv, account.Id, "mesmo.csv"));

        Assert.Contains(results, response => response.StatusCode == HttpStatusCode.OK);
        Assert.Contains(results, response => response.StatusCode == HttpStatusCode.Conflict);

        var batches = await client.GetFromJsonAsync<List<ImportBatchSummaryDto>>("/api/imports", JsonOptions);
        var preview = Assert.Single(batches!, batch => batch.Status == ImportBatchStatus.Preview);
        Assert.Contains("mesmo.csv", preview.FileNames);
    }

    private async Task<HttpClient> AuthenticatedClientAsync()
    {
        var client = _factory.CreateClient(new() { HandleCookies = true });
        var response = await client.PostAsJsonAsync("/api/setup/bootstrap", new BootstrapRequest(
            "Ana", "ana@example.com", "Senha123", "Família"), JsonOptions);
        response.EnsureSuccessStatusCode();
        var session = await response.Content.ReadFromJsonAsync<AuthResponse>(JsonOptions);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session!.AccessToken);
        client.DefaultRequestHeaders.Add("X-Workspace-Id", session.Workspaces[0].Id.ToString());
        return client;
    }

    private static async Task<AccountDto> CreateAccountAsync(HttpClient client, string institutionCode, string name, AccountKind kind)
    {
        var institutions = await client.GetFromJsonAsync<List<InstitutionDto>>("/api/institutions", JsonOptions);
        var response = await client.PostAsJsonAsync("/api/accounts", new UpsertAccountRequest(
            institutions!.First(x => x.Code == institutionCode).Id,
            name,
            kind,
            AccountOwnership.Joint,
            null), JsonOptions);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<AccountDto>(JsonOptions))!;
    }

    private static async Task<CreditCardDto> CreateCardAsync(HttpClient client, string institutionCode, string name)
    {
        var institutions = await client.GetFromJsonAsync<List<InstitutionDto>>("/api/institutions", JsonOptions);
        var members = await client.GetFromJsonAsync<List<MemberDto>>("/api/members", JsonOptions);
        var response = await client.PostAsJsonAsync("/api/credit-cards", new UpsertCreditCardRequest(
            institutions!.First(x => x.Code == institutionCode).Id,
            members!.First().UserId,
            name,
            null,
            null,
            null,
            null), JsonOptions);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<CreditCardDto>(JsonOptions))!;
    }

    private static async Task<ImportPreviewDto> UploadCsvAsync(HttpClient client, string csv, Guid accountId, string fileName)
    {
        var response = await UploadCsvRawAsync(client, csv, accountId, fileName);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ImportPreviewDto>(JsonOptions))!;
    }

    private static async Task<HttpResponseMessage> UploadCsvRawAsync(HttpClient client, string csv, Guid accountId, string fileName)
    {
        var content = new MultipartFormDataContent();
        AddCsv(content, fileName, csv);
        content.Add(new StringContent(accountId.ToString()), "accountId");
        return await client.PostAsync("/api/imports", content);
    }

    private static async Task<ImportPreviewDto> SelectTargetAsync(
        HttpClient client,
        Guid batchId,
        Guid documentId,
        Guid? accountId,
        Guid? cardId,
        FinancialDocumentType documentType)
    {
        var response = await client.PostAsJsonAsync(
            $"/api/imports/{batchId}/documents/{documentId}/target",
            new SelectImportTargetRequest(null, accountId, cardId, documentType),
            JsonOptions);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ImportPreviewDto>(JsonOptions))!;
    }

    private static void AddCsv(MultipartFormDataContent content, string fileName, string csv)
    {
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(csv));
        file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        content.Add(file, "files", fileName);
    }
}
