using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FamilyFinance.Application.Contracts;
using FamilyFinance.Core.Enums;

namespace FamilyFinance.IntegrationTests;

public sealed class Stage4StabilizationTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public Stage4StabilizationTests(ApiFactory factory)
    {
        _factory = factory;
    }

    public Task InitializeAsync() => _factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Later_completion_does_not_change_january_count_status_or_report()
    {
        var client = await AuthenticatedClientAsync();
        var created = await client.PostAsJsonAsync("/api/goals", ManualGoal("Reserva sintética manual"), JsonOptions);
        created.EnsureSuccessStatusCode();
        var goal = await created.Content.ReadFromJsonAsync<GoalDto>(JsonOptions);

        (await client.PostAsJsonAsync($"/api/goals/{goal!.Id}/progress", new UpsertGoalProgressRequest(
            new DateOnly(2026, 1, 31),
            200m,
            false,
            "Janeiro sintético"), JsonOptions)).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync($"/api/goals/{goal.Id}/progress", new UpsertGoalProgressRequest(
            new DateOnly(2026, 3, 31),
            500m,
            true,
            "Março sintético"), JsonOptions)).EnsureSuccessStatusCode();

        var january = await client.GetFromJsonAsync<GoalOverviewDto>("/api/goals?year=2026&month=1", JsonOptions);
        var march = await client.GetFromJsonAsync<GoalOverviewDto>("/api/goals?year=2026&month=3", JsonOptions);
        var januaryGoal = january!.Goals.Single();
        var marchGoal = march!.Goals.Single();

        Assert.Equal(200m, januaryGoal.CurrentAmount);
        Assert.False(januaryGoal.Met);
        Assert.Equal(GoalStatus.InProgress, januaryGoal.Status);
        Assert.Equal(0, january.CompletedCount);
        Assert.Equal(500m, marchGoal.CurrentAmount);
        Assert.True(marchGoal.Met);
        Assert.Equal(GoalStatus.Completed, marchGoal.Status);
        Assert.Equal(1, march.CompletedCount);

        var januaryReport = await client.GetFromJsonAsync<FinancialReportDto>("/api/reports/monthly?year=2026&month=1", JsonOptions);
        Assert.Equal(0, januaryReport!.Goals.CompletedCount);
        Assert.False(januaryReport.Goals.Goals.Single().Met);
        var pdf = await client.GetAsync("/api/reports/monthly/pdf?year=2026&month=1");
        pdf.EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task Automatic_goal_rejects_manual_completion()
    {
        var client = await AuthenticatedClientAsync();
        var created = await client.PostAsJsonAsync("/api/goals", ExpenseGoal(GoalStatus.Open), JsonOptions);
        created.EnsureSuccessStatusCode();
        var goal = await created.Content.ReadFromJsonAsync<GoalDto>(JsonOptions);

        var completed = await client.PutAsJsonAsync($"/api/goals/{goal!.Id}", ExpenseGoal(GoalStatus.Completed), JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, completed.StatusCode);

        var progress = await client.PostAsJsonAsync($"/api/goals/{goal.Id}/progress", new UpsertGoalProgressRequest(
            new DateOnly(2026, 1, 31),
            null,
            true,
            "Conclusão manual indevida"), JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, progress.StatusCode);
    }

    [Fact]
    public async Task Expenses_comparison_uses_the_same_coverage_as_the_overview()
    {
        var client = await AuthenticatedClientAsync();
        var account = await CreateAccountAsync(client);
        await ImportAsync(client, account.Id, "janeiro-parcial.csv", """
            data;descricao;valor
            15/01/2026;Padaria;-10,50
            """);
        await ImportAsync(client, account.Id, "fevereiro.csv", """
            data;descricao;valor
            01/02/2026;Saldo Anterior;100,00
            10/02/2026;Padaria;-20,00
            28/02/2026;Saldo Final;80,00
            """);

        var dashboard = await client.GetFromJsonAsync<DashboardDto>("/api/dashboard?year=2026&month=2", JsonOptions);
        var expenses = await client.GetFromJsonAsync<ExpensesAnalysisDto>("/api/expenses?competenceMonth=2026-02", JsonOptions);
        Assert.False(dashboard!.Previous.PreviousHasCoverage);
        Assert.False(dashboard.Previous.IsComparable);
        Assert.False(expenses!.PreviousHasCoverage);
        Assert.Null(expenses.ChangePercent);
    }

    [Fact]
    public async Task Covered_month_without_movement_is_a_valid_expense_baseline()
    {
        var client = await AuthenticatedClientAsync();
        var account = await CreateAccountAsync(client);
        (await client.PostAsJsonAsync("/api/monthly-close/2026-01/confirm-coverage", new ConfirmCoverageRequest(
            account.Id,
            null,
            FinancialDocumentType.BankStatement,
            CoverageConfirmationKind.NoMovement,
            "Janeiro sintético sem movimento."), JsonOptions)).EnsureSuccessStatusCode();
        await ImportAsync(client, account.Id, "fevereiro.csv", """
            data;descricao;valor
            01/02/2026;Saldo Anterior;100,00
            10/02/2026;Padaria;-20,00
            28/02/2026;Saldo Final;80,00
            """);

        var expenses = await client.GetFromJsonAsync<ExpensesAnalysisDto>("/api/expenses?competenceMonth=2026-02", JsonOptions);
        Assert.True(expenses!.PreviousHasCoverage);
        Assert.Equal(0m, expenses.PreviousTotal);
        Assert.Equal(20.00m, expenses.Total);
    }

    [Fact]
    public async Task Annual_report_stays_partial_while_any_month_blocks_completion()
    {
        var client = await AuthenticatedClientAsync();
        var account = await CreateAccountAsync(client);
        await ImportAsync(client, account.Id, "janeiro.csv", """
            data;descricao;valor
            01/01/2026;Saldo Anterior;100,00
            15/01/2026;Padaria;-10,50
            16/01/2026;Salario;1000,00
            31/01/2026;Saldo Final;1089,50
            """);
        await ConfirmCategoriesAsync(client);

        var annual = await client.GetFromJsonAsync<FinancialReportDto>("/api/reports/annual?year=2026", JsonOptions);
        Assert.Contains(annual!.Notes, note => note.Contains("Meses que impedem conclusão", StringComparison.Ordinal));
        Assert.True(annual.IndicatorsPartial);
        var pdf = await client.GetAsync("/api/reports/annual/pdf?year=2026");
        pdf.EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task Annual_contribution_goal_shows_progress_during_the_year_and_closes_only_with_twelve_months()
    {
        var client = await AuthenticatedClientAsync();
        var account = await CreateAccountAsync(client);
        await ImportAsync(client, account.Id, "janeiro.csv", """
            data;descricao;valor
            01/01/2026;Saldo Anterior;100,00
            15/01/2026;Padaria;-10,50
            16/01/2026;Salario;1000,00
            31/01/2026;Saldo Final;1089,50
            """);

        var created = await client.PostAsJsonAsync("/api/goals", new UpsertGoalRequest(
            "Aporte anual sintético",
            GoalKind.Financial,
            GoalMetric.AnnualContributions,
            GoalStatus.Open,
            GoalRecurrence.None,
            2026,
            100m,
            new DateOnly(2026, 12, 31),
            null,
            null,
            true,
            null,
            true), JsonOptions);
        created.EnsureSuccessStatusCode();

        var january = await client.GetFromJsonAsync<GoalOverviewDto>("/api/goals?year=2026&month=1", JsonOptions);
        var annual = january!.Goals.Single(x => x.Metric == GoalMetric.AnnualContributions);
        Assert.True(annual.HasSufficientData);
        Assert.NotNull(annual.CurrentAmount);
        Assert.False(annual.Met);
        Assert.NotEqual(GoalTrackingState.Achieved, annual.TrackingState);
        Assert.NotEqual(GoalStatus.Completed, annual.Status);
    }

    [Fact]
    public async Task Closed_month_below_the_contribution_minimum_is_not_labeled_so_far()
    {
        var client = await AuthenticatedClientAsync();
        var account = await CreateAccountAsync(client);
        await ImportAsync(client, account.Id, "janeiro.csv", """
            data;descricao;valor
            01/01/2026;Saldo Anterior;100,00
            15/01/2026;Padaria;-10,50
            16/01/2026;Salario;1000,00
            31/01/2026;Saldo Final;1089,50
            """);
        var created = await client.PostAsJsonAsync("/api/goals", new UpsertGoalRequest(
            "Aporte mensal sintético",
            GoalKind.Financial,
            GoalMetric.MonthlyContributions,
            GoalStatus.Open,
            GoalRecurrence.None,
            2026,
            500m,
            new DateOnly(2026, 1, 31),
            null,
            null,
            true,
            null,
            true), JsonOptions);
        created.EnsureSuccessStatusCode();
        await ConfirmCategoriesAsync(client);
        (await client.PostAsync("/api/monthly-close/2026-01/close", null)).EnsureSuccessStatusCode();

        var overview = await client.GetFromJsonAsync<GoalOverviewDto>("/api/goals?year=2026&month=1", JsonOptions);
        var goal = overview!.Goals.Single(x => x.Metric == GoalMetric.MonthlyContributions);
        Assert.Equal(GoalTrackingState.BelowTarget, goal.TrackingState);
        Assert.False(goal.Met);
        Assert.DoesNotContain("até o momento", goal.ProgressNote, StringComparison.OrdinalIgnoreCase);

        var budget = await client.PutAsJsonAsync("/api/budget", new UpsertBudgetRequest(
            "2026-01",
            100m,
            0m,
            0m,
            []), JsonOptions);
        budget.EnsureSuccessStatusCode();
        var saved = await budget.Content.ReadFromJsonAsync<BudgetOverviewDto>(JsonOptions);
        Assert.True(saved!.MonthClosed);
        Assert.False(saved.YearClosed);
    }

    private static UpsertGoalRequest ManualGoal(string name) =>
        new(name, GoalKind.Qualitative, GoalMetric.Manual, GoalStatus.Open, GoalRecurrence.None, 2026, 500m, null, null, null, false, null, true);

    private static UpsertGoalRequest ExpenseGoal(GoalStatus status) =>
        new("Teto sintético de despesas", GoalKind.Financial, GoalMetric.MonthlyExpenses, status, GoalRecurrence.None, 2026, 20m, new DateOnly(2026, 1, 31), null, null, true, null, true);

    private static async Task ConfirmCategoriesAsync(HttpClient client)
    {
        var pending = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions?pendingOnly=true", JsonOptions);
        var categories = await client.GetFromJsonAsync<List<CategoryDto>>("/api/categories", JsonOptions);
        var categoryId = categories!.First(x => x.ParentId is not null).Id;
        foreach (var item in pending ?? [])
        {
            (await client.PostAsJsonAsync($"/api/transactions/{item.Id}/category", new AssignCategoryRequest(categoryId, false), JsonOptions)).EnsureSuccessStatusCode();
        }
    }

    private static async Task<AccountDto> CreateAccountAsync(HttpClient client)
    {
        var institutions = await client.GetFromJsonAsync<List<InstitutionDto>>("/api/institutions", JsonOptions);
        var response = await client.PostAsJsonAsync("/api/accounts", new UpsertAccountRequest(
            institutions!.First(x => x.Code == "BB").Id,
            "Conta conjunta BB",
            AccountKind.Checking,
            AccountOwnership.Joint,
            null), JsonOptions);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<AccountDto>(JsonOptions))!;
    }

    private static async Task ImportAsync(HttpClient client, Guid accountId, string fileName, string csv)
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
