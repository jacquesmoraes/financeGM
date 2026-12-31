using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FamilyFinance.Application.Contracts;
using FamilyFinance.Core.Enums;

namespace FamilyFinance.IntegrationTests;

public sealed class ReportTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public ReportTests(ApiFactory factory)
    {
        _factory = factory;
    }

    public Task InitializeAsync() => _factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Monthly_report_matches_dashboard_and_keeps_trace_to_the_document()
    {
        var client = await AuthenticatedClientAsync();
        var empty = await client.GetFromJsonAsync<FinancialReportDto>("/api/reports/monthly?year=2026&month=1", JsonOptions);
        Assert.NotNull(empty);
        Assert.False(empty!.HasTransactions);
        Assert.Equal(0m, empty.Income);
        Assert.False(empty.Budget.Available);
        Assert.Null(empty.Budget.PlannedExpenses);
        Assert.False(empty.Investments.Available);
        Assert.False(empty.NetWorth.Available);
        Assert.False(empty.Goals.Available);

        await ImportJanuaryAsync(client);

        var dashboard = await client.GetFromJsonAsync<DashboardDto>("/api/dashboard?year=2026&month=1", JsonOptions);
        var report = await client.GetFromJsonAsync<FinancialReportDto>("/api/reports/monthly?year=2026&month=1", JsonOptions);
        Assert.Equal(dashboard!.Income, report!.Income);
        Assert.Equal(dashboard.Expenses, report.Expenses);
        Assert.Equal(dashboard.Result, report.Result);
        Assert.Equal("Competence", report.View);
        Assert.Equal(2, report.Lines.Count);
        Assert.All(report.Lines, line =>
        {
            Assert.Equal("extrato.csv", line.OriginalFileName);
            Assert.NotNull(line.ImportRecordId);
            Assert.NotNull(line.ImportedDocumentId);
        });
        Assert.False(report.Investments.Available);
        Assert.False(report.Goals.Available);
        Assert.Contains(report.Notes, note => note.Contains("ainda não há meta cadastrada", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Annual_report_pdf_and_exports_are_read_only()
    {
        var client = await AuthenticatedClientAsync();
        await ImportJanuaryAsync(client);

        var annual = await client.GetFromJsonAsync<FinancialReportDto>("/api/reports/annual?year=2026", JsonOptions);
        Assert.Equal("Annual", annual!.Kind);
        Assert.Equal(12, annual.Months.Count);
        Assert.Equal(1000.00m, annual.Income);
        Assert.Equal(10.50m, annual.Expenses);
        Assert.Contains(annual.Notes, note => note.Contains("Meses que impedem conclusão", StringComparison.Ordinal));
        Assert.Contains(annual.Notes, note => note.Contains("2026-02", StringComparison.Ordinal));

        var pdf = await client.GetAsync("/api/reports/monthly/pdf?year=2026&month=1");
        pdf.EnsureSuccessStatusCode();
        Assert.Equal("application/pdf", pdf.Content.Headers.ContentType?.MediaType);
        var pdfBytes = await pdf.Content.ReadAsByteArrayAsync();
        Assert.True(pdfBytes.Length > 4);
        Assert.Equal("%PDF", Encoding.ASCII.GetString(pdfBytes, 0, 4));

        var csv = await client.GetAsync("/api/reports/export?format=csv&year=2026&month=1");
        csv.EnsureSuccessStatusCode();
        var csvText = await csv.Content.ReadAsStringAsync();
        Assert.Contains("Padaria", csvText);
        Assert.Contains("extrato.csv", csvText);
        Assert.Contains("direcao;moeda", csvText);
        Assert.Contains("Outflow", csvText);
        Assert.Contains("Inflow", csvText);
        Assert.Contains("BRL", csvText);

        var json = await client.GetFromJsonAsync<MovementExportDto>("/api/reports/export?format=json&year=2026&month=1", JsonOptions);
        Assert.Equal(2, json!.Items.Count);
        Assert.Contains(json.Items, x => x.OriginalDescription == "Padaria" && x.Direction == CashDirection.Outflow && x.Currency == "BRL" && x.Amount == 10.50m);
        Assert.Contains(json.Items, x => x.OriginalDescription == "Salario" && x.Direction == CashDirection.Inflow && x.Currency == "BRL" && x.Amount == 1000.00m);

        var again = await client.GetFromJsonAsync<DashboardDto>("/api/dashboard?year=2026&month=1", JsonOptions);
        Assert.Equal(1000.00m, again!.Income);
        Assert.Equal(10.50m, again.Expenses);
    }

    [Fact]
    public async Task Transfer_export_keeps_direction_on_both_legs()
    {
        var client = await AuthenticatedClientAsync();
        var institutions = await client.GetFromJsonAsync<List<InstitutionDto>>("/api/institutions", JsonOptions);
        var first = await client.PostAsJsonAsync("/api/accounts", new UpsertAccountRequest(
            institutions!.First(x => x.Code == "BB").Id,
            "Conta origem",
            AccountKind.Checking,
            AccountOwnership.Joint,
            null), JsonOptions);
        first.EnsureSuccessStatusCode();
        var second = await client.PostAsJsonAsync("/api/accounts", new UpsertAccountRequest(
            institutions!.First(x => x.Code == "BB").Id,
            "Conta destino",
            AccountKind.Savings,
            AccountOwnership.Joint,
            null), JsonOptions);
        second.EnsureSuccessStatusCode();
        var origin = await first.Content.ReadFromJsonAsync<AccountDto>(JsonOptions);
        var destination = await second.Content.ReadFromJsonAsync<AccountDto>(JsonOptions);

        await ImportCsvAsync(client, origin!.Id, """
            data;descricao;valor
            10/01/2026;PIX ENVIADO;-150,00
            """);
        await ImportCsvAsync(client, destination!.Id, """
            data;descricao;valor
            10/01/2026;PIX RECEBIDO;150,00
            """);

        var json = await client.GetFromJsonAsync<MovementExportDto>("/api/reports/export?format=json&year=2026&month=1", JsonOptions);
        Assert.Equal(2, json!.Items.Count);
        Assert.All(json.Items, item => Assert.Equal(150.00m, item.Amount));
        Assert.Contains(json.Items, x => x.AccountId == origin.Id && x.Direction == CashDirection.Outflow && x.Currency == "BRL");
        Assert.Contains(json.Items, x => x.AccountId == destination.Id && x.Direction == CashDirection.Inflow && x.Currency == "BRL");
    }

    [Fact]
    public async Task Reports_require_authentication()
    {
        var client = _factory.CreateClient();
        var response = await client.GetAsync("/api/reports/monthly?year=2026&month=1");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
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

    private static async Task ImportCsvAsync(HttpClient client, Guid accountId, string csv)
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
