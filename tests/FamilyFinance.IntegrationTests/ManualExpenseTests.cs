using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FamilyFinance.Application.Contracts;
using FamilyFinance.Core.Enums;

namespace FamilyFinance.IntegrationTests;

public sealed class ManualExpenseTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public ManualExpenseTests(ApiFactory factory)
    {
        _factory = factory;
    }

    public Task InitializeAsync() => _factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Manual_account_and_card_expenses_use_the_expected_competence()
    {
        var client = await AuthenticatedClientAsync();
        var account = await CreateAccountAsync(client);
        var card = await CreateCardAsync(client);
        var category = await FirstCategoryAsync(client);

        var accountExpense = await CreateManualAsync(client, new CreateManualExpenseRequest(
            new DateOnly(2026, 1, 15),
            10.50m,
            account.Id,
            null,
            "Padaria da esquina",
            category.Id));
        Assert.True(accountExpense.IsManual);
        Assert.True(accountExpense.AwaitingStatement);
        Assert.Equal("Padaria da esquina", accountExpense.UserNote);
        Assert.Equal("2026-01", accountExpense.CompetenceMonth);
        Assert.Equal(category.Id, accountExpense.CategoryId);

        var cardExpense = await CreateManualAsync(client, new CreateManualExpenseRequest(
            new DateOnly(2026, 1, 15),
            32.10m,
            null,
            card.Id,
            "Mercado do cartão",
            category.Id));
        Assert.Equal("2026-02", cardExpense.CompetenceMonth);
        Assert.Equal(card.Id, cardExpense.CreditCardId);
    }

    [Fact]
    public async Task Preview_suggests_a_manual_match_even_when_the_description_differs()
    {
        var client = await AuthenticatedClientAsync();
        var account = await CreateAccountAsync(client);
        var category = await FirstCategoryAsync(client);
        var manual = await CreateManualAsync(client, new CreateManualExpenseRequest(
            new DateOnly(2026, 1, 15),
            10.50m,
            account.Id,
            null,
            "Padaria da esquina",
            category.Id));

        var preview = await UploadStatementAsync(client, account.Id, """
            data;descricao;valor
            16/01/2026;PADARIA CENTRO;-10,50
            """);
        var record = preview.Documents[0].Records.Single();
        Assert.Equal(ImportRecordStatus.Ready, record.Status);
        Assert.Contains(record.ManualMatchCandidates, x => x.Id == manual.Id);
        Assert.Equal(ManualMatchDecision.None, record.ManualMatchDecision);

        var blocked = await client.PostAsync($"/api/imports/{preview.Id}/confirm", null);
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
    }

    [Fact]
    public async Task Accepted_link_updates_the_manual_without_creating_another_transaction()
    {
        var client = await AuthenticatedClientAsync();
        var account = await CreateAccountAsync(client);
        var category = await FirstCategoryAsync(client);
        var manual = await CreateManualAsync(client, new CreateManualExpenseRequest(
            new DateOnly(2026, 1, 15),
            10.50m,
            account.Id,
            null,
            "Padaria da esquina",
            category.Id));

        var preview = await UploadStatementAsync(client, account.Id, """
            data;descricao;valor
            16/01/2026;PADARIA CENTRO;-10,50
            """);
        var record = preview.Documents[0].Records.Single();
        var linked = await AcceptMatchAsync(client, preview.Id, record.Id, manual.Id);
        Assert.Equal(ManualMatchDecision.Accepted, linked.Documents[0].Records.Single().ManualMatchDecision);

        var confirm = await client.PostAsync($"/api/imports/{preview.Id}/confirm", null);
        confirm.EnsureSuccessStatusCode();

        var transactions = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions", JsonOptions);
        var item = Assert.Single(transactions!);
        Assert.Equal(manual.Id, item.Id);
        Assert.Equal("PADARIA CENTRO", item.OriginalDescription);
        Assert.Equal("Padaria da esquina", item.UserNote);
        Assert.Equal(category.Id, item.CategoryId);
        Assert.False(item.AwaitingStatement);
        Assert.True(item.IsManual);
    }

    [Fact]
    public async Task Rejected_link_creates_the_statement_transaction_and_keeps_the_manual_waiting()
    {
        var client = await AuthenticatedClientAsync();
        var account = await CreateAccountAsync(client);
        var category = await FirstCategoryAsync(client);
        var manual = await CreateManualAsync(client, new CreateManualExpenseRequest(
            new DateOnly(2026, 1, 15),
            10.50m,
            account.Id,
            null,
            "Padaria da esquina",
            category.Id));

        var preview = await UploadStatementAsync(client, account.Id, """
            data;descricao;valor
            16/01/2026;PADARIA CENTRO;-10,50
            """);
        var record = preview.Documents[0].Records.Single();
        (await client.PatchAsJsonAsync(
            $"/api/imports/{preview.Id}/records/{record.Id}/manual-match",
            new UpdateImportManualMatchRequest(false),
            JsonOptions)).EnsureSuccessStatusCode();

        (await client.PostAsync($"/api/imports/{preview.Id}/confirm", null)).EnsureSuccessStatusCode();

        var transactions = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions", JsonOptions);
        Assert.Equal(2, transactions!.Count);
        Assert.Contains(transactions, x => x.Id == manual.Id && x.AwaitingStatement);
        Assert.Contains(transactions, x => x.OriginalDescription == "PADARIA CENTRO" && !x.IsManual);
    }

    [Fact]
    public async Task Reimport_after_the_link_does_not_duplicate_the_expense()
    {
        var client = await AuthenticatedClientAsync();
        var account = await CreateAccountAsync(client);
        var category = await FirstCategoryAsync(client);
        var manual = await CreateManualAsync(client, new CreateManualExpenseRequest(
            new DateOnly(2026, 1, 15),
            10.50m,
            account.Id,
            null,
            "Padaria da esquina",
            category.Id));

        var first = await UploadStatementAsync(client, account.Id, """
            data;descricao;valor
            16/01/2026;PADARIA CENTRO;-10,50
            """);
        await AcceptMatchAsync(client, first.Id, first.Documents[0].Records.Single().Id, manual.Id);
        (await client.PostAsync($"/api/imports/{first.Id}/confirm", null)).EnsureSuccessStatusCode();

        var second = await UploadStatementAsync(client, account.Id, """
            data;descricao;valor
            16/01/2026;PADARIA CENTRO;-10,50

            """);
        Assert.Equal(ImportRecordStatus.DuplicateSuspect, second.Documents[0].Records.Single().Status);
        Assert.False(second.Documents[0].Records.Single().IncludeOnConfirm);

        var confirm = await client.PostAsync($"/api/imports/{second.Id}/confirm", null);
        Assert.Equal(HttpStatusCode.Conflict, confirm.StatusCode);

        var transactions = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions", JsonOptions);
        Assert.Single(transactions!);
    }

    [Fact]
    public async Task Reverse_restores_the_manual_expense()
    {
        var client = await AuthenticatedClientAsync();
        var account = await CreateAccountAsync(client);
        var category = await FirstCategoryAsync(client);
        var manual = await CreateManualAsync(client, new CreateManualExpenseRequest(
            new DateOnly(2026, 1, 15),
            10.50m,
            account.Id,
            null,
            "Padaria da esquina",
            category.Id));

        var preview = await UploadStatementAsync(client, account.Id, """
            data;descricao;valor
            16/01/2026;PADARIA CENTRO;-10,50
            """);
        await AcceptMatchAsync(client, preview.Id, preview.Documents[0].Records.Single().Id, manual.Id);
        (await client.PostAsync($"/api/imports/{preview.Id}/confirm", null)).EnsureSuccessStatusCode();
        (await client.PostAsync($"/api/imports/{preview.Id}/reverse", null)).EnsureSuccessStatusCode();

        var transactions = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions", JsonOptions);
        var restored = Assert.Single(transactions!);
        Assert.Equal(manual.Id, restored.Id);
        Assert.True(restored.IsManual);
        Assert.True(restored.AwaitingStatement);
        Assert.Equal("Padaria da esquina", restored.OriginalDescription);
        Assert.Equal("Padaria da esquina", restored.UserNote);
        Assert.Equal(category.Id, restored.CategoryId);
        Assert.Null(restored.ImportBatchId);
    }

    [Fact]
    public async Task Closed_month_rejects_a_new_manual_expense()
    {
        var client = await AuthenticatedClientAsync();
        var account = await CreateAccountAsync(client);
        var category = await FirstCategoryAsync(client);
        var statement = await UploadStatementAsync(client, account.Id, """
            data;descricao;valor
            01/01/2026;Saldo Anterior;100,00
            15/01/2026;Padaria;-10,50
            31/01/2026;Saldo Final;89,50
            """);
        (await client.PostAsync($"/api/imports/{statement.Id}/confirm", null)).EnsureSuccessStatusCode();
        await CategorizePendingAsync(client, category.Id);
        (await client.PostAsJsonAsync("/api/monthly-close/2026-01/confirm-coverage", new ConfirmCoverageRequest(
            account.Id,
            null,
            FinancialDocumentType.BankStatement,
            CoverageConfirmationKind.PeriodConfirmed,
            "Extrato sintético conferido para janeiro."), JsonOptions)).EnsureSuccessStatusCode();
        (await client.PostAsync("/api/monthly-close/2026-01/close", null)).EnsureSuccessStatusCode();

        var blocked = await client.PostAsJsonAsync("/api/transactions", new CreateManualExpenseRequest(
            new DateOnly(2026, 1, 20),
            12.00m,
            account.Id,
            null,
            "Compra depois do fechamento",
            category.Id), JsonOptions);
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
    }

    [Fact]
    public async Task Monthly_close_warns_when_a_manual_expense_is_still_waiting()
    {
        var client = await AuthenticatedClientAsync();
        var account = await CreateAccountAsync(client);
        var category = await FirstCategoryAsync(client);
        await CreateManualAsync(client, new CreateManualExpenseRequest(
            new DateOnly(2026, 1, 15),
            10.50m,
            account.Id,
            null,
            "Padaria da esquina",
            category.Id));

        var close = await client.GetFromJsonAsync<MonthlyCloseDto>("/api/monthly-close?competenceMonth=2026-01", JsonOptions);
        Assert.Contains(close!.Notes, note => note.Contains("aguardando extrato", StringComparison.OrdinalIgnoreCase));
    }

    private static async Task<TransactionDto> CreateManualAsync(HttpClient client, CreateManualExpenseRequest request)
    {
        var response = await client.PostAsJsonAsync("/api/transactions", request, JsonOptions);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<TransactionDto>(JsonOptions))!;
    }

    private static async Task<ImportPreviewDto> AcceptMatchAsync(HttpClient client, Guid batchId, Guid recordId, Guid manualId)
    {
        var response = await client.PatchAsJsonAsync(
            $"/api/imports/{batchId}/records/{recordId}/manual-match",
            new UpdateImportManualMatchRequest(true, manualId),
            JsonOptions);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ImportPreviewDto>(JsonOptions))!;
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

    private static async Task<CreditCardDto> CreateCardAsync(HttpClient client)
    {
        var institutions = await client.GetFromJsonAsync<List<InstitutionDto>>("/api/institutions", JsonOptions);
        var members = await client.GetFromJsonAsync<List<MemberDto>>("/api/members", JsonOptions);
        var response = await client.PostAsJsonAsync("/api/credit-cards", new UpsertCreditCardRequest(
            institutions!.First(x => x.Code == "BRADESCO").Id,
            members![0].UserId,
            "Cartao teste",
            "1234",
            1000m,
            10,
            17), JsonOptions);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<CreditCardDto>(JsonOptions))!;
    }

    private static async Task<CategoryDto> FirstCategoryAsync(HttpClient client)
    {
        var categories = await client.GetFromJsonAsync<List<CategoryDto>>("/api/categories", JsonOptions);
        return categories!.First(x => x.Name == "Alimentação");
    }

    private static async Task CategorizePendingAsync(HttpClient client, Guid categoryId)
    {
        var pending = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions?pendingOnly=true", JsonOptions);
        foreach (var item in pending ?? [])
        {
            (await client.PostAsJsonAsync($"/api/transactions/{item.Id}/category", new AssignCategoryRequest(categoryId), JsonOptions))
                .EnsureSuccessStatusCode();
        }
    }

    private static async Task<ImportPreviewDto> UploadStatementAsync(HttpClient client, Guid accountId, string csv)
    {
        using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(csv));
        file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        content.Add(file, "files", "extrato.csv");
        content.Add(new StringContent(accountId.ToString()), "accountId");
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
