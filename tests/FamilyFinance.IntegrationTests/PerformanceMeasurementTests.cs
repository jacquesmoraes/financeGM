using System.Diagnostics;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FamilyFinance.Application.Contracts;
using FamilyFinance.Core.Enums;
using Xunit.Abstractions;

namespace FamilyFinance.IntegrationTests;

public sealed class PerformanceMeasurementTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;
    private readonly ITestOutputHelper _output;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public PerformanceMeasurementTests(ApiFactory factory, ITestOutputHelper output)
    {
        _factory = factory;
        _output = output;
    }

    public Task InitializeAsync() => _factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Budget_and_net_worth_are_measured_with_twenty_four_months()
    {
        var client = await AuthenticatedClientAsync();
        var institutions = await client.GetFromJsonAsync<List<InstitutionDto>>("/api/institutions", JsonOptions);
        var accountResponse = await client.PostAsJsonAsync("/api/accounts", new UpsertAccountRequest(
            institutions!.First(x => x.Code == "BB").Id,
            "Conta conjunta BB",
            AccountKind.Checking,
            AccountOwnership.Joint,
            null), JsonOptions);
        accountResponse.EnsureSuccessStatusCode();
        var account = await accountResponse.Content.ReadFromJsonAsync<AccountDto>(JsonOptions);

        var assetResponse = await client.PostAsJsonAsync("/api/net-worth/assets", new UpsertPatrimonialAssetRequest(
            "Imóvel sintético",
            PatrimonialAssetKind.RealEstate,
            null,
            true,
            200m,
            new DateOnly(2025, 1, 31),
            null), JsonOptions);
        assetResponse.EnsureSuccessStatusCode();
        var asset = await assetResponse.Content.ReadFromJsonAsync<PatrimonialAssetDto>(JsonOptions);

        var cursor = new DateOnly(2025, 1, 1);
        for (var index = 0; index < 24; index++)
        {
            var monthEnd = new DateOnly(cursor.Year, cursor.Month, DateTime.DaysInMonth(cursor.Year, cursor.Month));
            await ImportMonthAsync(client, account!.Id, cursor, monthEnd);
            if (index > 0)
            {
                (await client.PostAsJsonAsync($"/api/net-worth/assets/{asset!.Id}/valuations", new UpsertValuationRequest(
                    monthEnd,
                    200m + index,
                    "Avaliação sintética"), JsonOptions)).EnsureSuccessStatusCode();
            }

            cursor = cursor.AddMonths(1);
        }

        var budgetWatch = Stopwatch.StartNew();
        var budget = await client.GetAsync("/api/budget?competenceMonth=2026-12");
        budgetWatch.Stop();
        budget.EnsureSuccessStatusCode();

        var netWorthWatch = Stopwatch.StartNew();
        var netWorth = await client.GetAsync("/api/net-worth?asOf=2026-12-31");
        netWorthWatch.Stop();
        netWorth.EnsureSuccessStatusCode();

        _output.WriteLine($"budget_ms={budgetWatch.ElapsedMilliseconds}");
        _output.WriteLine($"net_worth_ms={netWorthWatch.ElapsedMilliseconds}");
    }

    private static async Task ImportMonthAsync(HttpClient client, Guid accountId, DateOnly start, DateOnly end)
    {
        using var content = new MultipartFormDataContent();
        var csv = $"""
            data;descricao;valor
            {start:dd/MM/yyyy};Saldo Anterior;100,00
            {start.AddDays(14):dd/MM/yyyy};Padaria;-10,50
            {start.AddDays(15):dd/MM/yyyy};Salario;1000,00
            {end:dd/MM/yyyy};Saldo Final;1089,50
            """;
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(csv));
        file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        content.Add(file, "files", $"extrato-{start:yyyy-MM}.csv");
        content.Add(new StringContent(accountId.ToString()), "accountId");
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
