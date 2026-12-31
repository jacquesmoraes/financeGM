using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FamilyFinance.Application.Contracts;
using FamilyFinance.Core.Enums;

namespace FamilyFinance.IntegrationTests;

public sealed class GoalTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public GoalTests(ApiFactory factory)
    {
        _factory = factory;
    }

    public Task InitializeAsync() => _factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Empty_workspace_does_not_invent_goals()
    {
        var client = await AuthenticatedClientAsync();
        var overview = await client.GetFromJsonAsync<GoalOverviewDto>("/api/goals?year=2027&month=1", JsonOptions);
        Assert.NotNull(overview);
        Assert.False(overview!.HasGoals);
        Assert.Empty(overview.Goals);
        Assert.Equal(0, overview.ActiveCount);

        var report = await client.GetFromJsonAsync<FinancialReportDto>("/api/reports/monthly?year=2027&month=1", JsonOptions);
        Assert.False(report!.Goals.Available);
        Assert.Empty(report.Goals.Goals);
    }

    [Fact]
    public async Task Registered_goals_track_automatic_and_manual_progress_without_seeding_values()
    {
        var client = await AuthenticatedClientAsync();
        await ImportJanuaryAsync(client);

        var expenseGoal = await client.PostAsJsonAsync("/api/goals", new UpsertGoalRequest(
            "Teto sintético de despesas",
            GoalKind.Financial,
            GoalMetric.MonthlyExpenses,
            GoalStatus.Open,
            GoalRecurrence.None,
            2026,
            20m,
            new DateOnly(2026, 1, 31),
            null,
            null,
            true,
            null,
            true), JsonOptions);
        expenseGoal.EnsureSuccessStatusCode();

        var qualitative = await client.PostAsJsonAsync("/api/goals", new UpsertGoalRequest(
            "Revisão mensal sintética",
            GoalKind.Recurring,
            GoalMetric.Manual,
            GoalStatus.Open,
            GoalRecurrence.Monthly,
            2026,
            null,
            null,
            null,
            null,
            false,
            null,
            true), JsonOptions);
        qualitative.EnsureSuccessStatusCode();
        var qualitativeGoal = await qualitative.Content.ReadFromJsonAsync<GoalDto>(JsonOptions);

        var reserve = await client.PostAsJsonAsync("/api/goals", new UpsertGoalRequest(
            "Reserva sintética",
            GoalKind.Financial,
            GoalMetric.EmergencyReserve,
            GoalStatus.Open,
            GoalRecurrence.None,
            2026,
            500m,
            null,
            null,
            null,
            false,
            null,
            true), JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, reserve.StatusCode);

        var overview = await client.GetFromJsonAsync<GoalOverviewDto>("/api/goals?year=2026&month=1", JsonOptions);
        Assert.True(overview!.HasGoals);
        Assert.Equal(2, overview.Goals.Count);
        var expenses = overview.Goals.Single(x => x.Metric == GoalMetric.MonthlyExpenses);
        Assert.True(expenses.Automatic);
        Assert.True(expenses.HasSufficientData);
        Assert.Equal(10.50m, expenses.CurrentAmount);
        Assert.False(expenses.Met);
        Assert.Equal(GoalTrackingState.WithinTargetSoFar, expenses.TrackingState);
        Assert.Equal(52.5m, expenses.ProgressPercent);

        var february = await client.GetFromJsonAsync<GoalOverviewDto>("/api/goals?year=2026&month=2", JsonOptions);
        var februaryExpenses = february!.Goals.Single(x => x.Metric == GoalMetric.MonthlyExpenses);
        Assert.False(februaryExpenses.HasSufficientData);
        Assert.False(februaryExpenses.Met);
        Assert.Equal(GoalTrackingState.InsufficientData, februaryExpenses.TrackingState);
        Assert.Null(februaryExpenses.CurrentAmount);

        var progress = await client.PostAsJsonAsync($"/api/goals/{qualitativeGoal!.Id}/progress", new UpsertGoalProgressRequest(
            new DateOnly(2026, 1, 31),
            null,
            true,
            "Revisão sintética"), JsonOptions);
        progress.EnsureSuccessStatusCode();

        var after = await client.GetFromJsonAsync<GoalOverviewDto>("/api/goals?year=2026&month=1", JsonOptions);
        var recurring = after!.Goals.Single(x => x.Kind == GoalKind.Recurring);
        Assert.True(recurring.Met);
        Assert.Equal(100m, recurring.ProgressPercent);

        var report = await client.GetFromJsonAsync<FinancialReportDto>("/api/reports/monthly?year=2026&month=1", JsonOptions);
        Assert.True(report!.Goals.Available);
        Assert.Equal(2, report.Goals.ActiveCount);

        var again = await client.GetFromJsonAsync<GoalOverviewDto>("/api/goals?year=2026&month=1", JsonOptions);
        Assert.Equal(after.CompletedCount, again!.CompletedCount);
        Assert.Equal(after.Goals.Count, again.Goals.Count);
    }

    [Fact]
    public async Task Expense_goal_is_achieved_only_after_the_month_is_closed()
    {
        var client = await AuthenticatedClientAsync();
        await ImportJanuaryAsync(client);

        var created = await client.PostAsJsonAsync("/api/goals", new UpsertGoalRequest(
            "Teto sintético de despesas",
            GoalKind.Financial,
            GoalMetric.MonthlyExpenses,
            GoalStatus.Open,
            GoalRecurrence.None,
            2026,
            5m,
            new DateOnly(2026, 1, 31),
            null,
            null,
            true,
            null,
            true), JsonOptions);
        created.EnsureSuccessStatusCode();

        var exceeded = await client.GetFromJsonAsync<GoalOverviewDto>("/api/goals?year=2026&month=1", JsonOptions);
        var over = exceeded!.Goals.Single(x => x.Metric == GoalMetric.MonthlyExpenses);
        Assert.Equal(GoalTrackingState.Exceeded, over.TrackingState);
        Assert.False(over.Met);

        var within = await client.PutAsJsonAsync($"/api/goals/{over.Id}", new UpsertGoalRequest(
            "Teto sintético de despesas",
            GoalKind.Financial,
            GoalMetric.MonthlyExpenses,
            GoalStatus.Open,
            GoalRecurrence.None,
            2026,
            20m,
            new DateOnly(2026, 1, 31),
            null,
            null,
            true,
            null,
            true), JsonOptions);
        within.EnsureSuccessStatusCode();

        var openMonth = await client.GetFromJsonAsync<GoalOverviewDto>("/api/goals?year=2026&month=1", JsonOptions);
        var openGoal = openMonth!.Goals.Single(x => x.Metric == GoalMetric.MonthlyExpenses);
        Assert.Equal(GoalTrackingState.WithinTargetSoFar, openGoal.TrackingState);
        Assert.False(openGoal.Met);

        await ConfirmCategoriesAsync(client);
        var closed = await client.PostAsync("/api/monthly-close/2026-01/close", null);
        closed.EnsureSuccessStatusCode();

        var afterClose = await client.GetFromJsonAsync<GoalOverviewDto>("/api/goals?year=2026&month=1", JsonOptions);
        var achieved = afterClose!.Goals.Single(x => x.Metric == GoalMetric.MonthlyExpenses);
        Assert.Equal(GoalTrackingState.Achieved, achieved.TrackingState);
        Assert.True(achieved.Met);
    }

    [Fact]
    public async Task Manual_progress_after_january_does_not_change_the_january_report()
    {
        var client = await AuthenticatedClientAsync();
        var created = await client.PostAsJsonAsync("/api/goals", new UpsertGoalRequest(
            "Reserva sintética manual",
            GoalKind.Qualitative,
            GoalMetric.Manual,
            GoalStatus.Open,
            GoalRecurrence.None,
            2026,
            500m,
            null,
            null,
            null,
            false,
            null,
            true), JsonOptions);
        created.EnsureSuccessStatusCode();
        var goal = await created.Content.ReadFromJsonAsync<GoalDto>(JsonOptions);

        (await client.PostAsJsonAsync($"/api/goals/{goal!.Id}/progress", new UpsertGoalProgressRequest(
            new DateOnly(2026, 1, 31),
            200m,
            false,
            "Janeiro sintético"), JsonOptions)).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync($"/api/goals/{goal.Id}/progress", new UpsertGoalProgressRequest(
            new DateOnly(2026, 3, 31),
            450m,
            false,
            "Março sintético"), JsonOptions)).EnsureSuccessStatusCode();

        var january = await client.GetFromJsonAsync<GoalOverviewDto>("/api/goals?year=2026&month=1", JsonOptions);
        var march = await client.GetFromJsonAsync<GoalOverviewDto>("/api/goals?year=2026&month=3", JsonOptions);
        Assert.Equal(200m, january!.Goals.Single().CurrentAmount);
        Assert.Equal(450m, march!.Goals.Single().CurrentAmount);
        Assert.DoesNotContain(january.Goals.Single().ProgressEntries, x => x.ReferenceDate == new DateOnly(2026, 3, 31));
    }

    [Fact]
    public async Task Goals_require_authentication()
    {
        var client = _factory.CreateClient();
        var response = await client.GetAsync("/api/goals?year=2027&month=1");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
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
            01/01/2026;Saldo Anterior;100,00
            15/01/2026;Padaria;-10,50
            16/01/2026;Salario;1000,00
            31/01/2026;Saldo Final;1089,50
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
