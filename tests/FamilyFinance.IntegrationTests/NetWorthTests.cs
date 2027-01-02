using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FamilyFinance.Application.Contracts;
using FamilyFinance.Core.Enums;

namespace FamilyFinance.IntegrationTests;

public sealed class NetWorthTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public NetWorthTests(ApiFactory factory)
    {
        _factory = factory;
    }

    public Task InitializeAsync() => _factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Empty_workspace_does_not_invent_net_worth()
    {
        var client = await AuthenticatedClientAsync();
        var overview = await client.GetFromJsonAsync<NetWorthOverviewDto>("/api/net-worth?asOf=2026-01-31", JsonOptions);
        Assert.NotNull(overview);
        Assert.False(overview!.HasData);
        Assert.Null(overview.NetWorth);
        Assert.Null(overview.TotalAssets);
        Assert.Empty(overview.Assets);
        Assert.Empty(overview.Liabilities);
        Assert.Empty(overview.Evolution);

        var report = await client.GetFromJsonAsync<FinancialReportDto>("/api/reports/monthly?year=2026&month=1", JsonOptions);
        Assert.False(report!.NetWorth.Available);
        Assert.Null(report.NetWorth.NetWorth);
    }

    [Fact]
    public async Task Registered_asset_and_liability_compute_net_worth_without_double_counting_investments()
    {
        var client = await AuthenticatedClientAsync();
        var assetResponse = await client.PostAsJsonAsync("/api/net-worth/assets", new UpsertPatrimonialAssetRequest(
            "Imóvel sintético",
            PatrimonialAssetKind.RealEstate,
            null,
            true,
            200m,
            new DateOnly(2026, 1, 10),
            null), JsonOptions);
        assetResponse.EnsureSuccessStatusCode();
        var asset = await assetResponse.Content.ReadFromJsonAsync<PatrimonialAssetDto>(JsonOptions);

        var liabilityResponse = await client.PostAsJsonAsync("/api/net-worth/liabilities", new UpsertLiabilityRequest(
            "Financiamento sintético",
            LiabilityKind.Financing,
            null,
            true,
            50m,
            new DateOnly(2026, 1, 10),
            null), JsonOptions);
        liabilityResponse.EnsureSuccessStatusCode();

        await ImportCheckingBalanceAsync(client);
        await ImportPositionAsync(client);

        var overview = await client.GetFromJsonAsync<NetWorthOverviewDto>("/api/net-worth?asOf=2026-01-31", JsonOptions);
        Assert.True(overview!.HasData);
        Assert.Equal(80m, overview.BankCash);
        Assert.Equal(170m, overview.Investments);
        Assert.Equal(200m, overview.ManualAssets);
        Assert.Equal(370m, overview.TotalAssets);
        Assert.Equal(50m, overview.TotalLiabilities);
        Assert.Equal(320m, overview.NetWorth);
        Assert.DoesNotContain(overview.ReferencedAssets, x => x.Source == "BankCash");
        Assert.DoesNotContain(overview.ReferencedAssets, x => x.Name == "Investimentos XP");

        var later = await client.PostAsJsonAsync($"/api/net-worth/assets/{asset!.Id}/valuations", new UpsertValuationRequest(
            new DateOnly(2026, 2, 1),
            210m,
            "Reavaliação sintética"), JsonOptions);
        later.EnsureSuccessStatusCode();

        var january = await client.GetFromJsonAsync<NetWorthOverviewDto>("/api/net-worth?asOf=2026-01-31", JsonOptions);
        var february = await client.GetFromJsonAsync<NetWorthOverviewDto>("/api/net-worth?asOf=2026-02-28", JsonOptions);
        Assert.Equal(320m, january!.NetWorth);
        Assert.Equal(330m, february!.NetWorth);

        var report = await client.GetFromJsonAsync<FinancialReportDto>("/api/reports/monthly?year=2026&month=1", JsonOptions);
        Assert.True(report!.NetWorth.Available);
        Assert.Equal(320m, report.NetWorth.NetWorth);

        var again = await client.GetFromJsonAsync<NetWorthOverviewDto>("/api/net-worth?asOf=2026-01-31", JsonOptions);
        Assert.Equal(overview.NetWorth, again!.NetWorth);
        Assert.Equal(overview.Assets.Count, again.Assets.Count);
    }

    [Fact]
    public async Task Later_deactivation_keeps_january_net_worth()
    {
        var client = await AuthenticatedClientAsync();
        var created = await client.PostAsJsonAsync("/api/net-worth/assets", new UpsertPatrimonialAssetRequest(
            "Imóvel sintético",
            PatrimonialAssetKind.RealEstate,
            null,
            true,
            200m,
            new DateOnly(2026, 1, 10),
            null), JsonOptions);
        created.EnsureSuccessStatusCode();
        var asset = await created.Content.ReadFromJsonAsync<PatrimonialAssetDto>(JsonOptions);

        var januaryBefore = await client.GetFromJsonAsync<NetWorthOverviewDto>("/api/net-worth?asOf=2026-01-31", JsonOptions);
        Assert.Equal(200m, januaryBefore!.ManualAssets);

        var deactivated = await client.PutAsJsonAsync($"/api/net-worth/assets/{asset!.Id}", new UpsertPatrimonialAssetRequest(
            asset.Name,
            asset.Kind,
            asset.OwnerUserId,
            false,
            null,
            null,
            null), JsonOptions);
        deactivated.EnsureSuccessStatusCode();

        var januaryAfter = await client.GetFromJsonAsync<NetWorthOverviewDto>("/api/net-worth?asOf=2026-01-31", JsonOptions);
        Assert.Equal(200m, januaryAfter!.ManualAssets);
        Assert.Equal(januaryBefore.NetWorth, januaryAfter.NetWorth);
    }

    [Fact]
    public async Task Net_worth_requires_authentication()
    {
        var client = _factory.CreateClient();
        var response = await client.GetAsync("/api/net-worth");
        Assert.Equal(System.Net.HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private async Task ImportCheckingBalanceAsync(HttpClient client)
    {
        var institutions = await client.GetFromJsonAsync<List<InstitutionDto>>("/api/institutions", JsonOptions);
        var accountResponse = await client.PostAsJsonAsync("/api/accounts", new UpsertAccountRequest(
            institutions!.First(x => x.Code == "BB").Id,
            "Conta conjunta BB",
            AccountKind.Checking,
            AccountOwnership.Joint,
            null), JsonOptions);
        accountResponse.EnsureSuccessStatusCode();
        var account = await accountResponse.Content.ReadFromJsonAsync<AccountDto>(JsonOptions);

        using var content = new MultipartFormDataContent();
        var csv = """
            data;descricao;valor
            01/01/2026;Saldo Anterior;90,00
            15/01/2026;Padaria;-10,00
            31/01/2026;Saldo Final;80,00
            """;
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(csv));
        file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        content.Add(file, "files", "extrato.csv");
        content.Add(new StringContent(account!.Id.ToString()), "accountId");
        var upload = await client.PostAsync("/api/imports", content);
        upload.EnsureSuccessStatusCode();
        var preview = await upload.Content.ReadFromJsonAsync<ImportPreviewDto>(JsonOptions);
        (await client.PostAsync($"/api/imports/{preview!.Id}/confirm", null)).EnsureSuccessStatusCode();
    }

    private async Task ImportPositionAsync(HttpClient client)
    {
        var institutions = await client.GetFromJsonAsync<List<InstitutionDto>>("/api/institutions", JsonOptions);
        var accountResponse = await client.PostAsJsonAsync("/api/accounts", new UpsertAccountRequest(
            institutions!.First(x => x.Code == "XP").Id,
            "Investimentos XP",
            AccountKind.Investment,
            AccountOwnership.Joint,
            null), JsonOptions);
        accountResponse.EnsureSuccessStatusCode();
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
        await using var xlsx = new MemoryStream();
        workbook.SaveAs(xlsx);

        using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(xlsx.ToArray());
        file.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
        content.Add(file, "files", "posicao.xlsx");
        content.Add(new StringContent(account!.Id.ToString()), "accountId");
        content.Add(new StringContent(nameof(FinancialDocumentType.InvestmentPosition)), "documentType");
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
