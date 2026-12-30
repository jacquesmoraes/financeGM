using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FamilyFinance.Application.Contracts;
using FamilyFinance.Core.Enums;

namespace FamilyFinance.IntegrationTests;

public sealed class CardInvoiceTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public CardInvoiceTests(ApiFactory factory)
    {
        _factory = factory;
    }

    public Task InitializeAsync() => _factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Confirmed_invoice_sets_competence_and_projects_remaining_installments()
    {
        var client = await AuthenticatedClientAsync();
        var institutions = await client.GetFromJsonAsync<List<InstitutionDto>>("/api/institutions", JsonOptions);
        var members = await client.GetFromJsonAsync<List<MemberDto>>("/api/members", JsonOptions);
        var cardResponse = await client.PostAsJsonAsync("/api/credit-cards", new UpsertCreditCardRequest(
            institutions!.First(x => x.Code == "BRADESCO").Id,
            members![0].UserId,
            "Cartao teste",
            "1234",
            1000m,
            10,
            17), JsonOptions);
        cardResponse.EnsureSuccessStatusCode();
        var card = await cardResponse.Content.ReadFromJsonAsync<CreditCardDto>(JsonOptions);

        using var content = new MultipartFormDataContent();
        var csv = """
            data;descricao;valor
            05/01/2026;LOJA ABC 1/3;-30,00
            15/01/2026;Padaria;-10,00
            """;
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(csv));
        file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        content.Add(file, "files", "fatura.csv");
        content.Add(new StringContent(card!.Id.ToString()), "creditCardId");
        content.Add(new StringContent(nameof(FinancialDocumentType.CreditCardInvoice)), "documentType");

        var upload = await client.PostAsync("/api/imports", content);
        upload.EnsureSuccessStatusCode();
        var preview = await upload.Content.ReadFromJsonAsync<ImportPreviewDto>(JsonOptions);
        var confirm = await client.PostAsync($"/api/imports/{preview!.Id}/confirm", null);
        confirm.EnsureSuccessStatusCode();

        var january = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions?competenceMonth=2026-01", JsonOptions);
        var february = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions?competenceMonth=2026-02", JsonOptions);
        Assert.Contains(january!, x => x.OriginalDescription == "LOJA ABC 1/3");
        Assert.Contains(february!, x => x.OriginalDescription == "Padaria");

        var cards = await client.GetFromJsonAsync<List<CardOverviewDto>>("/api/cards", JsonOptions);
        var overview = Assert.Single(cards!);
        Assert.NotNull(overview.CurrentInvoice);
        Assert.Equal(60.00m, overview.FutureCommitment);
        Assert.Equal(2, overview.FutureInstallments.Count);

        var dashboard = await client.GetFromJsonAsync<DashboardDto>("/api/dashboard?year=2026&month=1", JsonOptions);
        Assert.Equal(60.00m, dashboard!.FutureCommitment);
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
