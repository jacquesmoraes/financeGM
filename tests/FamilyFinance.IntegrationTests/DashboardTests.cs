using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FamilyFinance.Application.Contracts;
using FamilyFinance.Core.Enums;

namespace FamilyFinance.IntegrationTests;

public sealed class DashboardTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public DashboardTests(ApiFactory factory)
    {
        _factory = factory;
    }

    public Task InitializeAsync() => _factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Dashboard_and_expenses_use_confirmed_movements_only()
    {
        var client = await AuthenticatedClientAsync();
        var empty = await client.GetFromJsonAsync<DashboardDto>("/api/dashboard?year=2026&month=1", JsonOptions);
        Assert.NotNull(empty);
        Assert.False(empty!.HasTransactions);
        Assert.Equal(0m, empty.Income);
        Assert.Equal(0m, empty.Expenses);
        Assert.Null(empty.AvailableBalance);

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
        var preview = await upload.Content.ReadFromJsonAsync<ImportPreviewDto>(JsonOptions);
        var confirm = await client.PostAsync($"/api/imports/{preview!.Id}/confirm", null);
        confirm.EnsureSuccessStatusCode();

        var dashboard = await client.GetFromJsonAsync<DashboardDto>("/api/dashboard?year=2026&month=1", JsonOptions);
        Assert.True(dashboard!.HasTransactions);
        Assert.Equal("Competence", dashboard.View);
        Assert.Equal("CompetenceMonth", dashboard.DateBasis);
        Assert.Equal(1000.00m, dashboard.Income);
        Assert.Equal(10.50m, dashboard.Expenses);
        Assert.Equal(989.50m, dashboard.Result);
        Assert.Equal(989.50m, dashboard.CashMovement);
        Assert.Equal(2, dashboard.TransactionCount);
        Assert.False(dashboard.Previous.PreviousHasCoverage);
        Assert.False(dashboard.Previous.IsComparable);
        Assert.Null(dashboard.Previous.ExpenseChangePercent);
        Assert.Contains(dashboard.Monthly, x => x.Year == 2026 && x.Month == 1 && x.Income == 1000.00m && x.Expenses == 10.50m);

        var expenses = await client.GetFromJsonAsync<ExpensesAnalysisDto>("/api/expenses?competenceMonth=2026-01", JsonOptions);
        Assert.Equal(10.50m, expenses!.Total);
        Assert.Equal(dashboard.Expenses, expenses.Total);
        Assert.False(expenses.PreviousHasCoverage);
        Assert.Null(expenses.ChangePercent);
        Assert.Single(expenses.Items);

        var filtered = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions?cashFlow=Income&from=2026-01-01&to=2026-01-31", JsonOptions);
        Assert.Single(filtered!);
        Assert.Equal(TransactionKind.Income, filtered![0].Kind);

        var reverse = await client.PostAsync($"/api/imports/{preview.Id}/reverse", null);
        reverse.EnsureSuccessStatusCode();
        dashboard = await client.GetFromJsonAsync<DashboardDto>("/api/dashboard?year=2026&month=1", JsonOptions);
        Assert.False(dashboard!.HasTransactions);
        Assert.Equal(0m, dashboard.Income);
        Assert.Equal(0m, dashboard.Expenses);
    }

    [Fact]
    public async Task Competence_chart_and_kpis_keep_installment_purchase_date()
    {
        var client = await AuthenticatedClientAsync();
        var card = await CreateCardAsync(client, null, null);
        await ImportAmexInvoiceAsync(client, card.Id);

        var december = await client.GetFromJsonAsync<DashboardDto>("/api/dashboard?year=2026&month=12", JsonOptions);
        var julyCompetence = await client.GetFromJsonAsync<DashboardDto>("/api/dashboard?year=2026&month=7", JsonOptions);
        var julyCash = await client.GetFromJsonAsync<DashboardDto>("/api/dashboard?year=2026&month=7&view=Cash", JsonOptions);
        var expenses = await client.GetFromJsonAsync<ExpensesAnalysisDto>("/api/expenses?competenceMonth=2026-12", JsonOptions);

        Assert.Equal(50.00m, december!.Expenses);
        Assert.Equal(50.00m, december.CardExpenses);
        Assert.Contains(december.Monthly, x => x.Year == 2026 && x.Month == 12 && x.Expenses == 50.00m);
        Assert.DoesNotContain(december.Monthly, x => x.Year == 2026 && x.Month == 7 && x.Expenses == 30.00m);
        Assert.Equal(0m, julyCompetence!.Expenses);
        Assert.Equal(30.00m, julyCash!.Expenses);
        Assert.Equal("Cash", julyCash.View);
        Assert.Equal(50.00m, expenses!.Total);
        Assert.Contains(expenses.Items, x => x.TransactionDate == new DateOnly(2026, 7, 18) && x.CompetenceMonth == "2026-12");
    }

    [Fact]
    public async Task Date_range_does_not_expand_card_competence_to_the_whole_month()
    {
        var client = await AuthenticatedClientAsync();
        var card = await CreateCardAsync(client, 10, 17);
        await ImportCardCsvAsync(client, card.Id, """
            data;descricao;valor
            05/01/2026;LOJA JANEIRO;-10,00
            15/01/2026;LOJA FEVEREIRO;-20,00
            """);

        var januaryCompetence = await client.GetFromJsonAsync<DashboardDto>("/api/dashboard?year=2026&month=1", JsonOptions);
        var februaryCompetence = await client.GetFromJsonAsync<DashboardDto>("/api/dashboard?year=2026&month=2", JsonOptions);
        var partialRange = await client.GetFromJsonAsync<DashboardDto>("/api/dashboard?from=2026-01-01&to=2026-01-10", JsonOptions);
        var laterRange = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions?from=2026-01-11&to=2026-01-20", JsonOptions);

        Assert.Equal(10.00m, januaryCompetence!.Expenses);
        Assert.Equal(20.00m, februaryCompetence!.Expenses);
        Assert.Equal("TransactionDate", partialRange!.DateBasis);
        Assert.Equal(10.00m, partialRange.Expenses);
        Assert.False(partialRange.InvoiceTotalApplies);
        Assert.Single(laterRange!);
        Assert.Equal("LOJA FEVEREIRO", laterRange![0].OriginalDescription);
        Assert.Equal("2026-02", laterRange[0].CompetenceMonth);
    }

    [Fact]
    public async Task Historical_balance_does_not_use_a_later_statement()
    {
        var client = await AuthenticatedClientAsync();
        var account = await CreateAccountAsync(client);
        await ImportOfxAsync(client, account.Id, "extrato-janeiro.ofx", BankOfx("20260131", "20260131", "20260131", "89.50", "80.00", "JAN1"));
        await ImportOfxAsync(client, account.Id, "extrato-marco.ofx", BankOfx("20260331", "20260331", "20260331", "200.00", "190.00", "MAR1"));

        var january = await client.GetFromJsonAsync<DashboardDto>("/api/dashboard?year=2026&month=1", JsonOptions);
        var march = await client.GetFromJsonAsync<DashboardDto>("/api/dashboard?year=2026&month=3", JsonOptions);

        Assert.Equal(89.50m, january!.DeclaredClosingBalance);
        Assert.Equal(80.00m, january.BankAvailableBalance);
        Assert.Equal(new DateOnly(2026, 1, 31), january.BalanceReferenceDate);
        Assert.Equal("Historical", january.BalanceKind);
        Assert.Equal(200.00m, march!.DeclaredClosingBalance);
        Assert.Equal(new DateOnly(2026, 3, 31), march.BalanceReferenceDate);
        Assert.NotEqual(200.00m, january.DeclaredClosingBalance);
        Assert.Single(january.CheckingAccounts);
        Assert.Equal(89.50m, january.CheckingAccounts[0].ClosingBalance);
        Assert.Equal(new DateOnly(2026, 1, 31), january.CheckingAccounts[0].ClosingBalanceDate);
        Assert.Equal(200.00m, march.CheckingAccounts[0].ClosingBalance);
    }

    [Fact]
    public async Task Checking_accounts_use_statement_coverage_when_balance_date_is_later()
    {
        var client = await AuthenticatedClientAsync();
        var family = await CreateAccountAsync(client, "Conta conjunta BB");
        var other = await CreateAccountAsync(client, "Conta corrente Inter");
        await ImportOfxAsync(client, family.Id, "extrato-familia.ofx", BankOfx("20261231", "20261201", "20261231", "-80.00", "-80.00", "FAM1"));
        await ImportOfxAsync(client, other.Id, "extrato-outra.ofx", BankOfx("20270101", "20261201", "20261231", "25.50", "25.50", "INT1"));

        var december = await client.GetFromJsonAsync<DashboardDto>("/api/dashboard?year=2026&month=12", JsonOptions);

        Assert.Equal(-80.00m, december!.DeclaredClosingBalance);
        Assert.Equal(new DateOnly(2026, 12, 31), december.BalanceReferenceDate);
        Assert.Equal(2, december.CheckingAccounts.Count);
        Assert.Contains(december.CheckingAccounts, x => x.AccountName == "Conta conjunta BB" && x.ClosingBalance == -80.00m);
        Assert.Contains(december.CheckingAccounts, x => x.AccountName == "Conta corrente Inter" && x.ClosingBalance == 25.50m && x.ClosingBalanceDate == new DateOnly(2027, 1, 1));
        Assert.Contains(december.CheckingBalanceHistory, x => x.Year == 2026 && x.Month == 12 && x.ClosingBalance == -54.50m);

        await ImportOfxAsync(client, family.Id, "extrato-familia-nov.ofx", BankOfx("20261130", "20261030", "20261130", "-40.00", "-40.00", "FAM0"));
        var november = await client.GetFromJsonAsync<DashboardDto>("/api/dashboard?year=2026&month=11", JsonOptions);
        Assert.Contains(november!.CheckingAccounts, x => x.AccountName == "Conta conjunta BB" && x.ClosingBalance == -40.00m && x.ClosingBalanceDate == new DateOnly(2026, 11, 30));
        Assert.DoesNotContain(november.CheckingAccounts, x => x.AccountName == "Conta conjunta BB" && x.ClosingBalance == -80.00m);
    }

    [Fact]
    public async Task Invoice_total_respects_institution_filter()
    {
        var client = await AuthenticatedClientAsync();
        var bradesco = await CreateCardAsync(client, 10, 17, "BRADESCO", "Cartao Bradesco");
        await CreateCardAsync(client, 10, 17, "BB", "Cartao BB");
        await ImportCardCsvAsync(client, bradesco.Id, """
            data;descricao;valor
            05/01/2026;LOJA JANEIRO;-10,00
            """);

        var institutions = await client.GetFromJsonAsync<List<InstitutionDto>>("/api/institutions", JsonOptions);
        var bb = institutions!.First(x => x.Code == "BB").Id;
        var all = await client.GetFromJsonAsync<DashboardDto>("/api/dashboard?year=2026&month=1", JsonOptions);
        var filtered = await client.GetFromJsonAsync<DashboardDto>($"/api/dashboard?year=2026&month=1&institutionId={bb}", JsonOptions);

        Assert.Equal(10.00m, all!.InvoiceTotal);
        Assert.Equal(0m, filtered!.InvoiceTotal);
        Assert.True(filtered.InvoiceTotalApplies);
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

    private static async Task<AccountDto> CreateAccountAsync(HttpClient client, string name = "Conta conjunta BB")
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

    private static async Task<CreditCardDto> CreateCardAsync(
        HttpClient client,
        int? closingDay,
        int? dueDay,
        string institutionCode = "BRADESCO",
        string name = "Cartao teste")
    {
        var institutions = await client.GetFromJsonAsync<List<InstitutionDto>>("/api/institutions", JsonOptions);
        var members = await client.GetFromJsonAsync<List<MemberDto>>("/api/members", JsonOptions);
        var response = await client.PostAsJsonAsync("/api/credit-cards", new UpsertCreditCardRequest(
            institutions!.First(x => x.Code == institutionCode).Id,
            members![0].UserId,
            name,
            "1234",
            1000m,
            closingDay,
            dueDay), JsonOptions);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<CreditCardDto>(JsonOptions))!;
    }

    private static async Task ImportCardCsvAsync(HttpClient client, Guid cardId, string csv)
    {
        using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(csv));
        file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        content.Add(file, "files", "fatura.csv");
        content.Add(new StringContent(cardId.ToString()), "creditCardId");
        content.Add(new StringContent(nameof(FinancialDocumentType.CreditCardInvoice)), "documentType");
        var upload = await client.PostAsync("/api/imports", content);
        upload.EnsureSuccessStatusCode();
        var preview = await upload.Content.ReadFromJsonAsync<ImportPreviewDto>(JsonOptions);
        (await client.PostAsync($"/api/imports/{preview!.Id}/confirm", null)).EnsureSuccessStatusCode();
    }

    private static async Task ImportOfxAsync(HttpClient client, Guid accountId, string fileName, string ofx)
    {
        using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(ofx));
        file.Headers.ContentType = new MediaTypeHeaderValue("application/x-ofx");
        content.Add(file, "files", fileName);
        content.Add(new StringContent(accountId.ToString()), "accountId");
        var upload = await client.PostAsync("/api/imports", content);
        upload.EnsureSuccessStatusCode();
        var preview = await upload.Content.ReadFromJsonAsync<ImportPreviewDto>(JsonOptions);
        (await client.PostAsync($"/api/imports/{preview!.Id}/confirm", null)).EnsureSuccessStatusCode();
    }

    private static async Task ImportAmexInvoiceAsync(HttpClient client, Guid cardId)
    {
        var builder = new UglyToad.PdfPig.Writer.PdfDocumentBuilder();
        var font = builder.AddStandard14Font(UglyToad.PdfPig.Fonts.Standard14Fonts.Standard14Font.Helvetica);
        var page = builder.AddPage(UglyToad.PdfPig.Content.PageSize.A4);
        page.AddText("Banco Bradesco American Express", 12, new UglyToad.PdfPig.Core.PdfPoint(40, 800), font);
        page.AddText("Vencimento 10/12/2026", 12, new UglyToad.PdfPig.Core.PdfPoint(40, 780), font);
        page.AddText("Lancamentos", 12, new UglyToad.PdfPig.Core.PdfPoint(40, 740), font);
        page.AddText("Historico de Lancamentos", 12, new UglyToad.PdfPig.Core.PdfPoint(40, 720), font);
        page.AddText("18/07 LOJA CENTRO 05/05 BAIRRO 30,00", 12, new UglyToad.PdfPig.Core.PdfPoint(40, 700), font);
        page.AddText("19/11 ASSINATURA SERVICO 20,00", 12, new UglyToad.PdfPig.Core.PdfPoint(40, 680), font);
        page.AddText("Total da fatura em Real 50,00", 12, new UglyToad.PdfPig.Core.PdfPoint(40, 640), font);

        using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(builder.Build());
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        content.Add(file, "files", "fatura-amex.pdf");
        content.Add(new StringContent(cardId.ToString()), "creditCardId");
        content.Add(new StringContent(nameof(FinancialDocumentType.CreditCardInvoice)), "documentType");
        var upload = await client.PostAsync("/api/imports", content);
        upload.EnsureSuccessStatusCode();
        var preview = await upload.Content.ReadFromJsonAsync<ImportPreviewDto>(JsonOptions);
        (await client.PostAsync($"/api/imports/{preview!.Id}/confirm", null)).EnsureSuccessStatusCode();
    }

    private static string BankOfx(string asOf, string start, string end, string ledger, string available, string fitId) => $"""
        OFXHEADER:100
        <OFX>
        <BANKMSGSRSV1>
        <STMTTRNRS>
        <STMTRS>
        <CURDEF>BRL
        <BANKACCTFROM>
        <BANKID>001
        <ACCTID>123
        <ACCTTYPE>CHECKING
        </BANKACCTFROM>
        <BANKTRANLIST>
        <DTSTART>{start}
        <DTEND>{end}
        <STMTTRN>
        <TRNTYPE>DEBIT
        <DTPOSTED>{end}
        <TRNAMT>-10.50
        <FITID>{fitId}
        <MEMO>Padaria
        </STMTTRN>
        </BANKTRANLIST>
        <LEDGERBAL>
        <BALAMT>{ledger}
        <DTASOF>{asOf}
        </LEDGERBAL>
        <AVAILBAL>
        <BALAMT>{available}
        <DTASOF>{asOf}
        </AVAILBAL>
        </STMTRS>
        </STMTTRNRS>
        </BANKMSGSRSV1>
        </OFX>
        """;
}
