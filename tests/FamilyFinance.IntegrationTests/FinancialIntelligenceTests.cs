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

public sealed class FinancialIntelligenceTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public FinancialIntelligenceTests(ApiFactory factory)
    {
        _factory = factory;
    }

    public Task InitializeAsync() => _factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Generic_pix_stays_pending_and_does_not_count_as_income_or_expense()
    {
        var client = await AuthenticatedClientAsync();
        var account = await CreateAccountAsync(client, "Conta A");
        var preview = await ImportStatementAsync(client, account.Id, """
            data;descricao;valor
            10/01/2026;PIX ENVIADO;-150,00
            """);
        Assert.Equal(TransactionKind.Other, preview.Documents[0].Records.Single().Kind);
        (await client.PostAsync($"/api/imports/{preview.Id}/confirm", null)).EnsureSuccessStatusCode();

        var transactions = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions", JsonOptions);
        var item = Assert.Single(transactions!);
        Assert.Equal(TransactionKind.Other, item.Kind);
        Assert.Equal(TransactionKind.Expense, item.OriginalKind);
        Assert.Equal(ReviewStatus.Pending, item.ReviewStatus);

        var dashboard = await client.GetFromJsonAsync<DashboardDto>("/api/dashboard?year=2026&month=1", JsonOptions);
        Assert.Equal(0m, dashboard!.Income);
        Assert.Equal(0m, dashboard.Expenses);
        Assert.Contains(dashboard.IndicatorNotes, note => note.Contains("pendente", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Confirmed_invoice_payment_is_not_counted_twice_and_undo_restores_kind()
    {
        var client = await AuthenticatedClientAsync();
        var account = await CreateAccountAsync(client, "Conta A");
        var card = await CreateCardAsync(client);
        var statement = await ImportStatementAsync(client, account.Id, """
            data;descricao;valor
            12/01/2026;PAGAMENTO FATURA CARTAO;-200,00
            """);
        var invoice = await ImportInvoiceAsync(client, card.Id, """
            data;descricao;valor
            05/01/2026;Padaria;-10,50
            11/01/2026;Pagamento recebido;200,00
            """);
        (await client.PostAsync($"/api/imports/{statement.Id}/confirm", null)).EnsureSuccessStatusCode();
        (await client.PostAsync($"/api/imports/{invoice.Id}/confirm", null)).EnsureSuccessStatusCode();

        var dashboard = await client.GetFromJsonAsync<DashboardDto>("/api/dashboard?year=2026&month=1", JsonOptions);
        Assert.Equal(10.50m, dashboard!.Expenses);

        var suggestions = await client.PostAsync("/api/reconciliations/suggest", null);
        suggestions.EnsureSuccessStatusCode();
        var items = await suggestions.Content.ReadFromJsonAsync<List<ReconciliationDto>>(JsonOptions);
        var pair = Assert.Single(items!, x => x.Kind == ReconciliationKind.InvoicePayment && x.Status == ReconciliationStatus.Suggested);
        Assert.False(string.IsNullOrWhiteSpace(pair.LeftAccountName) && string.IsNullOrWhiteSpace(pair.RightCardName));

        var confirmed = await client.PostAsync($"/api/reconciliations/{pair.Id}/confirm", null);
        confirmed.EnsureSuccessStatusCode();
        var afterConfirm = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions", JsonOptions);
        Assert.All(afterConfirm!.Where(x => x.Amount == 200m), x => Assert.Equal(TransactionKind.InvoicePayment, x.Kind));

        var undone = await client.PostAsync($"/api/reconciliations/{pair.Id}/undo", null);
        undone.EnsureSuccessStatusCode();
        var afterUndo = await undone.Content.ReadFromJsonAsync<ReconciliationDto>(JsonOptions);
        Assert.Equal(ReconciliationStatus.Undone, afterUndo!.Status);
        var restored = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions", JsonOptions);
        Assert.All(restored!.Where(x => x.Amount == 200m), x => Assert.Equal(TransactionKind.InvoicePayment, x.Kind));
        dashboard = await client.GetFromJsonAsync<DashboardDto>("/api/dashboard?year=2026&month=1", JsonOptions);
        Assert.Equal(10.50m, dashboard!.Expenses);
    }

    [Fact]
    public async Task Undo_internal_transfer_restores_pending_review()
    {
        var client = await AuthenticatedClientAsync();
        var first = await CreateAccountAsync(client, "Conta A");
        var second = await CreateAccountAsync(client, "Conta B");
        var outgoing = await ImportStatementAsync(client, first.Id, """
            data;descricao;valor
            10/01/2026;PIX ENVIADO;-150,00
            """);
        var incoming = await ImportStatementAsync(client, second.Id, """
            data;descricao;valor
            10/01/2026;PIX RECEBIDO;150,00
            """);
        (await client.PostAsync($"/api/imports/{outgoing.Id}/confirm", null)).EnsureSuccessStatusCode();
        (await client.PostAsync($"/api/imports/{incoming.Id}/confirm", null)).EnsureSuccessStatusCode();

        var suggestions = await (await client.PostAsync("/api/reconciliations/suggest", null))
            .Content.ReadFromJsonAsync<List<ReconciliationDto>>(JsonOptions);
        var pair = Assert.Single(suggestions!, x => x.Status == ReconciliationStatus.Suggested);
        (await client.PostAsync($"/api/reconciliations/{pair.Id}/confirm", null)).EnsureSuccessStatusCode();
        (await client.PostAsync($"/api/reconciliations/{pair.Id}/undo", null)).EnsureSuccessStatusCode();

        var pending = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions?pendingOnly=true", JsonOptions);
        Assert.Equal(2, pending!.Count);
        Assert.All(pending, item => Assert.Equal(ReviewStatus.Pending, item.ReviewStatus));
        Assert.All(pending, item => Assert.Equal(TransactionKind.Other, item.Kind));
    }

    [Fact]
    public async Task Reverse_import_invalidates_reconciliation_and_keeps_history()
    {
        var client = await AuthenticatedClientAsync();
        var first = await CreateAccountAsync(client, "Conta A");
        var second = await CreateAccountAsync(client, "Conta B");
        var outgoing = await ImportStatementAsync(client, first.Id, """
            data;descricao;valor
            10/01/2026;PIX ENVIADO;-150,00
            """);
        var incoming = await ImportStatementAsync(client, second.Id, """
            data;descricao;valor
            10/01/2026;PIX RECEBIDO;150,00
            """);
        (await client.PostAsync($"/api/imports/{outgoing.Id}/confirm", null)).EnsureSuccessStatusCode();
        (await client.PostAsync($"/api/imports/{incoming.Id}/confirm", null)).EnsureSuccessStatusCode();

        var suggestions = await (await client.PostAsync("/api/reconciliations/suggest", null))
            .Content.ReadFromJsonAsync<List<ReconciliationDto>>(JsonOptions);
        var pair = Assert.Single(suggestions!, x => x.Status == ReconciliationStatus.Suggested);
        (await client.PostAsync($"/api/reconciliations/{pair.Id}/confirm", null)).EnsureSuccessStatusCode();

        (await client.PostAsync($"/api/imports/{outgoing.Id}/reverse", null)).EnsureSuccessStatusCode();

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<FamilyFinanceDbContext>();
        var stored = Assert.Single(await db.TransactionReconciliations.IgnoreQueryFilters().ToListAsync());
        Assert.Equal(ReconciliationStatus.Invalidated, stored.Status);
        var remaining = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions", JsonOptions);
        var counterpart = Assert.Single(remaining!);
        Assert.Equal(TransactionKind.Other, counterpart.Kind);
    }

    [Fact]
    public async Task Assigning_generic_pix_does_not_learn_the_same_description()
    {
        var client = await AuthenticatedClientAsync();
        var account = await CreateAccountAsync(client, "Conta A");
        var preview = await ImportStatementAsync(client, account.Id, """
            data;descricao;valor
            10/01/2026;PIX ENVIADO;-20,00
            11/01/2026;PIX ENVIADO;-30,00
            """);
        (await client.PostAsync($"/api/imports/{preview.Id}/confirm", null)).EnsureSuccessStatusCode();
        var pending = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions?pendingOnly=true", JsonOptions);
        Assert.Equal(2, pending!.Count);

        var categories = await client.GetFromJsonAsync<List<CategoryDto>>("/api/categories", JsonOptions);
        var categoryId = categories!.First(x => x.ParentId is not null).Id;
        (await client.PostAsJsonAsync(
            $"/api/transactions/{pending[0].Id}/category",
            new AssignCategoryRequest(categoryId, false),
            JsonOptions)).EnsureSuccessStatusCode();

        var remaining = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions?pendingOnly=true", JsonOptions);
        Assert.Contains(remaining!, x => x.Id == pending[0].Id);
        Assert.Contains(remaining!, x => x.CategoryId is null);
    }

    [Fact]
    public async Task Income_without_category_is_confirmed()
    {
        var client = await AuthenticatedClientAsync();
        var account = await CreateAccountAsync(client, "Conta A");
        var preview = await ImportStatementAsync(client, account.Id, """
            data;descricao;valor
            10/01/2026;CASHBACK SINTETICO;12,00
            """);
        var record = Assert.Single(preview.Documents[0].Records);
        Assert.Equal(TransactionKind.Income, record.Kind);
        Assert.False(record.NeedsCategoryReview);
        (await client.PostAsync($"/api/imports/{preview.Id}/confirm", null)).EnsureSuccessStatusCode();
        var item = Assert.Single((await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions", JsonOptions))!);
        Assert.Equal(ReviewStatus.Confirmed, item.ReviewStatus);
        Assert.Null(item.CategoryId);

        var pending = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions?pendingOnly=true", JsonOptions);
        Assert.Empty(pending!);

        var updated = await client.PostAsJsonAsync($"/api/transactions/{item.Id}/kind", new AssignKindRequest(TransactionKind.Expense), JsonOptions);
        updated.EnsureSuccessStatusCode();
        var expense = await updated.Content.ReadFromJsonAsync<TransactionDto>(JsonOptions);
        Assert.Equal(ReviewStatus.Pending, expense!.ReviewStatus);

        var restored = await client.PostAsJsonAsync($"/api/transactions/{item.Id}/kind", new AssignKindRequest(TransactionKind.Income), JsonOptions);
        restored.EnsureSuccessStatusCode();
        var income = await restored.Content.ReadFromJsonAsync<TransactionDto>(JsonOptions);
        Assert.Equal(TransactionKind.Income, income!.Kind);
        Assert.Equal(ReviewStatus.Confirmed, income.ReviewStatus);
        Assert.Null(income.CategoryId);
    }

    [Fact]
    public async Task Manual_kind_is_preserved_after_document_original_kind()
    {
        var client = await AuthenticatedClientAsync();
        var account = await CreateAccountAsync(client, "Conta A");
        var preview = await ImportStatementAsync(client, account.Id, """
            data;descricao;valor
            10/01/2026;PIX ENVIADO;-80,00
            """);
        (await client.PostAsync($"/api/imports/{preview.Id}/confirm", null)).EnsureSuccessStatusCode();
        var item = Assert.Single((await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions", JsonOptions))!);
        var updated = await client.PostAsJsonAsync($"/api/transactions/{item.Id}/kind", new AssignKindRequest(TransactionKind.Expense), JsonOptions);
        updated.EnsureSuccessStatusCode();
        var dto = await updated.Content.ReadFromJsonAsync<TransactionDto>(JsonOptions);
        Assert.Equal(TransactionKind.Expense, dto!.Kind);
        Assert.Equal(TransactionKind.Expense, dto.OriginalKind);

        var dashboard = await client.GetFromJsonAsync<DashboardDto>("/api/dashboard?year=2026&month=1", JsonOptions);
        Assert.Equal(80m, dashboard!.Expenses);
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
        return client;
    }

    private static async Task<AccountDto> CreateAccountAsync(HttpClient client, string name)
    {
        var institutions = await client.GetFromJsonAsync<List<InstitutionDto>>("/api/institutions", JsonOptions);
        var response = await client.PostAsJsonAsync("/api/accounts", new UpsertAccountRequest(
            institutions!.First(x => x.Code == "BB").Id,
            name,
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

    private static async Task<ImportPreviewDto> ImportStatementAsync(HttpClient client, Guid accountId, string csv)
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

    private static async Task<ImportPreviewDto> ImportInvoiceAsync(HttpClient client, Guid cardId, string csv)
    {
        using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(csv));
        file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        content.Add(file, "files", "fatura.csv");
        content.Add(new StringContent(cardId.ToString()), "creditCardId");
        content.Add(new StringContent(nameof(FinancialDocumentType.CreditCardInvoice)), "documentType");
        var upload = await client.PostAsync("/api/imports", content);
        upload.EnsureSuccessStatusCode();
        return (await upload.Content.ReadFromJsonAsync<ImportPreviewDto>(JsonOptions))!;
    }
}
