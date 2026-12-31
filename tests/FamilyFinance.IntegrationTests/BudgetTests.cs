using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FamilyFinance.Application.Contracts;
using FamilyFinance.Core.Enums;

namespace FamilyFinance.IntegrationTests;

public sealed class BudgetTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public BudgetTests(ApiFactory factory)
    {
        _factory = factory;
    }

    public Task InitializeAsync() => _factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Budget_starts_without_invented_limits_and_tracks_realized_expenses()
    {
        var client = await AuthenticatedClientAsync();
        var empty = await client.GetFromJsonAsync<BudgetOverviewDto>("/api/budget?competenceMonth=2026-01", JsonOptions);
        Assert.NotNull(empty);
        Assert.False(empty!.HasBudget);
        Assert.Null(empty.FamilyExpenseLimit);
        Assert.Null(empty.MonthlyContributionTarget);
        Assert.Null(empty.AnnualContributionTarget);
        Assert.Equal(0m, empty.RealizedExpenses);

        await ImportJanuaryAsync(client);
        var categories = await client.GetFromJsonAsync<List<CategoryDto>>("/api/categories", JsonOptions);
        var food = categories!.First(x => x.Name == "Alimentação");

        var save = await client.PutAsJsonAsync("/api/budget", new UpsertBudgetRequest(
            "2026-01",
            200m,
            50m,
            600m,
            [new BudgetCategoryLimitInput(food.Id, 5m)]), JsonOptions);
        save.EnsureSuccessStatusCode();
        var saved = await save.Content.ReadFromJsonAsync<BudgetOverviewDto>(JsonOptions);

        Assert.True(saved!.HasBudget);
        Assert.Equal(200m, saved.FamilyExpenseLimit);
        Assert.Equal(10.50m, saved.RealizedExpenses);
        Assert.Equal(189.50m, saved.RemainingExpenses);
        Assert.Equal(5.3m, saved.ExpenseConsumedPercent);
        Assert.Contains(saved.Categories, x => x.CategoryId == food.Id && x.Planned == 5m);
        Assert.DoesNotContain(saved.OverBudgetCategories, x => x.CategoryId == food.Id);

        var over = await client.PutAsJsonAsync("/api/budget", new UpsertBudgetRequest(
            "2026-01",
            5m,
            50m,
            600m,
            [new BudgetCategoryLimitInput(food.Id, 5m)]), JsonOptions);
        var tightened = await over.Content.ReadFromJsonAsync<BudgetOverviewDto>(JsonOptions);
        Assert.True(tightened!.ExpensesOverBudget);
        Assert.Equal(-5.50m, tightened.RemainingExpenses);

        var report = await client.GetFromJsonAsync<FinancialReportDto>("/api/reports/monthly?year=2026&month=1", JsonOptions);
        Assert.True(report!.Budget.Available);
        Assert.Equal(5m, report.Budget.PlannedExpenses);
        Assert.Equal(10.50m, report.Budget.RealizedExpenses);
    }

    [Fact]
    public async Task Get_budget_does_not_create_limits()
    {
        var client = await AuthenticatedClientAsync();
        var first = await client.GetFromJsonAsync<BudgetOverviewDto>("/api/budget?competenceMonth=2026-03", JsonOptions);
        var second = await client.GetFromJsonAsync<BudgetOverviewDto>("/api/budget?competenceMonth=2026-03", JsonOptions);
        Assert.False(first!.HasBudget);
        Assert.False(second!.HasBudget);
        Assert.Null(second.FamilyExpenseLimit);
    }

    private async Task ImportJanuaryAsync(HttpClient client)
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
            15/01/2026;Padaria;-10,50
            16/01/2026;Salario;1000,00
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
