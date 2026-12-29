using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FamilyFinance.Application.Contracts;
using FamilyFinance.Core.Enums;

namespace FamilyFinance.IntegrationTests;

public sealed class ImportTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public ImportTests(ApiFactory factory)
    {
        _factory = factory;
    }

    public Task InitializeAsync() => _factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Csv_preview_confirm_and_reverse_work()
    {
        var client = await AuthenticatedClientAsync();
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
        Assert.Equal(HttpStatusCode.OK, upload.StatusCode);
        var preview = await upload.Content.ReadFromJsonAsync<ImportPreviewDto>(JsonOptions);
        Assert.NotNull(preview);
        Assert.Equal(ImportBatchStatus.Preview, preview!.Status);
        Assert.Equal(2, preview.Summary.Found);
        Assert.Equal(TransactionKind.Expense, preview.Documents[0].Records.Single(x => x.OriginalDescription == "Padaria").Kind);
        Assert.Equal(TransactionKind.Income, preview.Documents[0].Records.Single(x => x.OriginalDescription == "Salario").Kind);
        Assert.Equal(10.50m, preview.Summary.ExpenseTotal);
        Assert.Equal(1000.00m, preview.Summary.IncomeTotal);
        Assert.Equal(0m, preview.Summary.PendingTotal);
        Assert.True(preview.Summary.PendingReview >= 1);

        var categories = await client.GetFromJsonAsync<List<CategoryDto>>("/api/categories", JsonOptions);
        Assert.Contains(categories!, x => x.Name == "Alimentação");

        var confirm = await client.PostAsync($"/api/imports/{preview.Id}/confirm", null);
        Assert.Equal(HttpStatusCode.OK, confirm.StatusCode);

        var transactions = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions", JsonOptions);
        Assert.Equal(2, transactions!.Count);

        var reverse = await client.PostAsync($"/api/imports/{preview.Id}/reverse", null);
        Assert.Equal(HttpStatusCode.OK, reverse.StatusCode);
        transactions = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions", JsonOptions);
        Assert.Empty(transactions!);
    }

    [Fact]
    public async Task Seeded_rule_categorizes_known_merchant_on_preview()
    {
        var client = await AuthenticatedClientAsync();
        var institutions = await client.GetFromJsonAsync<List<InstitutionDto>>("/api/institutions", JsonOptions);
        var accountResponse = await client.PostAsJsonAsync("/api/accounts", new UpsertAccountRequest(
            institutions!.First(x => x.Code == "BB").Id,
            "Conta conjunta BB",
            AccountKind.Checking,
            AccountOwnership.Joint,
            null), JsonOptions);
        var account = await accountResponse.Content.ReadFromJsonAsync<AccountDto>(JsonOptions);

        using var content = new MultipartFormDataContent();
        var csv = "data;descricao;valor\n15/01/2026;SMART MERCADO;-32,10\n";
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(csv));
        file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        content.Add(file, "files", "extrato.csv");
        content.Add(new StringContent(account!.Id.ToString()), "accountId");

        var upload = await client.PostAsync("/api/imports", content);
        var preview = await upload.Content.ReadFromJsonAsync<ImportPreviewDto>(JsonOptions);
        var record = preview!.Documents[0].Records.Single();
        Assert.NotNull(record.CategoryId);
        Assert.False(record.NeedsCategoryReview);
        Assert.Equal(CategorizationSource.UserRule, record.CategorizationSource);
    }

    [Fact]
    public async Task Import_without_target_cannot_be_confirmed()
    {
        var client = await AuthenticatedClientAsync();
        using var content = new MultipartFormDataContent();
        var csv = "data;descricao;valor\n15/01/2026;Padaria;-10,50\n";
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(csv));
        file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        content.Add(file, "files", "extrato.csv");

        var upload = await client.PostAsync("/api/imports", content);
        var preview = await upload.Content.ReadFromJsonAsync<ImportPreviewDto>(JsonOptions);
        var confirm = await client.PostAsync($"/api/imports/{preview!.Id}/confirm", null);
        Assert.Equal(HttpStatusCode.Conflict, confirm.StatusCode);
    }

    [Fact]
    public async Task Transactions_are_isolated_by_workspace()
    {
        var client = await AuthenticatedClientAsync();
        var transactions = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions", JsonOptions);
        Assert.Empty(transactions!);

        client.DefaultRequestHeaders.Remove("X-Workspace-Id");
        client.DefaultRequestHeaders.Add("X-Workspace-Id", Guid.NewGuid().ToString());
        var forbidden = await client.GetAsync("/api/transactions");
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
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
