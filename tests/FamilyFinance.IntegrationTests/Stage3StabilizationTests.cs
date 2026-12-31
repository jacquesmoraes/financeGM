using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ClosedXML.Excel;
using FamilyFinance.Application.Contracts;
using FamilyFinance.Core.Enums;
using FamilyFinance.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FamilyFinance.IntegrationTests;

public sealed class Stage3StabilizationTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public Stage3StabilizationTests(ApiFactory factory)
    {
        _factory = factory;
    }

    public Task InitializeAsync() => _factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Dashboard_contributions_follow_the_selected_account_holder_and_institution()
    {
        var client = await AuthenticatedClientAsync();
        var members = await client.GetFromJsonAsync<List<MemberDto>>("/api/members", JsonOptions);
        var accountA = await CreateAccountAsync(client, "BB", "Conta A", AccountKind.Checking, AccountOwnership.Individual, members![0].UserId);
        var accountB = await CreateAccountAsync(client, "BRADESCO", "Conta B", AccountKind.Checking, AccountOwnership.Joint, null);
        var unused = await CreateAccountAsync(client, "BB", "Conta sem vinculo", AccountKind.Checking, AccountOwnership.Joint, null);
        var xp = await CreateAccountAsync(client, "XP", "Investimentos XP", AccountKind.Investment, AccountOwnership.Joint, null);

        await ImportAndConfirmAsync(client, accountA.Id, "a.csv", """
            data;descricao;valor
            10/01/2026;PIX ENVIADO;-3000,00
            """);
        await ImportAndConfirmAsync(client, accountB.Id, "b.csv", """
            data;descricao;valor
            11/01/2026;PIX ENVIADO;-500,00
            """);
        await ImportInvestmentAsync(client, xp.Id, """
            Data;Hora;Descricao;Valor;Saldo
            10/01/26;10:00:00;TED RECEBIDA A;3000,00;3000,00
            11/01/26;11:00:00;TED RECEBIDA B;500,00;3500,00
            """);
        await ConfirmInternalTransfersAsync(client);

        Assert.Equal(3500.00m, (await DashboardAsync(client, null, null, null)).Contributions);
        Assert.Equal(3000.00m, (await DashboardAsync(client, accountA.Id, null, null)).Contributions);
        Assert.Equal(500.00m, (await DashboardAsync(client, accountB.Id, null, null)).Contributions);
        Assert.Equal(3500.00m, (await DashboardAsync(client, xp.Id, null, null)).Contributions);
        Assert.Equal(0m, (await DashboardAsync(client, unused.Id, null, null)).Contributions);
        Assert.Equal(3500.00m, (await DashboardAsync(client, null, members[0].UserId, null)).Contributions);
        Assert.Equal(500.00m, (await DashboardAsync(client, null, null, accountB.InstitutionId)).Contributions);
    }

    [Fact]
    public async Task Dashboard_contributions_keep_the_investment_leg_date_across_month_turn()
    {
        var client = await AuthenticatedClientAsync();
        var checking = await CreateAccountAsync(client, "BB", "Conta A", AccountKind.Checking, AccountOwnership.Joint, null);
        var xp = await CreateAccountAsync(client, "XP", "Investimentos XP", AccountKind.Investment, AccountOwnership.Joint, null);
        await ImportAndConfirmAsync(client, checking.Id, "janeiro.csv", """
            data;descricao;valor
            31/01/2026;PIX ENVIADO;-3000,00
            """);
        await ImportInvestmentAsync(client, xp.Id, """
            Data;Hora;Descricao;Valor;Saldo
            01/02/26;10:00:00;TED RECEBIDA;3000,00;3000,00
            """);
        await ConfirmInternalTransfersAsync(client);

        Assert.Equal(0m, (await client.GetFromJsonAsync<DashboardDto>("/api/dashboard?year=2026&month=1", JsonOptions))!.Contributions);
        Assert.Equal(3000.00m, (await client.GetFromJsonAsync<DashboardDto>("/api/dashboard?year=2026&month=2", JsonOptions))!.Contributions);
        Assert.Equal(3000.00m, (await DashboardAsync(client, checking.Id, null, null, 2)).Contributions);
    }

    [Fact]
    public async Task Return_stays_unavailable_without_movement_coverage_and_when_account_sets_differ()
    {
        var client = await AuthenticatedClientAsync();
        var first = await CreateAccountAsync(client, "XP", "Carteira A", AccountKind.Investment, AccountOwnership.Joint, null);
        await ImportPositionAsync(client, first.Id, 10000.00m, "a-janeiro.xlsx", "15/01/2026", 0m);
        await ImportPositionAsync(client, first.Id, 10000.00m, "a-fevereiro.xlsx", "15/02/2026", 0m);

        var withoutCoverage = await client.GetFromJsonAsync<InvestmentOverviewDto>("/api/investments?asOf=2026-02-28", JsonOptions);
        Assert.Null(withoutCoverage!.PeriodReturnPercent);
        Assert.Contains("extrato de movimentações", withoutCoverage.ReturnNote, StringComparison.OrdinalIgnoreCase);

        var report = await client.GetFromJsonAsync<FinancialReportDto>("/api/reports/monthly?year=2026&month=2", JsonOptions);
        Assert.Null(report!.Investments.PeriodReturnPercent);

        var second = await CreateAccountAsync(client, "XP", "Carteira B", AccountKind.Investment, AccountOwnership.Joint, null);
        await ImportPositionAsync(client, second.Id, 5000.00m, "b-fevereiro.xlsx", "20/02/2026", 0m);
        foreach (var account in new[] { first.Id, second.Id })
        {
            foreach (var month in new[] { "2026-01", "2026-02" })
            {
                await ConfirmMovementCoverageAsync(client, account, month);
            }
        }

        var mixed = await client.GetFromJsonAsync<InvestmentOverviewDto>("/api/investments?asOf=2026-02-28", JsonOptions);
        Assert.Null(mixed!.PeriodReturnPercent);
        Assert.Contains("mesmas contas", mixed.ReturnNote, StringComparison.OrdinalIgnoreCase);
        var mixedReport = await client.GetFromJsonAsync<FinancialReportDto>("/api/reports/monthly?year=2026&month=2", JsonOptions);
        Assert.Null(mixedReport!.Investments.PeriodReturnPercent);
    }

    [Fact]
    public async Task Partial_reconciliation_uses_the_reconciled_amount_in_indicator_and_evolution()
    {
        var client = await AuthenticatedClientAsync();
        var checking = await CreateAccountAsync(client, "BB", "Conta BB", AccountKind.Checking, AccountOwnership.Joint, null);
        var xp = await CreateAccountAsync(client, "XP", "Investimentos XP", AccountKind.Investment, AccountOwnership.Joint, null);
        await ImportAndConfirmAsync(client, checking.Id, "bb.csv", """
            data;descricao;valor
            10/01/2026;PIX ENVIADO;-1000,00
            """);
        await ImportInvestmentAsync(client, xp.Id, """
            Data;Hora;Descricao;Valor;Saldo
            10/01/26;10:00:00;TED RECEBIDA;1000,00;1000,00
            """);
        await ImportPositionAsync(client, xp.Id, 1000.00m, "posicao.xlsx", "15/01/2026", 0m);

        var transactions = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions", JsonOptions);
        var left = transactions!.Single(x => x.AccountId == checking.Id);
        var right = transactions!.Single(x => x.AccountId == xp.Id);
        (await client.PostAsJsonAsync("/api/reconciliations/manual", new
        {
            leftTransactionId = left.Id,
            rightTransactionId = right.Id,
            kind = ReconciliationKind.InternalTransfer,
            amount = 600m
        }, JsonOptions)).EnsureSuccessStatusCode();

        var dashboard = await client.GetFromJsonAsync<DashboardDto>("/api/dashboard?year=2026&month=1", JsonOptions);
        Assert.Equal(600.00m, dashboard!.GrossContributions);
        Assert.True(dashboard.ContributionsPartial);

        var overview = await client.GetFromJsonAsync<InvestmentOverviewDto>("/api/investments?asOf=2026-01-31", JsonOptions);
        var contribution = Assert.Single(overview!.Movements, x => x.Kind == InvestmentMovementKind.Contribution);
        Assert.Equal(600.00m, contribution.Amount);
        Assert.Equal(600.00m, Assert.Single(overview.Evolution).ContributedCapital);

        (await client.PostAsJsonAsync("/api/reconciliations/manual", new
        {
            leftTransactionId = left.Id,
            rightTransactionId = right.Id,
            kind = ReconciliationKind.InternalTransfer,
            amount = 1000m
        }, JsonOptions)).EnsureSuccessStatusCode();
        var complete = await client.GetFromJsonAsync<InvestmentOverviewDto>("/api/investments?asOf=2026-01-31", JsonOptions);
        Assert.Equal(1000.00m, Assert.Single(complete!.Movements, x => x.Kind == InvestmentMovementKind.Contribution).Amount);
        Assert.Equal(1000.00m, Assert.Single(complete.Evolution).ContributedCapital);

        var links = await client.GetFromJsonAsync<List<ReconciliationDto>>("/api/reconciliations", JsonOptions);
        var confirmed = Assert.Single(links!, x => x.Status == ReconciliationStatus.Confirmed && x.Kind == ReconciliationKind.InternalTransfer);
        (await client.PostAsync($"/api/reconciliations/{confirmed.Id}/undo", null)).EnsureSuccessStatusCode();
        var undone = await client.GetFromJsonAsync<InvestmentOverviewDto>("/api/investments?asOf=2026-01-31", JsonOptions);
        Assert.DoesNotContain(undone!.Movements, x => x.Kind == InvestmentMovementKind.Contribution);
        Assert.Equal(0m, Assert.Single(undone.Evolution).ContributedCapital);
        Assert.True(undone.IndicatorsPartial);
    }

    [Fact]
    public async Task Reversing_an_intermediate_position_version_keeps_the_latest_current()
    {
        var client = await AuthenticatedClientAsync();
        var account = await CreateAccountAsync(client, "XP", "Investimentos XP", AccountKind.Investment, AccountOwnership.Joint, null);
        var first = await UploadPositionAsync(client, account.Id, 100.00m, "a.xlsx");
        (await client.PostAsync($"/api/imports/{first.Id}/confirm", null)).EnsureSuccessStatusCode();
        var second = await UploadPositionAsync(client, account.Id, 125.00m, "b.xlsx");
        (await client.PostAsync($"/api/imports/{second.Id}/confirm?replacePositions=true", null)).EnsureSuccessStatusCode();
        var third = await UploadPositionAsync(client, account.Id, 150.00m, "c.xlsx");
        (await client.PostAsync($"/api/imports/{third.Id}/confirm?replacePositions=true", null)).EnsureSuccessStatusCode();

        var blocked = await client.PostAsync($"/api/imports/{second.Id}/reverse", null);
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        Assert.Equal(150.00m, (await client.GetFromJsonAsync<InvestmentOverviewDto>("/api/investments", JsonOptions))!.MarketValue);

        (await client.PostAsync($"/api/imports/{third.Id}/reverse", null)).EnsureSuccessStatusCode();
        Assert.Equal(125.00m, (await client.GetFromJsonAsync<InvestmentOverviewDto>("/api/investments", JsonOptions))!.MarketValue);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FamilyFinanceDbContext>();
            var snapshots = await db.InvestmentPositionSnapshots.IgnoreQueryFilters().OrderBy(x => x.CreatedAt).ToListAsync();
            var oldest = snapshots[0];
            var middle = snapshots[1];
            var latest = snapshots.Single(x => x.IsCurrent);
            oldest.ReplacedBySnapshotId = latest.Id;
            middle.ReplacedBySnapshotId = latest.Id;
            latest.ReplacedSnapshotId = oldest.Id;
            await db.SaveChangesAsync();
        }

        (await client.PostAsync($"/api/imports/{second.Id}/reverse", null)).EnsureSuccessStatusCode();
        Assert.Equal(100.00m, (await client.GetFromJsonAsync<InvestmentOverviewDto>("/api/investments", JsonOptions))!.MarketValue);
    }

    private static async Task ConfirmInternalTransfersAsync(HttpClient client)
    {
        var suggestions = await (await client.PostAsync("/api/reconciliations/suggest", null))
            .Content.ReadFromJsonAsync<List<ReconciliationDto>>(JsonOptions);
        foreach (var pair in suggestions!.Where(x => x.Kind == ReconciliationKind.InternalTransfer && x.Status == ReconciliationStatus.Suggested))
        {
            (await client.PostAsync($"/api/reconciliations/{pair.Id}/confirm", null)).EnsureSuccessStatusCode();
        }
    }

    private static async Task ConfirmMovementCoverageAsync(HttpClient client, Guid accountId, string month)
    {
        (await client.PostAsJsonAsync($"/api/monthly-close/{month}/confirm-coverage", new ConfirmCoverageRequest(
            accountId,
            null,
            FinancialDocumentType.InvestmentMovements,
            CoverageConfirmationKind.NoMovement,
            "Sem movimentação externa no intervalo sintético."), JsonOptions)).EnsureSuccessStatusCode();
    }

    private static async Task<DashboardDto> DashboardAsync(
        HttpClient client,
        Guid? accountId,
        Guid? holderUserId,
        Guid? institutionId,
        int month = 1)
    {
        var query = $"/api/dashboard?year=2026&month={month}";
        if (accountId is Guid account)
        {
            query += $"&accountId={account}";
        }

        if (holderUserId is Guid holder)
        {
            query += $"&holderUserId={holder}";
        }

        if (institutionId is Guid institution)
        {
            query += $"&institutionId={institution}";
        }

        return (await client.GetFromJsonAsync<DashboardDto>(query, JsonOptions))!;
    }

    private static async Task<AccountDto> CreateAccountAsync(
        HttpClient client,
        string institutionCode,
        string name,
        AccountKind kind,
        AccountOwnership ownership,
        Guid? ownerUserId)
    {
        var institutions = await client.GetFromJsonAsync<List<InstitutionDto>>("/api/institutions", JsonOptions);
        var response = await client.PostAsJsonAsync("/api/accounts", new UpsertAccountRequest(
            institutions!.First(x => x.Code == institutionCode).Id,
            name,
            kind,
            ownership,
            ownerUserId), JsonOptions);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<AccountDto>(JsonOptions))!;
    }

    private static async Task ImportAndConfirmAsync(HttpClient client, Guid accountId, string fileName, string csv)
    {
        using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(csv));
        file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        content.Add(file, "files", fileName);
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

    private static async Task ImportPositionAsync(
        HttpClient client,
        Guid accountId,
        decimal invested,
        string fileName,
        string referenceDate,
        decimal availableCash)
    {
        var preview = await UploadPositionAsync(client, accountId, invested, fileName, referenceDate, availableCash);
        (await client.PostAsync($"/api/imports/{preview.Id}/confirm", null)).EnsureSuccessStatusCode();
    }

    private static async Task<ImportPreviewDto> UploadPositionAsync(
        HttpClient client,
        Guid accountId,
        decimal invested,
        string fileName,
        string referenceDate = "15/01/2026",
        decimal availableCash = 0m)
    {
        using var workbook = new XLWorkbook();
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
        sheet.Cell(9, 4).Value = invested.ToString("0.00", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));
        sheet.Cell(9, 6).Value = invested.ToString("0.00", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));
        sheet.Cell(9, 7).Value = invested.ToString("0.00", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(stream.ToArray());
        file.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
        content.Add(file, "files", fileName);
        content.Add(new StringContent(accountId.ToString()), "accountId");
        content.Add(new StringContent(nameof(FinancialDocumentType.InvestmentPosition)), "documentType");
        var upload = await client.PostAsync("/api/imports", content);
        upload.EnsureSuccessStatusCode();
        return (await upload.Content.ReadFromJsonAsync<ImportPreviewDto>(JsonOptions))!;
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
