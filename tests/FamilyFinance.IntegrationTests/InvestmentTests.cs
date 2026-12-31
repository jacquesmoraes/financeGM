using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FamilyFinance.Application.Contracts;
using FamilyFinance.Core.Enums;
using FamilyFinance.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FamilyFinance.IntegrationTests;

public sealed class InvestmentTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public InvestmentTests(ApiFactory factory)
    {
        _factory = factory;
    }

    public Task InitializeAsync() => _factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Confirmed_position_becomes_portfolio_without_cash_transactions()
    {
        var client = await AuthenticatedClientAsync();
        var empty = await client.GetFromJsonAsync<InvestmentOverviewDto>("/api/investments", JsonOptions);
        Assert.False(empty!.HasPositions);
        Assert.Equal(0m, empty.MarketValue);

        await ImportPositionAsync(client);

        var overview = await client.GetFromJsonAsync<InvestmentOverviewDto>("/api/investments", JsonOptions);
        Assert.True(overview!.HasPositions);
        Assert.Equal(150.00m, overview.MarketValue);
        Assert.Equal(20.00m, overview.AvailableCash);
        Assert.Equal(170.00m, overview.FinancialWealth);
        Assert.Equal(2, overview.Holdings.Count);
        Assert.Contains(overview.Holdings, x => x.AppliedAmount == 90.00m);
        Assert.Contains(overview.Holdings, x => x.Quantity == 5m);
        Assert.Contains(overview.ByClass, x => x.Name == "Renda Fixa");
        Assert.Null(overview.PeriodReturnPercent);

        var transactions = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions", JsonOptions);
        Assert.Empty(transactions!);

        var report = await client.GetFromJsonAsync<FinancialReportDto>("/api/reports/monthly?year=2026&month=1", JsonOptions);
        Assert.True(report!.Investments.Available);
        Assert.Equal(150.00m, report.Investments.MarketValue);

        var again = await client.GetFromJsonAsync<InvestmentOverviewDto>("/api/investments", JsonOptions);
        Assert.Equal(overview.MarketValue, again!.MarketValue);
    }

    [Fact]
    public async Task Reversing_position_import_removes_holdings_from_the_portfolio()
    {
        var client = await AuthenticatedClientAsync();
        var preview = await ImportPositionAsync(client);
        (await client.PostAsync($"/api/imports/{preview.Id}/reverse", null)).EnsureSuccessStatusCode();

        var overview = await client.GetFromJsonAsync<InvestmentOverviewDto>("/api/investments", JsonOptions);
        Assert.False(overview!.HasPositions);
        Assert.Empty(overview.Holdings);
    }

    [Fact]
    public async Task Second_position_for_the_same_account_and_date_requires_explicit_replacement()
    {
        var client = await AuthenticatedClientAsync();
        await ImportPositionAsync(client, 150.00m, "posicao-a.xlsx");

        var second = await UploadPositionAsync(client, 150.00m, "posicao-b.xlsx");
        var blocked = await client.PostAsync($"/api/imports/{second.Id}/confirm", null);
        Assert.Equal(System.Net.HttpStatusCode.Conflict, blocked.StatusCode);

        var overview = await client.GetFromJsonAsync<InvestmentOverviewDto>("/api/investments", JsonOptions);
        Assert.Equal(150.00m, overview!.MarketValue);

        var preview = await client.GetFromJsonAsync<PositionReplacementPreviewDto>($"/api/imports/{second.Id}/position-replacement", JsonOptions);
        Assert.True(preview!.RequiresReplacement);

        (await client.PostAsync($"/api/imports/{second.Id}/confirm?replacePositions=true", null)).EnsureSuccessStatusCode();
        var replaced = await client.GetFromJsonAsync<InvestmentOverviewDto>("/api/investments", JsonOptions);
        Assert.Equal(150.00m, replaced!.MarketValue);

        (await client.PostAsync($"/api/imports/{second.Id}/reverse", null)).EnsureSuccessStatusCode();
        var restored = await client.GetFromJsonAsync<InvestmentOverviewDto>("/api/investments", JsonOptions);
        Assert.Equal(150.00m, restored!.MarketValue);
        Assert.True(restored.HasPositions);
    }

    [Fact]
    public async Task Unrecognized_xp_section_keeps_the_position_from_being_treated_as_fully_checked()
    {
        var client = await AuthenticatedClientAsync();
        await ImportPositionAsync(client, 150.00m, "posicao-incompleta.xlsx", includeUnknownSection: true);
        var overview = await client.GetFromJsonAsync<InvestmentOverviewDto>("/api/investments", JsonOptions);
        Assert.True(overview!.HasIncompletePositions);
        Assert.Null(overview.PeriodReturnPercent);

        var history = await client.GetFromJsonAsync<List<PositionSnapshotHistoryDto>>("/api/investments/positions/history", JsonOptions);
        var current = Assert.Single(history!, x => x.IsCurrent);
        Assert.Equal("IncompleteUnrecognizedSection", current.Completeness);
        (await client.PostAsJsonAsync(
            $"/api/investments/positions/{current.Id}/validate-completeness",
            new ValidatePositionCompletenessRequest("Seção conferida no arquivo original.", "Planilha XP com a seção desconhecida revisada."),
            JsonOptions)).EnsureSuccessStatusCode();

        var validated = await client.GetFromJsonAsync<InvestmentOverviewDto>("/api/investments", JsonOptions);
        Assert.False(validated!.HasIncompletePositions);
    }

    [Fact]
    public async Task Return_uses_financial_wealth_and_requires_two_distinct_positions()
    {
        var client = await AuthenticatedClientAsync();
        await ImportPositionAsync(client, 150.00m, "posicao-janeiro.xlsx", referenceDate: "15/01/2026");
        var first = await client.GetFromJsonAsync<InvestmentOverviewDto>("/api/investments", JsonOptions);
        Assert.Null(first!.PeriodReturnPercent);

        await ImportPositionAsync(
            client,
            140.00m,
            "posicao-fevereiro.xlsx",
            availableCash: 30.00m,
            applied: 80.00m,
            stockValue: 50.00m,
            referenceDate: "15/02/2026");

        var withoutFlows = await client.GetFromJsonAsync<InvestmentOverviewDto>("/api/investments?asOf=2026-02-28", JsonOptions);
        Assert.Null(withoutFlows!.PeriodReturnPercent);

        var accounts = await client.GetFromJsonAsync<List<AccountDto>>("/api/accounts", JsonOptions);
        var investment = accounts!.Single(x => x.Kind == AccountKind.Investment);
        foreach (var month in new[] { "2026-01", "2026-02" })
        {
            (await client.PostAsJsonAsync($"/api/monthly-close/{month}/confirm-coverage", new ConfirmCoverageRequest(
                investment.Id,
                null,
                FinancialDocumentType.InvestmentMovements,
                CoverageConfirmationKind.NoMovement,
                "Sem movimentação externa no intervalo sintético."), JsonOptions)).EnsureSuccessStatusCode();
        }

        var overview = await client.GetFromJsonAsync<InvestmentOverviewDto>("/api/investments?asOf=2026-02-28", JsonOptions);
        Assert.Equal(140.00m, overview!.MarketValue);
        Assert.Equal(30.00m, overview.AvailableCash);
        Assert.Equal(170.00m, overview.FinancialWealth);
        Assert.Equal(0m, overview.PeriodGain);
        Assert.Equal(0m, overview.PeriodReturnPercent);
    }

    [Fact]
    public async Task First_confirmed_investment_import_lists_the_portfolio_movements()
    {
        var client = await AuthenticatedClientAsync();
        var investment = await CreateAccountAsync(client, "XP", "Investimentos XP", AccountKind.Investment);
        await ImportInvestmentAsync(client, investment.Id, """
            Data;Hora;Descricao;Valor;Saldo
            11/01/26;11:00:00;Aplicacao;-80,00;220,00
            12/01/26;12:00:00;Resgate;50,00;270,00
            """);

        var overview = await client.GetFromJsonAsync<InvestmentOverviewDto>("/api/investments", JsonOptions);
        Assert.Equal(2, overview!.Movements.Count);
        Assert.Contains(overview.Movements, x => x.Description.Contains("Aplicacao", StringComparison.OrdinalIgnoreCase) && x.Kind == InvestmentMovementKind.Application);
        Assert.Contains(overview.Movements, x => x.Description.Contains("Resgate", StringComparison.OrdinalIgnoreCase) && x.Kind == InvestmentMovementKind.InternalRedemption);
    }

    [Fact]
    public async Task Older_movements_without_persisted_rows_stay_visible_after_a_later_import()
    {
        var client = await AuthenticatedClientAsync();
        var investment = await CreateAccountAsync(client, "XP", "Investimentos XP", AccountKind.Investment);
        await ImportInvestmentAsync(client, investment.Id, """
            Data;Hora;Descricao;Valor;Saldo
            11/01/26;11:00:00;Aplicacao;-80,00;220,00
            """);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FamilyFinanceDbContext>();
            db.InvestmentTransactions.RemoveRange(await db.InvestmentTransactions.IgnoreQueryFilters().ToListAsync());
            await db.SaveChangesAsync();
        }

        await ImportInvestmentAsync(client, investment.Id, """
            Data;Hora;Descricao;Valor;Saldo
            12/01/26;12:00:00;Resgate;50,00;270,00
            """);

        var overview = await client.GetFromJsonAsync<InvestmentOverviewDto>("/api/investments", JsonOptions);
        Assert.Equal(2, overview!.Movements.Count);
        Assert.Contains(overview.Movements, x => x.Description.Contains("Aplicacao", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(overview.Movements, x => x.Description.Contains("Resgate", StringComparison.OrdinalIgnoreCase));

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FamilyFinanceDbContext>();
            Assert.Equal(1, await db.InvestmentTransactions.IgnoreQueryFilters().CountAsync(x => !x.IsReversed));
        }
    }

    [Fact]
    public async Task Later_reconciliation_reclassifies_the_persisted_movement()
    {
        var client = await AuthenticatedClientAsync();
        var checking = await CreateAccountAsync(client, "BB", "Conta BB", AccountKind.Checking);
        var investment = await CreateAccountAsync(client, "XP", "Investimentos XP", AccountKind.Investment);
        await ImportStatementAsync(client, checking.Id, """
            data;descricao;valor
            10/01/2026;PIX ENVIADO;-300,00
            """);
        await ImportInvestmentAsync(client, investment.Id, """
            Data;Hora;Descricao;Valor;Saldo
            10/01/26;10:00:00;TED RECEBIDA;300,00;300,00
            """);

        var before = await client.GetFromJsonAsync<InvestmentOverviewDto>("/api/investments", JsonOptions);
        var pending = Assert.Single(before!.Movements, x => x.Description.Contains("TED RECEBIDA", StringComparison.OrdinalIgnoreCase));
        Assert.NotEqual(InvestmentMovementKind.Contribution, pending.Kind);

        InvestmentMovementKind persistedKind;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FamilyFinanceDbContext>();
            persistedKind = Assert.Single(await db.InvestmentTransactions.IgnoreQueryFilters().Where(x => !x.IsReversed).ToListAsync()).Kind;
        }

        var suggestions = await (await client.PostAsync("/api/reconciliations/suggest", null))
            .Content.ReadFromJsonAsync<List<ReconciliationDto>>(JsonOptions);
        var pair = Assert.Single(suggestions!, x => x.Kind == ReconciliationKind.InternalTransfer && x.Status == ReconciliationStatus.Suggested);
        (await client.PostAsync($"/api/reconciliations/{pair.Id}/confirm", null)).EnsureSuccessStatusCode();

        var after = await client.GetFromJsonAsync<InvestmentOverviewDto>("/api/investments", JsonOptions);
        var classified = Assert.Single(after!.Movements, x => x.Description.Contains("TED RECEBIDA", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(InvestmentMovementKind.Contribution, classified.Kind);
        Assert.Equal(300.00m, after.GrossContributions);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FamilyFinanceDbContext>();
            Assert.Equal(persistedKind, Assert.Single(await db.InvestmentTransactions.IgnoreQueryFilters().Where(x => !x.IsReversed).ToListAsync()).Kind);
        }
    }

    private async Task<ImportPreviewDto> ImportPositionAsync(
        HttpClient client,
        decimal invested = 150.00m,
        string fileName = "posicao.xlsx",
        bool includeUnknownSection = false,
        decimal availableCash = 20.00m,
        decimal applied = 90.00m,
        decimal stockValue = 50.00m,
        string referenceDate = "15/01/2026")
    {
        var preview = await UploadPositionAsync(client, invested, fileName, includeUnknownSection, availableCash, applied, stockValue, referenceDate);
        (await client.PostAsync($"/api/imports/{preview.Id}/confirm", null)).EnsureSuccessStatusCode();
        return preview;
    }

    private async Task<ImportPreviewDto> UploadPositionAsync(
        HttpClient client,
        decimal invested,
        string fileName,
        bool includeUnknownSection = false,
        decimal availableCash = 20.00m,
        decimal applied = 90.00m,
        decimal stockValue = 50.00m,
        string referenceDate = "15/01/2026")
    {
        var accounts = await client.GetFromJsonAsync<List<AccountDto>>("/api/accounts", JsonOptions);
        var account = accounts!.FirstOrDefault(x => x.Kind == AccountKind.Investment);
        if (account is null)
        {
            var institutions = await client.GetFromJsonAsync<List<InstitutionDto>>("/api/institutions", JsonOptions);
            var accountResponse = await client.PostAsJsonAsync("/api/accounts", new UpsertAccountRequest(
                institutions!.First(x => x.Code == "XP").Id,
                "Investimentos XP",
                AccountKind.Investment,
                AccountOwnership.Joint,
                null), JsonOptions);
            accountResponse.EnsureSuccessStatusCode();
            account = await accountResponse.Content.ReadFromJsonAsync<AccountDto>(JsonOptions);
        }

        using var workbook = new ClosedXML.Excel.XLWorkbook();
        var sheet = workbook.AddWorksheet("Sua carteira");
        sheet.Range("F1:G1").Merge();
        sheet.Cell(1, 6).Value = $"Conta: 000 | {referenceDate}, 10:00";
        sheet.Cell(3, 1).Value = fileName;
        sheet.Cell(3, 2).Value = "Total investido";
        sheet.Cell(3, 3).Value = "Saldo Disponível";
        sheet.Cell(4, 2).Value = invested.ToString("0.00", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));
        sheet.Cell(4, 3).Value = availableCash.ToString("0.00", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));
        sheet.Range("A6:F6").Merge();
        sheet.Cell(6, 1).Value = "Fundos de Investimentos";
        sheet.Cell(8, 1).Value = "10% | Renda Fixa";
        sheet.Cell(8, 4).Value = "Saldo";
        sheet.Cell(8, 5).Value = "% Alocação";
        sheet.Cell(8, 6).Value = "Valor aplicado";
        sheet.Cell(8, 7).Value = "Saldo líquido";
        sheet.Cell(9, 1).Value = "Fundo Sintetico RF";
        sheet.Cell(9, 4).Value = (invested - stockValue).ToString("0.00", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));
        sheet.Cell(9, 6).Value = applied.ToString("0.00", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));
        sheet.Cell(9, 7).Value = "95,00";
        sheet.Range("A12:F12").Merge();
        sheet.Cell(12, 1).Value = "Ações";
        sheet.Cell(14, 1).Value = "5% | Renda Variável Brasil";
        sheet.Cell(14, 2).Value = "Saldo";
        sheet.Cell(14, 3).Value = "% Alocação";
        sheet.Cell(14, 7).Value = "Qtd. total";
        sheet.Cell(15, 1).Value = "ABCD3";
        sheet.Cell(15, 2).Value = stockValue.ToString("0.00", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));
        sheet.Cell(15, 7).Value = "5";
        if (includeUnknownSection)
        {
            sheet.Range("A18:F18").Merge();
            sheet.Cell(18, 1).Value = "Tesouro Direto";
        }

        await using var xlsx = new MemoryStream();
        workbook.SaveAs(xlsx);

        using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(xlsx.ToArray());
        file.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
        content.Add(file, "files", fileName);
        content.Add(new StringContent(account!.Id.ToString()), "accountId");
        content.Add(new StringContent(nameof(FinancialDocumentType.InvestmentPosition)), "documentType");
        var upload = await client.PostAsync("/api/imports", content);
        upload.EnsureSuccessStatusCode();
        return (await upload.Content.ReadFromJsonAsync<ImportPreviewDto>(JsonOptions))!;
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

    private static async Task ImportStatementAsync(HttpClient client, Guid accountId, string csv)
    {
        using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(csv));
        file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        content.Add(file, "files", "extrato.csv");
        content.Add(new StringContent(accountId.ToString()), "accountId");
        var upload = await client.PostAsync("/api/imports", content);
        upload.EnsureSuccessStatusCode();
        var preview = await upload.Content.ReadFromJsonAsync<ImportPreviewDto>(JsonOptions);
        (await client.PostAsync($"/api/imports/{preview!.Id}/confirm", null)).EnsureSuccessStatusCode();
    }

    private static async Task ImportInvestmentAsync(HttpClient client, Guid accountId, string csv)
    {
        using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(csv));
        file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        content.Add(file, "files", "xp.csv");
        content.Add(new StringContent(accountId.ToString()), "accountId");
        content.Add(new StringContent(nameof(FinancialDocumentType.InvestmentMovements)), "documentType");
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
