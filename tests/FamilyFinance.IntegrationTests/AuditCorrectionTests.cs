using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FamilyFinance.Application.Contracts;
using FamilyFinance.Core.Enums;

namespace FamilyFinance.IntegrationTests;

public sealed class AuditCorrectionTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public AuditCorrectionTests(ApiFactory factory)
    {
        _factory = factory;
    }

    public Task InitializeAsync() => _factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Assigning_refund_rebuilds_the_invoice_total()
    {
        var client = await AuthenticatedClientAsync();
        var card = await CreateCardAsync(client);
        await ImportInvoiceAsync(client, card.Id, """
            data;descricao;valor
            05/12/2026;LOJA CENTRO;-50,00
            """);

        var before = Assert.Single((await client.GetFromJsonAsync<List<CardOverviewDto>>("/api/cards", JsonOptions))!);
        var invoice = before.CurrentInvoice ?? Assert.Single(before.PreviousInvoices);
        Assert.Equal(50.00m, invoice.TotalAmount);

        var purchase = Assert.Single((await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions", JsonOptions))!);
        (await client.PostAsJsonAsync($"/api/transactions/{purchase.Id}/kind", new AssignKindRequest(TransactionKind.Refund), JsonOptions))
            .EnsureSuccessStatusCode();

        var after = Assert.Single((await client.GetFromJsonAsync<List<CardOverviewDto>>("/api/cards", JsonOptions))!);
        var rebuilt = after.CurrentInvoice ?? Assert.Single(after.PreviousInvoices);
        Assert.Equal(-50.00m, rebuilt.TotalAmount);
    }

    [Fact]
    public async Task Overpayment_does_not_exceed_the_invoice_open_balance()
    {
        var client = await AuthenticatedClientAsync();
        var card = await CreateCardAsync(client);
        await ImportInvoiceAsync(client, card.Id, """
            data;descricao;valor
            05/12/2026;LOJA CENTRO;-100,00
            12/12/2026;PAGAMENTO FATURA;150,00
            """);

        var overview = Assert.Single((await client.GetFromJsonAsync<List<CardOverviewDto>>("/api/cards", JsonOptions))!);
        var invoice = Assert.Single(
            overview.PreviousInvoices.Concat(overview.CurrentInvoice is null ? [] : [overview.CurrentInvoice]),
            item => item.TotalAmount == 100.00m);
        Assert.Equal(100.00m, invoice.PaidAmount);
        Assert.Equal(0.00m, invoice.OpenAmount);

        var detail = await client.GetFromJsonAsync<CreditCardInvoiceDto>($"/api/cards/invoices/{invoice.Id}", JsonOptions);
        var leftover = Assert.Single(detail!.UnallocatedPayments);
        Assert.Equal(150.00m, leftover.OriginalAmount);
        Assert.Equal(100.00m, leftover.AllocatedToInvoice);
        Assert.Equal(50.00m, leftover.UnallocatedRemainder);
        var applied = Assert.Single(detail.Payments);
        Assert.Equal(150.00m, applied.OriginalAmount);
        Assert.Equal(100.00m, applied.AllocatedToInvoice);
        Assert.Equal(50.00m, applied.UnallocatedRemainder);
    }

    [Fact]
    public async Task Partial_reconciliation_does_not_reclassify_the_whole_bank_payment()
    {
        var client = await AuthenticatedClientAsync();
        var account = await CreateAccountAsync(client, "BB", "Conta BB", AccountKind.Checking);
        var card = await CreateCardAsync(client);
        await ImportStatementAsync(client, account.Id, """
            data;descricao;valor
            12/01/2026;PAGAMENTO FATURA CARTAO;-200,00
            """);
        await ImportInvoiceAsync(client, card.Id, """
            data;descricao;valor
            05/01/2026;LOJA CENTRO;-150,00
            11/01/2026;Pagamento recebido;150,00
            """);

        var transactions = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions", JsonOptions);
        var bank = Assert.Single(transactions!, x => x.AccountId == account.Id);
        var cardPayment = Assert.Single(transactions!, x => x.CreditCardId == card.Id && x.Kind == TransactionKind.InvoicePayment);
        var manual = await client.PostAsJsonAsync("/api/reconciliations/manual", new
        {
            leftTransactionId = bank.Id,
            rightTransactionId = cardPayment.Id,
            kind = ReconciliationKind.InvoicePayment,
            amount = 150.00m
        }, JsonOptions);
        manual.EnsureSuccessStatusCode();

        var after = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions", JsonOptions);
        var bankAfter = Assert.Single(after!, x => x.Id == bank.Id);
        Assert.Equal(TransactionKind.Other, bankAfter.Kind);
        Assert.Equal(ReviewStatus.Pending, bankAfter.ReviewStatus);
        Assert.Equal(TransactionKind.InvoicePayment, Assert.Single(after!, x => x.Id == cardPayment.Id).Kind);

        var dashboard = await client.GetFromJsonAsync<DashboardDto>("/api/dashboard?year=2026&month=1", JsonOptions);
        Assert.Equal(150.00m, dashboard!.Expenses);
    }

    [Fact]
    public async Task Undoing_one_partial_link_keeps_the_other_and_returns_the_residual_to_review()
    {
        var client = await AuthenticatedClientAsync();
        var account = await CreateAccountAsync(client, "BB", "Conta BB", AccountKind.Checking);
        var firstCard = await CreateCardAsync(client);
        var secondCard = await CreateSecondCardAsync(client);
        await ImportStatementAsync(client, account.Id, """
            data;descricao;valor
            12/01/2026;PAGAMENTO FATURA CARTAO;-200,00
            """);
        await ImportInvoiceAsync(client, firstCard.Id, """
            data;descricao;valor
            05/01/2026;LOJA CENTRO;-150,00
            11/01/2026;Pagamento recebido;150,00
            """);
        await ImportInvoiceAsync(client, secondCard.Id, """
            data;descricao;valor
            06/01/2026;LOJA BAIRRO;-50,00
            12/01/2026;Pagamento recebido;50,00
            """);

        var transactions = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions", JsonOptions);
        var bank = Assert.Single(transactions!, x => x.AccountId == account.Id);
        var firstPayment = Assert.Single(transactions!, x => x.CreditCardId == firstCard.Id && x.Amount == 150.00m && x.Direction == CashDirection.Inflow);
        var secondPayment = Assert.Single(transactions!, x => x.CreditCardId == secondCard.Id && x.Amount == 50.00m && x.Direction == CashDirection.Inflow);
        (await client.PostAsJsonAsync("/api/reconciliations/manual", new
        {
            leftTransactionId = bank.Id,
            rightTransactionId = firstPayment.Id,
            kind = ReconciliationKind.InvoicePayment,
            amount = 150.00m
        }, JsonOptions)).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync("/api/reconciliations/manual", new
        {
            leftTransactionId = bank.Id,
            rightTransactionId = secondPayment.Id,
            kind = ReconciliationKind.InvoicePayment,
            amount = 50.00m
        }, JsonOptions)).EnsureSuccessStatusCode();

        var links = await client.GetFromJsonAsync<List<ReconciliationDto>>("/api/reconciliations", JsonOptions);
        var firstLink = Assert.Single(links!, x => x.Amount == 150.00m && x.Status == ReconciliationStatus.Confirmed);
        (await client.PostAsync($"/api/reconciliations/{firstLink.Id}/undo", null)).EnsureSuccessStatusCode();

        var after = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions", JsonOptions);
        var bankAfter = Assert.Single(after!, x => x.Id == bank.Id);
        Assert.Equal(TransactionKind.Other, bankAfter.Kind);
        Assert.Equal(ReviewStatus.Pending, bankAfter.ReviewStatus);
        Assert.Equal(TransactionKind.InvoicePayment, Assert.Single(after!, x => x.Id == secondPayment.Id).Kind);
        var remaining = await client.GetFromJsonAsync<List<ReconciliationDto>>("/api/reconciliations", JsonOptions);
        Assert.Contains(remaining!, x => x.Amount == 50.00m && x.Status == ReconciliationStatus.Confirmed);
    }

    [Fact]
    public async Task Closed_month_blocks_reconciliation_until_reopen()
    {
        var client = await AuthenticatedClientAsync();
        var account = await CreateAccountAsync(client, "BB", "Conta BB", AccountKind.Checking);
        var card = await CreateCardAsync(client);
        await ImportStatementAsync(client, account.Id, """
            data;descricao;valor
            01/01/2026;Saldo Anterior;200,00
            12/01/2026;PAGAMENTO FATURA CARTAO;-200,00
            31/01/2026;Saldo Final;0,00
            """);
        await ImportInvoiceAsync(client, card.Id, """
            data;descricao;valor
            05/01/2026;LOJA CENTRO;-200,00
            11/01/2026;Pagamento recebido;200,00
            """);

        var transactions = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions", JsonOptions);
        var bank = Assert.Single(transactions!, x => x.AccountId == account.Id);
        var cardPayment = Assert.Single(transactions!, x => x.CreditCardId == card.Id && x.Amount == 200.00m && x.Direction == CashDirection.Inflow);
        (await client.PostAsJsonAsync("/api/reconciliations/manual", new
        {
            leftTransactionId = bank.Id,
            rightTransactionId = cardPayment.Id,
            kind = ReconciliationKind.InvoicePayment,
            amount = 200.00m
        }, JsonOptions)).EnsureSuccessStatusCode();

        var pending = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions?pendingOnly=true", JsonOptions);
        var categories = await client.GetFromJsonAsync<List<CategoryDto>>("/api/categories", JsonOptions);
        var categoryId = categories!.First(x => x.ParentId is not null).Id;
        foreach (var item in pending ?? [])
        {
            (await client.PostAsJsonAsync($"/api/transactions/{item.Id}/category", new AssignCategoryRequest(categoryId, false), JsonOptions))
                .EnsureSuccessStatusCode();
        }

        (await client.PostAsJsonAsync("/api/monthly-close/2026-01/confirm-coverage", new ConfirmCoverageRequest(
            null,
            card.Id,
            FinancialDocumentType.CreditCardInvoice,
            CoverageConfirmationKind.InvoiceTotalException,
            "Fatura sintética conferida."), JsonOptions)).EnsureSuccessStatusCode();
        (await client.PostAsync("/api/monthly-close/2026-01/close", null)).EnsureSuccessStatusCode();

        var links = await client.GetFromJsonAsync<List<ReconciliationDto>>("/api/reconciliations", JsonOptions);
        var pair = Assert.Single(links!, x => x.Status == ReconciliationStatus.Confirmed);
        var blocked = await client.PostAsync($"/api/reconciliations/{pair.Id}/undo", null);
        Assert.Equal(System.Net.HttpStatusCode.Conflict, blocked.StatusCode);

        (await client.PostAsync("/api/monthly-close/2026-01/reopen", null)).EnsureSuccessStatusCode();
        (await client.PostAsync($"/api/reconciliations/{pair.Id}/undo", null)).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task External_contributions_ignore_internal_portfolio_moves_and_count_each_transfer_once()
    {
        var client = await AuthenticatedClientAsync();
        var checking = await CreateAccountAsync(client, "BB", "Conta BB", AccountKind.Checking);
        var investment = await CreateAccountAsync(client, "XP", "Investimentos XP", AccountKind.Investment);

        await ImportStatementAsync(client, checking.Id, """
            data;descricao;valor
            10/01/2026;PIX ENVIADO;-300,00
            """);
        await ImportInvestmentAsync(client, investment.Id, """
            Data;Hora;Descricao;Valor;Saldo
            10/01/26;10:00:00;TED RECEBIDA;300,00;300,00
            11/01/26;11:00:00;Aplicacao;-80,00;220,00
            12/01/26;12:00:00;Resgate;50,00;270,00
            """);

        var pendingDashboard = await client.GetFromJsonAsync<DashboardDto>("/api/dashboard?year=2026&month=1", JsonOptions);
        Assert.Equal(0m, pendingDashboard!.GrossContributions);
        Assert.True(pendingDashboard.ContributionsPartial);

        var suggestions = await (await client.PostAsync("/api/reconciliations/suggest", null))
            .Content.ReadFromJsonAsync<List<ReconciliationDto>>(JsonOptions);
        var pair = Assert.Single(suggestions!, x => x.Kind == ReconciliationKind.InternalTransfer && x.Status == ReconciliationStatus.Suggested);
        (await client.PostAsync($"/api/reconciliations/{pair.Id}/confirm", null)).EnsureSuccessStatusCode();

        var dashboard = await client.GetFromJsonAsync<DashboardDto>("/api/dashboard?year=2026&month=1", JsonOptions);
        Assert.Equal(300.00m, dashboard!.GrossContributions);
        Assert.Equal(0m, dashboard.ExternalRedemptions);
        Assert.Equal(300.00m, dashboard.Contributions);
        Assert.False(dashboard.ContributionsPartial);
    }

    [Fact]
    public async Task Manual_checking_investment_counts_as_gross_contribution()
    {
        var client = await AuthenticatedClientAsync();
        var checking = await CreateAccountAsync(client, "BB", "Conta BB", AccountKind.Checking);
        await ImportStatementAsync(client, checking.Id, """
            data;descricao;valor
            10/01/2026;TED ENVIADA CORRETORA;-200,00
            """);
        var item = Assert.Single((await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions", JsonOptions))!);
        (await client.PostAsJsonAsync($"/api/transactions/{item.Id}/kind", new AssignKindRequest(TransactionKind.Investment), JsonOptions))
            .EnsureSuccessStatusCode();

        var dashboard = await client.GetFromJsonAsync<DashboardDto>("/api/dashboard?year=2026&month=1", JsonOptions);
        Assert.Equal(200.00m, dashboard!.GrossContributions);
        Assert.Equal(200.00m, dashboard.Contributions);
    }

    [Fact]
    public async Task Cross_month_contribution_is_counted_once_on_the_investment_entry_date()
    {
        var client = await AuthenticatedClientAsync();
        var checking = await CreateAccountAsync(client, "BB", "Conta BB", AccountKind.Checking);
        var investment = await CreateAccountAsync(client, "XP", "Investimentos XP", AccountKind.Investment);

        await ImportStatementAsync(client, checking.Id, """
            data;descricao;valor
            31/01/2026;PIX ENVIADO;-300,00
            """);
        await ImportInvestmentAsync(client, investment.Id, """
            Data;Hora;Descricao;Valor;Saldo
            01/02/26;10:00:00;TED RECEBIDA;300,00;300,00
            """);

        var suggestions = await (await client.PostAsync("/api/reconciliations/suggest", null))
            .Content.ReadFromJsonAsync<List<ReconciliationDto>>(JsonOptions);
        var pair = Assert.Single(suggestions!, x => x.Kind == ReconciliationKind.InternalTransfer && x.Status == ReconciliationStatus.Suggested);
        (await client.PostAsync($"/api/reconciliations/{pair.Id}/confirm", null)).EnsureSuccessStatusCode();

        var january = await client.GetFromJsonAsync<DashboardDto>("/api/dashboard?year=2026&month=1", JsonOptions);
        var february = await client.GetFromJsonAsync<DashboardDto>("/api/dashboard?year=2026&month=2", JsonOptions);
        var annual = await client.GetFromJsonAsync<DashboardDto>("/api/dashboard?year=2026", JsonOptions);
        Assert.Equal(0m, january!.GrossContributions);
        Assert.Equal(300.00m, february!.GrossContributions);
        Assert.Equal(300.00m, annual!.GrossContributions);
        Assert.Equal(january.GrossContributions + february.GrossContributions, annual.GrossContributions);
    }

    [Fact]
    public async Task Budget_and_goals_use_net_external_contributions()
    {
        var client = await AuthenticatedClientAsync();
        var checking = await CreateAccountAsync(client, "BB", "Conta BB", AccountKind.Checking);
        var investment = await CreateAccountAsync(client, "XP", "Investimentos XP", AccountKind.Investment);
        await ImportStatementAsync(client, checking.Id, """
            data;descricao;valor
            10/01/2026;PIX ENVIADO;-300,00
            20/01/2026;TED RECEBIDA;50,00
            """);
        await ImportInvestmentAsync(client, investment.Id, """
            Data;Hora;Descricao;Valor;Saldo
            10/01/26;10:00:00;TED RECEBIDA;300,00;300,00
            20/01/26;11:00:00;TED ENVIADA;-50,00;250,00
            """);
        var suggestions = await (await client.PostAsync("/api/reconciliations/suggest", null))
            .Content.ReadFromJsonAsync<List<ReconciliationDto>>(JsonOptions);
        foreach (var pair in suggestions!.Where(x => x.Kind == ReconciliationKind.InternalTransfer && x.Status == ReconciliationStatus.Suggested))
        {
            (await client.PostAsync($"/api/reconciliations/{pair.Id}/confirm", null)).EnsureSuccessStatusCode();
        }

        var dashboard = await client.GetFromJsonAsync<DashboardDto>("/api/dashboard?year=2026&month=1", JsonOptions);
        Assert.Equal(300.00m, dashboard!.GrossContributions);
        Assert.Equal(50.00m, dashboard.ExternalRedemptions);
        Assert.Equal(250.00m, dashboard.Contributions);

        (await client.PutAsJsonAsync("/api/budget", new UpsertBudgetRequest("2026-01", 1000m, 300m, 3600m, []), JsonOptions))
            .EnsureSuccessStatusCode();
        var budget = await client.GetFromJsonAsync<BudgetOverviewDto>("/api/budget?competenceMonth=2026-01", JsonOptions);
        Assert.Equal(250.00m, budget!.RealizedContributions);
        Assert.Equal(50.00m, budget.RemainingContributions);
    }

    [Fact]
    public async Task In_transit_internal_transfer_avoids_an_artificial_net_worth_drop()
    {
        var client = await AuthenticatedClientAsync();
        var checking = await CreateAccountAsync(client, "BB", "Conta BB", AccountKind.Checking);
        var savings = await CreateAccountAsync(client, "BB", "Poupanca BB", AccountKind.Savings);
        await ImportStatementAsync(client, checking.Id, """
            data;descricao;valor
            01/01/2026;Saldo Anterior;90,00
            31/01/2026;TED ENVIADA POUPANCA;-50,00
            31/01/2026;Saldo Final;40,00
            """);
        await ImportStatementAsync(client, savings.Id, """
            data;descricao;valor
            01/01/2026;Saldo Anterior;100,00
            10/01/2026;CREDITO SINTETICO;1,00
            20/01/2026;DEBITO SINTETICO;-1,00
            31/01/2026;Saldo Final;100,00
            """);
        await ImportStatementAsync(client, savings.Id, """
            data;descricao;valor
            01/02/2026;Saldo Anterior;100,00
            01/02/2026;TED RECEBIDA POUPANCA;50,00
            01/02/2026;Saldo Final;150,00
            """);

        var suggestions = await (await client.PostAsync("/api/reconciliations/suggest", null))
            .Content.ReadFromJsonAsync<List<ReconciliationDto>>(JsonOptions);
        var pair = Assert.Single(suggestions!, x => x.Kind == ReconciliationKind.InternalTransfer && x.Status == ReconciliationStatus.Suggested);
        (await client.PostAsync($"/api/reconciliations/{pair.Id}/confirm", null)).EnsureSuccessStatusCode();

        var january = await client.GetFromJsonAsync<NetWorthOverviewDto>("/api/net-worth?asOf=2026-01-31", JsonOptions);
        Assert.Equal(140.00m, january!.BankCash);
        Assert.False(january.HasData);
        Assert.Null(january.TotalAssets);
        Assert.DoesNotContain(january.ReferencedAssets, x => x.Name == "Transferência em trânsito");

        var february = await client.GetFromJsonAsync<NetWorthOverviewDto>("/api/net-worth?asOf=2026-02-01", JsonOptions);
        Assert.DoesNotContain(february!.ReferencedAssets, x => x.Name == "Transferência em trânsito");
        Assert.Equal(190.00m, february.BankCash);
        Assert.False(february.HasData);
    }

    [Fact]
    public async Task Later_installment_purchase_does_not_join_an_old_incomplete_plan()
    {
        var client = await AuthenticatedClientAsync();
        var card = await CreateCardAsync(client);
        await ImportInvoiceAsync(client, card.Id, """
            data;descricao;valor
            05/01/2026;LOJA ABC 3/6;-30,00
            """);
        await ImportInvoiceAsync(client, card.Id, """
            data;descricao;valor
            05/07/2026;LOJA ABC 1/6;-30,00
            """);

        var projections = await client.GetFromJsonAsync<List<InstallmentProjectionDto>>("/api/cards/installments", JsonOptions);
        Assert.Equal(2, projections!.Select(x => x.PlanId).Distinct().Count());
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

    private static async Task<AccountDto> CreateAccountAsync(HttpClient client, string institutionCode, string name, AccountKind kind)
    {
        var institutions = await client.GetFromJsonAsync<List<InstitutionDto>>("/api/institutions", JsonOptions);
        var response = await client.PostAsJsonAsync("/api/accounts", new UpsertAccountRequest(
            institutions!.First(x => x.Code == institutionCode).Id,
            name,
            kind,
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

    private static async Task<CreditCardDto> CreateSecondCardAsync(HttpClient client)
    {
        var institutions = await client.GetFromJsonAsync<List<InstitutionDto>>("/api/institutions", JsonOptions);
        var members = await client.GetFromJsonAsync<List<MemberDto>>("/api/members", JsonOptions);
        var response = await client.PostAsJsonAsync("/api/credit-cards", new UpsertCreditCardRequest(
            institutions!.First(x => x.Code == "BRADESCO").Id,
            members![0].UserId,
            "Cartao extra",
            "5678",
            1000m,
            10,
            17), JsonOptions);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<CreditCardDto>(JsonOptions))!;
    }

    private static async Task ImportStatementAsync(HttpClient client, Guid accountId, string csv)
    {
        using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(csv));
        file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        content.Add(file, "files", "extrato.csv");
        content.Add(new StringContent(accountId.ToString()), "accountId");
        var upload = await client.PostAsync("/api/imports", content);
        upload.EnsureSuccessStatusCode();
        var preview = await upload.Content.ReadFromJsonAsync<ImportPreviewDto>(JsonOptions);
        (await client.PostAsync($"/api/imports/{preview!.Id}/confirm", null)).EnsureSuccessStatusCode();
    }

    private static async Task ImportInvestmentAsync(HttpClient client, Guid accountId, string csv)
    {
        using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(csv));
        file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        content.Add(file, "files", "xp.csv");
        content.Add(new StringContent(accountId.ToString()), "accountId");
        content.Add(new StringContent(nameof(FinancialDocumentType.InvestmentMovements)), "documentType");
        var upload = await client.PostAsync("/api/imports", content);
        upload.EnsureSuccessStatusCode();
        var preview = await upload.Content.ReadFromJsonAsync<ImportPreviewDto>(JsonOptions);
        (await client.PostAsync($"/api/imports/{preview!.Id}/confirm", null)).EnsureSuccessStatusCode();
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
}
