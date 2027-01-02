using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FamilyFinance.Application.Contracts;
using FamilyFinance.Core.Enums;

namespace FamilyFinance.IntegrationTests;

public sealed class MonthlyCloseTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public MonthlyCloseTests(ApiFactory factory)
    {
        _factory = factory;
    }

    public Task InitializeAsync() => _factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Month_cannot_close_until_expected_documents_are_confirmed()
    {
        var client = await AuthenticatedClientAsync();
        var institutions = await client.GetFromJsonAsync<List<InstitutionDto>>("/api/institutions", JsonOptions);
        var members = await client.GetFromJsonAsync<List<MemberDto>>("/api/members", JsonOptions);
        var accountResponse = await client.PostAsJsonAsync("/api/accounts", new UpsertAccountRequest(
            institutions!.First(x => x.Code == "BB").Id,
            "Conta conjunta BB",
            AccountKind.Checking,
            AccountOwnership.Joint,
            null), JsonOptions);
        var account = await accountResponse.Content.ReadFromJsonAsync<AccountDto>(JsonOptions);
        var cardResponse = await client.PostAsJsonAsync("/api/credit-cards", new UpsertCreditCardRequest(
            institutions!.First(x => x.Code == "BRADESCO").Id,
            members![0].UserId,
            "Cartao teste",
            "1234",
            1000m,
            10,
            17), JsonOptions);
        cardResponse.EnsureSuccessStatusCode();
        var card = await cardResponse.Content.ReadFromJsonAsync<CreditCardDto>(JsonOptions);
        Assert.NotNull(institutions);
        Assert.NotNull(card);

        var empty = await client.GetFromJsonAsync<MonthlyCloseDto>("/api/monthly-close?competenceMonth=2026-01", JsonOptions);
        Assert.Equal(2, empty!.ExpectedDocuments.Count);
        Assert.False(empty.CanClose);
        Assert.Equal(0, empty.Quality.TransactionCount);

        var statement = await ImportAsync(client, "extrato.csv", """
            data;descricao;valor
            15/01/2026;Padaria;-10,50
            16/01/2026;Salario;1000,00
            """, accountId: account!.Id);
        var statementConfirm = await client.PostAsync($"/api/imports/{statement}/confirm", null);
        statementConfirm.EnsureSuccessStatusCode();

        var partial = await client.GetFromJsonAsync<MonthlyCloseDto>("/api/monthly-close?competenceMonth=2026-01", JsonOptions);
        Assert.True(partial!.Quality.TransactionCount > 0);
        Assert.False(partial.CanClose);
        Assert.Contains(partial.ExpectedDocuments, x => x.AccountId == account.Id && !x.Imported);
        Assert.Contains(partial.ExpectedDocuments, x => x.CreditCardId == card!.Id && !x.Imported);

        var blocked = await client.PostAsync("/api/monthly-close/2026-01/close", null);
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);

        var invoice = await ImportAsync(client, "fatura.csv", """
            data;descricao;valor
            05/01/2026;Mercado;-30,00
            """, creditCardId: card!.Id, documentType: FinancialDocumentType.CreditCardInvoice);
        var invoiceConfirm = await client.PostAsync($"/api/imports/{invoice}/confirm", null);
        invoiceConfirm.EnsureSuccessStatusCode();

        await ConfirmCategoriesAsync(client);

        var stillOpen = await client.GetFromJsonAsync<MonthlyCloseDto>("/api/monthly-close?competenceMonth=2026-01", JsonOptions);
        Assert.False(stillOpen!.CanClose);

        var confirmStatement = await client.PostAsJsonAsync("/api/monthly-close/2026-01/confirm-coverage", new ConfirmCoverageRequest(
            account.Id,
            null,
            FinancialDocumentType.BankStatement,
            CoverageConfirmationKind.PeriodConfirmed,
            "Extrato sintético conferido para janeiro."), JsonOptions);
        confirmStatement.EnsureSuccessStatusCode();
        var confirmInvoice = await client.PostAsJsonAsync("/api/monthly-close/2026-01/confirm-coverage", new ConfirmCoverageRequest(
            null,
            card.Id,
            FinancialDocumentType.CreditCardInvoice,
            CoverageConfirmationKind.InvoiceTotalException,
            "Fatura sintética sem total declarado, conferida manualmente."), JsonOptions);
        confirmInvoice.EnsureSuccessStatusCode();

        var ready = await client.GetFromJsonAsync<MonthlyCloseDto>("/api/monthly-close?competenceMonth=2026-01", JsonOptions);
        Assert.True(ready!.CanClose);
        Assert.Equal(100.0m, ready.Quality.CategorizedPercent);
        Assert.All(ready.ExpectedDocuments, x => Assert.True(x.Imported));

        var closed = await client.PostAsync("/api/monthly-close/2026-01/close", null);
        closed.EnsureSuccessStatusCode();
        var closedDto = await closed.Content.ReadFromJsonAsync<MonthlyCloseDto>(JsonOptions);
        Assert.Equal(MonthlyCloseStatus.Closed, closedDto!.Status);
        Assert.NotNull(closedDto.ClosedAt);
        Assert.False(string.IsNullOrWhiteSpace(closedDto.ClosedByDisplayName));
    }

    [Fact]
    public async Task Manual_coverage_confirmation_can_be_reverted_while_month_is_open()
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

        (await client.PostAsJsonAsync("/api/monthly-close/2026-01/confirm-coverage", new ConfirmCoverageRequest(
            account!.Id,
            null,
            FinancialDocumentType.BankStatement,
            CoverageConfirmationKind.NoMovement,
            "Janeiro sintético sem movimento."), JsonOptions)).EnsureSuccessStatusCode();

        var confirmed = await client.GetFromJsonAsync<MonthlyCloseDto>("/api/monthly-close?competenceMonth=2026-01", JsonOptions);
        var confirmedSource = Assert.Single(confirmed!.ExpectedDocuments, x => x.AccountId == account.Id);
        Assert.True(confirmedSource.Imported);
        Assert.True(confirmedSource.HasCoverageConfirmation);

        var reverted = await client.PostAsJsonAsync("/api/monthly-close/2026-01/revert-coverage", new RevertCoverageRequest(
            account.Id,
            null,
            FinancialDocumentType.BankStatement), JsonOptions);
        reverted.EnsureSuccessStatusCode();
        var after = await reverted.Content.ReadFromJsonAsync<MonthlyCloseDto>(JsonOptions);
        var pendingSource = Assert.Single(after!.ExpectedDocuments, x => x.AccountId == account.Id);
        Assert.False(pendingSource.Imported);
        Assert.False(pendingSource.HasCoverageConfirmation);
        Assert.False(after.CanClose);

        (await client.PostAsJsonAsync("/api/monthly-close/2026-01/confirm-coverage", new ConfirmCoverageRequest(
            account.Id,
            null,
            FinancialDocumentType.BankStatement,
            CoverageConfirmationKind.NoMovement,
            "Janeiro sintético sem movimento."), JsonOptions)).EnsureSuccessStatusCode();
        (await client.PostAsync("/api/monthly-close/2026-01/close", null)).EnsureSuccessStatusCode();

        var blocked = await client.PostAsJsonAsync("/api/monthly-close/2026-01/revert-coverage", new RevertCoverageRequest(
            account.Id,
            null,
            FinancialDocumentType.BankStatement), JsonOptions);
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
    }

    [Fact]
    public async Task Declared_period_and_complementary_documents_cover_the_month()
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

        var first = await ImportAsync(client, "primeira.csv", """
            data;descricao;valor
            01/01/2026;Saldo Anterior;100,00
            10/01/2026;Padaria;-10,50
            15/01/2026;Saldo Final;89,50
            """, accountId: account!.Id);
        (await client.PostAsync($"/api/imports/{first}/confirm", null)).EnsureSuccessStatusCode();

        var half = await client.GetFromJsonAsync<MonthlyCloseDto>("/api/monthly-close?competenceMonth=2026-01", JsonOptions);
        Assert.Contains(half!.ExpectedDocuments, x => x.AccountId == account.Id && !x.Imported);

        var second = await ImportAsync(client, "segunda.csv", """
            data;descricao;valor
            16/01/2026;Saldo Anterior;89,50
            20/01/2026;Salario;1000,00
            31/01/2026;Saldo Final;1089,50
            """, accountId: account.Id);
        (await client.PostAsync($"/api/imports/{second}/confirm", null)).EnsureSuccessStatusCode();

        var covered = await client.GetFromJsonAsync<MonthlyCloseDto>("/api/monthly-close?competenceMonth=2026-01", JsonOptions);
        Assert.Contains(covered!.ExpectedDocuments, x => x.AccountId == account.Id && x.Imported);
    }

    [Fact]
    public async Task Close_quality_ignores_cancelled_imports_and_informational_invoice_notes()
    {
        var client = await AuthenticatedClientAsync();
        var institutions = await client.GetFromJsonAsync<List<InstitutionDto>>("/api/institutions", JsonOptions);
        var members = await client.GetFromJsonAsync<List<MemberDto>>("/api/members", JsonOptions);
        var accountResponse = await client.PostAsJsonAsync("/api/accounts", new UpsertAccountRequest(
            institutions!.First(x => x.Code == "BB").Id,
            "Conta conjunta BB",
            AccountKind.Checking,
            AccountOwnership.Joint,
            null), JsonOptions);
        var account = await accountResponse.Content.ReadFromJsonAsync<AccountDto>(JsonOptions);
        var cardResponse = await client.PostAsJsonAsync("/api/credit-cards", new UpsertCreditCardRequest(
            institutions!.First(x => x.Code == "BB").Id,
            members![0].UserId,
            "Cartao BB sintetico",
            null,
            null,
            null,
            null), JsonOptions);
        cardResponse.EnsureSuccessStatusCode();
        var card = await cardResponse.Content.ReadFromJsonAsync<CreditCardDto>(JsonOptions);

        var cancelled = await ImportAsync(client, "cancelada.csv", """
            data;descricao;valor
            10/01/2026;Padaria;-10,50
            """, accountId: account!.Id);
        (await client.PostAsync($"/api/imports/{cancelled}/cancel", null)).EnsureSuccessStatusCode();

        using var content = new MultipartFormDataContent();
        var ofx = """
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
            <TRNTYPE>PAYMENT
            <DTPOSTED>20260107
            <TRNAMT>-20.00
            <FITID>USD1
            <MEMO>LOJA EXTERIOR
            <CURRENCY><CURRATE>5.3207</CURRATE><CURSYM>USD</CURSYM></CURRENCY>
            </STMTTRN>
            </BANKTRANLIST>
            <LEDGERBAL>
            <BALAMT>-106.41
            <DTASOF>20260110
            </LEDGERBAL>
            </CCSTMTRS>
            </CCSTMTTRNRS>
            </CREDITCARDMSGSRSV1>
            </OFX>
            """;
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(ofx));
        file.Headers.ContentType = new MediaTypeHeaderValue("application/x-ofx");
        content.Add(file, "files", "fatura-bb.ofx");
        content.Add(new StringContent(card!.Id.ToString()), "creditCardId");
        content.Add(new StringContent(nameof(FinancialDocumentType.CreditCardInvoice)), "documentType");
        var upload = await client.PostAsync("/api/imports", content);
        upload.EnsureSuccessStatusCode();
        var preview = await upload.Content.ReadFromJsonAsync<ImportPreviewDto>(JsonOptions);
        (await client.PostAsync($"/api/imports/{preview!.Id}/confirm", null)).EnsureSuccessStatusCode();
        await ConfirmCategoriesAsync(client);

        var close = await client.GetFromJsonAsync<MonthlyCloseDto>("/api/monthly-close?competenceMonth=2026-01", JsonOptions);
        Assert.Equal(0, close!.Quality.DivergenceCount);
        Assert.Equal(100.0m, close.Quality.CategorizedPercent);
    }

    [Fact]
    public async Task Deactivated_card_remains_an_expected_source_of_the_closed_month()
    {
        var client = await AuthenticatedClientAsync();
        var institutions = await client.GetFromJsonAsync<List<InstitutionDto>>("/api/institutions", JsonOptions);
        var members = await client.GetFromJsonAsync<List<MemberDto>>("/api/members", JsonOptions);
        var accountResponse = await client.PostAsJsonAsync("/api/accounts", new UpsertAccountRequest(
            institutions!.First(x => x.Code == "BB").Id,
            "Conta conjunta BB",
            AccountKind.Checking,
            AccountOwnership.Joint,
            null), JsonOptions);
        var account = await accountResponse.Content.ReadFromJsonAsync<AccountDto>(JsonOptions);
        var cardResponse = await client.PostAsJsonAsync("/api/credit-cards", new UpsertCreditCardRequest(
            institutions!.First(x => x.Code == "BRADESCO").Id,
            members![0].UserId,
            "Cartao teste",
            "1234",
            1000m,
            10,
            17), JsonOptions);
        var card = await cardResponse.Content.ReadFromJsonAsync<CreditCardDto>(JsonOptions);

        var statement = await ImportAsync(client, "extrato.csv", """
            data;descricao;valor
            01/01/2026;Saldo Anterior;100,00
            15/01/2026;Padaria;-10,50
            31/01/2026;Saldo Final;89,50
            """, accountId: account!.Id);
        (await client.PostAsync($"/api/imports/{statement}/confirm", null)).EnsureSuccessStatusCode();
        var invoice = await ImportAsync(client, "fatura.csv", """
            data;descricao;valor
            05/01/2026;Mercado;-30,00
            """, creditCardId: card!.Id, documentType: FinancialDocumentType.CreditCardInvoice);
        (await client.PostAsync($"/api/imports/{invoice}/confirm", null)).EnsureSuccessStatusCode();
        await ConfirmCategoriesAsync(client);
        (await client.PostAsJsonAsync("/api/monthly-close/2026-01/confirm-coverage", new ConfirmCoverageRequest(
            null,
            card.Id,
            FinancialDocumentType.CreditCardInvoice,
            CoverageConfirmationKind.InvoiceTotalException,
            "Fatura sintética conferida."), JsonOptions)).EnsureSuccessStatusCode();
        (await client.PostAsync("/api/monthly-close/2026-01/close", null)).EnsureSuccessStatusCode();

        var deactivate = await client.PutAsJsonAsync($"/api/credit-cards/{card.Id}", new UpsertCreditCardRequest(
            card.InstitutionId,
            card.HolderUserId,
            card.Name,
            card.LastFourDigits,
            card.CreditLimit,
            card.ClosingDay,
            card.DueDay,
            false), JsonOptions);
        deactivate.EnsureSuccessStatusCode();

        var closed = await client.GetFromJsonAsync<MonthlyCloseDto>("/api/monthly-close?competenceMonth=2026-01", JsonOptions);
        Assert.Contains(closed!.ExpectedDocuments, x => x.CreditCardId == card.Id);
        var later = await client.GetFromJsonAsync<MonthlyCloseDto>("/api/monthly-close?competenceMonth=2027-01", JsonOptions);
        Assert.DoesNotContain(later!.ExpectedDocuments, x => x.CreditCardId == card.Id);
    }

    private static async Task ConfirmCategoriesAsync(HttpClient client)
    {
        var pending = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions?pendingOnly=true", JsonOptions);
        var categories = await client.GetFromJsonAsync<List<CategoryDto>>("/api/categories", JsonOptions);
        var categoryId = categories!.First(x => x.ParentId is not null).Id;
        foreach (var item in pending ?? [])
        {
            var assigned = await client.PostAsJsonAsync($"/api/transactions/{item.Id}/category", new AssignCategoryRequest(categoryId, false), JsonOptions);
            assigned.EnsureSuccessStatusCode();
        }
    }

    private static async Task<Guid> ImportAsync(
        HttpClient client,
        string fileName,
        string csv,
        Guid? accountId = null,
        Guid? creditCardId = null,
        FinancialDocumentType? documentType = null)
    {
        using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(csv));
        file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        content.Add(file, "files", fileName);
        if (accountId is Guid account)
        {
            content.Add(new StringContent(account.ToString()), "accountId");
        }

        if (creditCardId is Guid card)
        {
            content.Add(new StringContent(card.ToString()), "creditCardId");
        }

        if (documentType is FinancialDocumentType type)
        {
            content.Add(new StringContent(type.ToString()), "documentType");
        }

        var upload = await client.PostAsync("/api/imports", content);
        upload.EnsureSuccessStatusCode();
        var preview = await upload.Content.ReadFromJsonAsync<ImportPreviewDto>(JsonOptions);
        return preview!.Id;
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
