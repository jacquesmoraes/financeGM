using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FamilyFinance.Application.Contracts;
using FamilyFinance.Core.Enums;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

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
        Assert.True(overview.CurrentInvoiceMissing);
        Assert.Null(overview.CurrentInvoice);
        Assert.Contains(overview.PreviousInvoices, invoice => invoice.CompetenceMonth == "2026-01");
        Assert.Equal(60.00m, overview.FutureCommitment);
        Assert.Equal(2, overview.FutureInstallments.Count);
        Assert.True(overview.AvailableLimitIsEstimate);
        Assert.Equal(1000m, overview.ContractedLimit);
        Assert.Null(overview.DeclaredAvailableLimit);

        var dashboard = await client.GetFromJsonAsync<DashboardDto>("/api/dashboard?year=2026&month=1", JsonOptions);
        Assert.Equal(60.00m, dashboard!.FutureCommitment);
    }

    [Fact]
    public async Task Invoice_installment_keeps_purchase_date_and_uses_invoice_competence()
    {
        var client = await AuthenticatedClientAsync();
        var institutions = await client.GetFromJsonAsync<List<InstitutionDto>>("/api/institutions", JsonOptions);
        var members = await client.GetFromJsonAsync<List<MemberDto>>("/api/members", JsonOptions);
        var cardResponse = await client.PostAsJsonAsync("/api/credit-cards", new UpsertCreditCardRequest(
            institutions!.First(x => x.Code == "BRADESCO").Id,
            members![0].UserId,
            "Cartao amex teste",
            "1234",
            1000m,
            null,
            null), JsonOptions);
        cardResponse.EnsureSuccessStatusCode();
        var card = await cardResponse.Content.ReadFromJsonAsync<CreditCardDto>(JsonOptions);

        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        var page = builder.AddPage(PageSize.A4);
        page.AddText("Banco Bradesco American Express", 12, new PdfPoint(40, 800), font);
        page.AddText("Vencimento 10/12/2026", 12, new PdfPoint(40, 780), font);
        page.AddText("Lancamentos", 12, new PdfPoint(40, 740), font);
        page.AddText("Historico de Lancamentos", 12, new PdfPoint(40, 720), font);
        page.AddText("18/07 LOJA CENTRO 05/05 BAIRRO 30,00", 12, new PdfPoint(40, 700), font);
        page.AddText("19/11 ASSINATURA SERVICO 20,00", 12, new PdfPoint(40, 680), font);
        page.AddText("Total da fatura em Real 50,00", 12, new PdfPoint(40, 640), font);

        using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(builder.Build());
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        content.Add(file, "files", "fatura-amex.pdf");
        content.Add(new StringContent(card!.Id.ToString()), "creditCardId");
        content.Add(new StringContent(nameof(FinancialDocumentType.CreditCardInvoice)), "documentType");

        var upload = await client.PostAsync("/api/imports", content);
        upload.EnsureSuccessStatusCode();
        var preview = await upload.Content.ReadFromJsonAsync<ImportPreviewDto>(JsonOptions);
        var installment = Assert.Single(preview!.Documents[0].Records, x => x.OriginalDescription.Contains("05/05", StringComparison.Ordinal));
        Assert.Equal(new DateOnly(2026, 7, 18), installment.TransactionDate);
        Assert.Equal("2026-12", installment.CompetenceMonth);
        Assert.Equal(ImportRecordStatus.Ready, installment.Status);

        (await client.PostAsync($"/api/imports/{preview.Id}/confirm", null)).EnsureSuccessStatusCode();

        var december = await client.GetFromJsonAsync<List<TransactionDto>>(
            "/api/transactions?competenceMonth=2026-12",
            JsonOptions);
        var stored = Assert.Single(december!, x => x.OriginalDescription.Contains("05/05", StringComparison.Ordinal));
        Assert.Equal(new DateOnly(2026, 7, 18), stored.TransactionDate);
        Assert.Equal("2026-12", stored.CompetenceMonth);

        var decemberDates = await client.GetFromJsonAsync<List<TransactionDto>>(
            "/api/transactions?from=2026-12-01&to=2026-12-31",
            JsonOptions);
        Assert.DoesNotContain(decemberDates!, x => x.OriginalDescription.Contains("05/05", StringComparison.Ordinal));

        var julyDates = await client.GetFromJsonAsync<List<TransactionDto>>(
            "/api/transactions?from=2026-07-01&to=2026-07-31",
            JsonOptions);
        Assert.Contains(julyDates!, x => x.OriginalDescription.Contains("05/05", StringComparison.Ordinal));

        var cards = await client.GetFromJsonAsync<List<CardOverviewDto>>("/api/cards", JsonOptions);
        var overview = Assert.Single(cards!);
        Assert.Empty(overview.FutureInstallments);
        Assert.Contains(overview.PreviousInvoices.Concat(overview.CurrentInvoice is null ? [] : [overview.CurrentInvoice]),
            invoice => invoice.CompetenceMonth == "2026-12");
    }

    [Fact]
    public async Task Payment_on_later_invoice_settles_previous_unpaid_invoice()
    {
        var client = await AuthenticatedClientAsync();
        var card = await CreateCardAsync(client);

        await ImportInvoiceAsync(client, card.Id, """
            data;descricao;valor
            05/11/2026;LOJA NOVEMBRO;-100,00
            """);
        await ImportInvoiceAsync(client, card.Id, """
            data;descricao;valor
            10/12/2026;PAGAMENTO FATURA;100,00
            08/12/2026;PADARIA;-40,00
            """);

        var cards = await client.GetFromJsonAsync<List<CardOverviewDto>>("/api/cards", JsonOptions);
        var overview = Assert.Single(cards!);
        var november = Assert.Single(overview.PreviousInvoices.Concat(overview.CurrentInvoice is null ? [] : [overview.CurrentInvoice]),
            invoice => invoice.CompetenceMonth == "2026-11");
        var december = Assert.Single(overview.PreviousInvoices.Concat(overview.CurrentInvoice is null ? [] : [overview.CurrentInvoice]),
            invoice => invoice.CompetenceMonth == "2026-12");

        Assert.Equal(100.00m, november.PaidAmount);
        Assert.Equal(0.00m, november.OpenAmount);
        Assert.Equal(InvoiceStatus.Paid, november.Status);
        Assert.Equal(0.00m, december.PaidAmount);
        Assert.Equal(40.00m, december.OpenAmount);
    }

    [Fact]
    public async Task Partial_payment_keeps_remaining_open_amount()
    {
        var client = await AuthenticatedClientAsync();
        var card = await CreateCardAsync(client);
        await ImportInvoiceAsync(client, card.Id, """
            data;descricao;valor
            15/12/2026;LOJA ATUAL;-100,00
            20/12/2026;PAGAMENTO FATURA;40,00
            """);

        var cards = await client.GetFromJsonAsync<List<CardOverviewDto>>("/api/cards", JsonOptions);
        var overview = Assert.Single(cards!);
        var invoice = overview.CurrentInvoice
            ?? Assert.Single(overview.PreviousInvoices, x => x.CompetenceMonth == "2027-01");
        Assert.Equal(100.00m, invoice.TotalAmount);
        Assert.Equal(40.00m, invoice.PaidAmount);
        Assert.Equal(60.00m, invoice.OpenAmount);
        Assert.Equal(InvoiceStatus.PartiallyPaid, invoice.Status);
        Assert.Equal(940.00m, overview.AvailableLimit);
    }

    [Fact]
    public async Task Independent_installment_purchases_keep_separate_plans()
    {
        var client = await AuthenticatedClientAsync();
        var card = await CreateCardAsync(client);
        await ImportInvoiceAsync(client, card.Id, """
            data;descricao;valor
            05/01/2026;LOJA ABC 1/3;-30,00
            08/01/2026;LOJA ABC 1/3;-30,00
            """);

        var cards = await client.GetFromJsonAsync<List<CardOverviewDto>>("/api/cards", JsonOptions);
        var overview = Assert.Single(cards!);
        Assert.Equal(4, overview.FutureInstallments.Count);
        Assert.Equal(120.00m, overview.FutureCommitment);
    }

    [Fact]
    public async Task Changing_closing_day_does_not_rewrite_historical_competence()
    {
        var client = await AuthenticatedClientAsync();
        var institutions = await client.GetFromJsonAsync<List<InstitutionDto>>("/api/institutions", JsonOptions);
        var members = await client.GetFromJsonAsync<List<MemberDto>>("/api/members", JsonOptions);
        var card = await CreateCardAsync(client);
        await ImportInvoiceAsync(client, card.Id, """
            data;descricao;valor
            15/01/2026;LOJA FEVEREIRO;-25,00
            """);

        var update = await client.PutAsJsonAsync($"/api/credit-cards/{card.Id}", new UpsertCreditCardRequest(
            institutions!.First(x => x.Code == "BRADESCO").Id,
            members![0].UserId,
            "Cartao teste",
            "1234",
            1000m,
            20,
            27), JsonOptions);
        update.EnsureSuccessStatusCode();

        var february = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions?competenceMonth=2026-02", JsonOptions);
        Assert.Contains(february!, x => x.OriginalDescription == "LOJA FEVEREIRO" && x.CompetenceMonth == "2026-02");

        var cards = await client.GetFromJsonAsync<List<CardOverviewDto>>("/api/cards", JsonOptions);
        var overview = Assert.Single(cards!);
        Assert.Contains(overview.PreviousInvoices, invoice => invoice.CompetenceMonth == "2026-02" && invoice.ClosingDate == new DateOnly(2026, 2, 10));
    }

    private async Task<CreditCardDto> CreateCardAsync(HttpClient client)
    {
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
        return (await cardResponse.Content.ReadFromJsonAsync<CreditCardDto>(JsonOptions))!;
    }

    private static async Task ImportInvoiceAsync(HttpClient client, Guid cardId, string csv)
    {
        using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(csv));
        file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        content.Add(file, "files", "fatura.csv");
        content.Add(new StringContent(cardId.ToString()), "creditCardId");
        content.Add(new StringContent(nameof(FinancialDocumentType.CreditCardInvoice)), "documentType");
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
