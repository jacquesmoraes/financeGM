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

public sealed class ReadWriteSeparationTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public ReadWriteSeparationTests(ApiFactory factory)
    {
        _factory = factory;
    }

    public Task InitializeAsync() => _factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Get_endpoints_do_not_rebuild_invoices_or_installment_plans()
    {
        var client = await AuthenticatedClientAsync();
        var card = await CreateCardAsync(client);
        var preview = await ImportInvoiceAsync(client, card.Id, """
            data;descricao;valor
            05/01/2026;LOJA ABC 1/3;-30,00
            15/01/2026;Padaria;-10,00
            """);
        (await client.PostAsync($"/api/imports/{preview.Id}/confirm", null)).EnsureSuccessStatusCode();

        var before = await SnapshotDerivedStateAsync();

        (await client.GetAsync("/api/dashboard?year=2026&month=1")).EnsureSuccessStatusCode();
        (await client.GetAsync("/api/expenses?competenceMonth=2026-01")).EnsureSuccessStatusCode();
        (await client.GetAsync("/api/transactions")).EnsureSuccessStatusCode();
        (await client.GetAsync("/api/cards")).EnsureSuccessStatusCode();
        (await client.GetAsync("/api/cards/installments")).EnsureSuccessStatusCode();
        (await client.GetAsync("/api/monthly-close?competenceMonth=2026-01")).EnsureSuccessStatusCode();
        (await client.GetAsync($"/api/imports/{preview.Id}")).EnsureSuccessStatusCode();
        (await client.GetAsync("/api/categories")).EnsureSuccessStatusCode();

        var after = await SnapshotDerivedStateAsync();
        Assert.Equal(before.InvoiceIds, after.InvoiceIds);
        Assert.Equal(before.InvoiceUpdatedAt, after.InvoiceUpdatedAt);
        Assert.Equal(before.PlanIds, after.PlanIds);
        Assert.Equal(before.InstallmentIds, after.InstallmentIds);
        Assert.Equal(before.TransactionCompetence, after.TransactionCompetence);
        Assert.Equal(before.TransactionUpdatedAt, after.TransactionUpdatedAt);
        Assert.Equal(before.ReconciliationCount, after.ReconciliationCount);
        Assert.Equal(before.CategoryCount, after.CategoryCount);
    }

    [Fact]
    public async Task Assigning_a_category_still_applies_the_same_merchant_to_uncategorized_siblings()
    {
        var client = await AuthenticatedClientAsync();
        var account = await CreateAccountAsync(client);
        var preview = await ImportStatementAsync(client, account.Id, """
            data;descricao;valor
            19/01/2026;ASSINATURA SERVICO;-20,00
            29/01/2026;ASSINATURA SERVICO;-20,00
            """);
        (await client.PostAsync($"/api/imports/{preview.Id}/confirm", null)).EnsureSuccessStatusCode();

        var pending = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions?pendingOnly=true", JsonOptions);
        Assert.Equal(2, pending!.Count);

        var categories = await client.GetFromJsonAsync<List<CategoryDto>>("/api/categories", JsonOptions);
        var categoryId = categories!.First(x => x.ParentId is not null).Id;
        var assigned = await client.PostAsJsonAsync(
            $"/api/transactions/{pending[0].Id}/category",
            new AssignCategoryRequest(categoryId, false),
            JsonOptions);
        assigned.EnsureSuccessStatusCode();

        var remaining = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions?pendingOnly=true", JsonOptions);
        Assert.Empty(remaining!);
        var all = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions", JsonOptions);
        Assert.All(all!, item => Assert.Equal(categoryId, item.CategoryId));
    }

    [Fact]
    public async Task Opening_monthly_close_does_not_create_reconciliation_suggestions()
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

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FamilyFinanceDbContext>();
            db.TransactionReconciliations.RemoveRange(await db.TransactionReconciliations.IgnoreQueryFilters().ToListAsync());
            await db.SaveChangesAsync();
        }

        (await client.GetAsync("/api/monthly-close?competenceMonth=2026-01")).EnsureSuccessStatusCode();

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FamilyFinanceDbContext>();
            Assert.Empty(await db.TransactionReconciliations.IgnoreQueryFilters().ToListAsync());
        }
    }

    private async Task<DerivedSnapshot> SnapshotDerivedStateAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<FamilyFinanceDbContext>();
        var invoices = await db.CreditCardInvoices.IgnoreQueryFilters().OrderBy(x => x.Id).ToListAsync();
        var plans = await db.InstallmentPlans.IgnoreQueryFilters().OrderBy(x => x.Id).ToListAsync();
        var installments = await db.Installments.IgnoreQueryFilters().OrderBy(x => x.Id).ToListAsync();
        var transactions = await db.Transactions.IgnoreQueryFilters().OrderBy(x => x.Id).ToListAsync();
        return new DerivedSnapshot(
            invoices.Select(x => x.Id).ToList(),
            invoices.Select(x => x.UpdatedAt).ToList(),
            plans.Select(x => x.Id).ToList(),
            installments.Select(x => x.Id).ToList(),
            transactions.Select(x => x.CompetenceMonth).ToList(),
            transactions.Select(x => x.UpdatedAt).ToList(),
            await db.TransactionReconciliations.IgnoreQueryFilters().CountAsync(),
            await db.Categories.IgnoreQueryFilters().CountAsync());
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

    private static async Task<AccountDto> CreateAccountAsync(HttpClient client, string name = "Conta conjunta BB")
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

    private sealed record DerivedSnapshot(
        IReadOnlyList<Guid> InvoiceIds,
        IReadOnlyList<DateTimeOffset> InvoiceUpdatedAt,
        IReadOnlyList<Guid> PlanIds,
        IReadOnlyList<Guid> InstallmentIds,
        IReadOnlyList<string> TransactionCompetence,
        IReadOnlyList<DateTimeOffset> TransactionUpdatedAt,
        int ReconciliationCount,
        int CategoryCount);
}
