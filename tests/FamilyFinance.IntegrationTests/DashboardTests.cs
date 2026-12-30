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
        Assert.Equal(1000.00m, dashboard.Income);
        Assert.Equal(10.50m, dashboard.Expenses);
        Assert.Equal(989.50m, dashboard.Result);
        Assert.Equal(2, dashboard.TransactionCount);
        Assert.Contains(dashboard.Monthly, x => x.Year == 2026 && x.Month == 1 && x.Income == 1000.00m && x.Expenses == 10.50m);

        var expenses = await client.GetFromJsonAsync<ExpensesAnalysisDto>("/api/expenses?competenceMonth=2026-01", JsonOptions);
        Assert.Equal(10.50m, expenses!.Total);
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
