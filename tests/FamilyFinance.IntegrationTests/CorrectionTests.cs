using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FamilyFinance.Application.Contracts;
using FamilyFinance.Core.Enums;
using FamilyFinance.Infrastructure.Identity;
using FamilyFinance.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FamilyFinance.IntegrationTests;

public sealed class CorrectionTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public CorrectionTests(ApiFactory factory)
    {
        _factory = factory;
    }

    public Task InitializeAsync() => _factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Query_filter_hides_financial_data_without_workspace()
    {
        var client = _factory.CreateClient();
        var bootstrap = await client.PostAsJsonAsync("/api/setup/bootstrap", new BootstrapRequest(
            "Ana", "ana@example.com", "Senha123", "Família"), JsonOptions);
        bootstrap.EnsureSuccessStatusCode();

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<FamilyFinanceDbContext>();
        Assert.Empty(await db.Accounts.ToListAsync());
        Assert.Empty(await db.Transactions.ToListAsync());
        Assert.True(await db.Institutions.IgnoreQueryFilters().AnyAsync());
        Assert.False(await db.Institutions.AnyAsync());
    }

    [Fact]
    public async Task Login_locks_after_repeated_failures()
    {
        var client = _factory.CreateClient(new() { HandleCookies = true });
        (await client.PostAsJsonAsync("/api/setup/bootstrap", new BootstrapRequest(
            "Ana", "ana@example.com", "Senha123", "Família"), JsonOptions)).EnsureSuccessStatusCode();

        for (var attempt = 0; attempt < 5; attempt++)
        {
            var failed = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest("ana@example.com", "errada"), JsonOptions);
            Assert.Equal(HttpStatusCode.Unauthorized, failed.StatusCode);
        }

        var locked = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest("ana@example.com", "Senha123"), JsonOptions);
        Assert.Equal(HttpStatusCode.Unauthorized, locked.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await users.FindByEmailAsync("ana@example.com");
        Assert.NotNull(user);
        Assert.True(await users.IsLockedOutAsync(user!));
    }

    [Fact]
    public async Task Invitation_for_existing_user_requires_current_password()
    {
        var owner = _factory.CreateClient(new() { HandleCookies = true });
        var ownerSession = await BootstrapAsync(owner);
        Authorize(owner, ownerSession);

        var inviteExisting = await owner.PostAsJsonAsync("/api/invitations", new CreateInvitationRequest("bia@example.com"), JsonOptions);
        inviteExisting.EnsureSuccessStatusCode();
        var firstInvite = await inviteExisting.Content.ReadFromJsonAsync<InvitationDto>(JsonOptions);

        var member = _factory.CreateClient(new() { HandleCookies = true });
        var created = await member.PostAsJsonAsync("/api/invitations/accept", new AcceptInvitationRequest(
            firstInvite!.InviteToken!, "Bia", "Senha123"), JsonOptions);
        created.EnsureSuccessStatusCode();

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FamilyFinanceDbContext>();
            var membership = await db.WorkspaceMembers.IgnoreQueryFilters()
                .FirstAsync(x => x.UserId != ownerSession.User.Id);
            db.WorkspaceMembers.Remove(membership);
            await db.SaveChangesAsync();
        }

        var inviteAgain = await owner.PostAsJsonAsync("/api/invitations", new CreateInvitationRequest("bia@example.com"), JsonOptions);
        inviteAgain.EnsureSuccessStatusCode();
        var secondInvite = await inviteAgain.Content.ReadFromJsonAsync<InvitationDto>(JsonOptions);

        var wrong = await member.PostAsJsonAsync("/api/invitations/accept", new AcceptInvitationRequest(
            secondInvite!.InviteToken!, "Bia", "OutraSenha1"), JsonOptions);
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);

        var right = await member.PostAsJsonAsync("/api/invitations/accept", new AcceptInvitationRequest(
            secondInvite.InviteToken!, "Bia", "Senha123"), JsonOptions);
        Assert.Equal(HttpStatusCode.OK, right.StatusCode);
    }

    [Fact]
    public async Task Duplicate_suspects_start_unchecked_and_invalid_csv_lines_appear()
    {
        var client = await AuthenticatedClientAsync();
        var account = await CreateAccountAsync(client);
        var csv = """
            data;descricao;valor
            15/01/2026;Padaria;-10,50
            data-ruim;Linha invalida;xx
            """;

        var first = await UploadCsvAsync(client, csv, account.Id);
        Assert.Equal(1, first.Summary.NewRecords);
        Assert.Equal(1, first.Summary.Inconsistencies);
        Assert.Contains(first.Documents[0].Records, x => x.Status == ImportRecordStatus.Invalid && x.Inconsistency!.Contains("Linha"));
        var invalid = first.Documents[0].Records.Single(x => x.Status == ImportRecordStatus.Invalid);
        var blocked = await client.PostAsync($"/api/imports/{first.Id}/confirm", null);
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        (await client.PatchAsJsonAsync($"/api/imports/{first.Id}/records/{invalid.Id}", new UpdateImportRecordRequest(false, true), JsonOptions)).EnsureSuccessStatusCode();

        (await client.PostAsync($"/api/imports/{first.Id}/confirm", null)).EnsureSuccessStatusCode();

        var second = await UploadCsvAsync(client, csv.Replace("data-ruim;Linha invalida;xx", "16/01/2026;Outro;-1,00"), account.Id);
        var duplicate = Assert.Single(second.Documents[0].Records, x => x.OriginalDescription == "Padaria");
        Assert.Equal(ImportRecordStatus.DuplicateSuspect, duplicate.Status);
        Assert.False(duplicate.IncludeOnConfirm);
        Assert.Equal(1, second.Summary.Duplicates);
        Assert.Equal(1, second.Summary.NewRecords);
    }

    [Fact]
    public async Task Repeated_charges_on_different_dates_are_kept_when_one_is_categorized()
    {
        var client = await AuthenticatedClientAsync();
        var account = await CreateAccountAsync(client);
        var csv = """
            data;descricao;valor
            19/01/2026;ASSINATURA SERVICO;-20,00
            29/01/2026;ASSINATURA SERVICO;-20,00
            """;

        var preview = await UploadCsvAsync(client, csv, account.Id);
        Assert.Equal(2, preview.Summary.Found);
        Assert.Equal(0, preview.Summary.Duplicates);
        Assert.All(preview.Documents[0].Records, record =>
        {
            Assert.Equal(ImportRecordStatus.Ready, record.Status);
            Assert.True(record.IncludeOnConfirm);
        });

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
        var all = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions", JsonOptions);
        Assert.NotNull(remaining);
        Assert.Empty(remaining);
        Assert.Equal(2, all!.Count);
        Assert.All(all, item =>
        {
            Assert.Equal(ReviewStatus.Confirmed, item.ReviewStatus);
            Assert.Equal(categoryId, item.CategoryId);
        });
        Assert.Equal(2, all.Select(x => x.TransactionDate).Distinct().Count());
    }

    [Fact]
    public async Task Repeated_hash_is_blocked_until_preview_is_cancelled_or_reversed()
    {
        var client = await AuthenticatedClientAsync();
        var account = await CreateAccountAsync(client);
        const string csv = "data;descricao;valor\n15/01/2026;Padaria;-10,50\n";

        var preview = await UploadCsvAsync(client, csv, account.Id);
        var repeated = await UploadCsvRawAsync(client, csv, account.Id);
        Assert.Equal(HttpStatusCode.Conflict, repeated.StatusCode);

        (await client.PostAsync($"/api/imports/{preview.Id}/cancel", null)).EnsureSuccessStatusCode();
        var listedAfterCancel = await client.GetFromJsonAsync<List<ImportBatchSummaryDto>>("/api/imports", JsonOptions);
        Assert.DoesNotContain(listedAfterCancel!, batch => batch.Id == preview.Id);
        var afterCancel = await UploadCsvAsync(client, csv, account.Id);
        Assert.Equal(ImportBatchStatus.Preview, afterCancel.Status);

        (await client.PostAsync($"/api/imports/{afterCancel.Id}/confirm", null)).EnsureSuccessStatusCode();
        var blockedConfirmed = await UploadCsvRawAsync(client, csv, account.Id);
        Assert.Equal(HttpStatusCode.Conflict, blockedConfirmed.StatusCode);

        (await client.PostAsync($"/api/imports/{afterCancel.Id}/reverse", null)).EnsureSuccessStatusCode();
        var listedAfterReverse = await client.GetFromJsonAsync<List<ImportBatchSummaryDto>>("/api/imports", JsonOptions);
        Assert.DoesNotContain(listedAfterReverse!, batch => batch.Id == afterCancel.Id);
        var afterReverse = await UploadCsvAsync(client, csv, account.Id);
        Assert.Equal(ImportBatchStatus.Preview, afterReverse.Status);

        var listed = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions", JsonOptions);
        Assert.Empty(listed!);
    }

    [Fact]
    public async Task Confirm_is_idempotent_against_repeated_requests()
    {
        var client = await AuthenticatedClientAsync();
        var account = await CreateAccountAsync(client);
        var preview = await UploadCsvAsync(client, "data;descricao;valor\n15/01/2026;Padaria;-10,50\n", account.Id);

        var first = await client.PostAsync($"/api/imports/{preview.Id}/confirm", null);
        var second = await client.PostAsync($"/api/imports/{preview.Id}/confirm", null);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);

        var transactions = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions", JsonOptions);
        Assert.Single(transactions!);
    }

    [Fact]
    public async Task Balance_divergence_appears_in_preview_and_blocks_confirm()
    {
        var client = await AuthenticatedClientAsync();
        var account = await CreateAccountAsync(client);
        const string csv = """
            data;descricao;valor
            01/01/2026;Saldo Anterior;100,00
            15/01/2026;Padaria;-10,50
            31/01/2026;Saldo Final;95,00
            """;

        var preview = await UploadCsvAsync(client, csv, account.Id);
        Assert.Equal(BalanceValidationStatus.Divergent, preview.Documents[0].BalanceValidationStatus);
        Assert.Equal(5.50m, preview.Documents[0].BalanceDivergence);
        Assert.True(preview.Summary.Inconsistencies > 0);

        var confirm = await client.PostAsync($"/api/imports/{preview.Id}/confirm", null);
        Assert.Equal(HttpStatusCode.Conflict, confirm.StatusCode);

        var listed = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions", JsonOptions);
        Assert.Empty(listed!);
    }

    [Fact]
    public async Task Matching_csv_balances_can_be_confirmed()
    {
        var client = await AuthenticatedClientAsync();
        var account = await CreateAccountAsync(client);
        const string csv = """
            data;descricao;valor
            01/01/2026;Saldo Anterior;100,00
            15/01/2026;Padaria;-10,50
            31/01/2026;Saldo Final;89,50
            """;

        var preview = await UploadCsvAsync(client, csv, account.Id);
        Assert.Equal(BalanceValidationStatus.Matched, preview.Documents[0].BalanceValidationStatus);
        (await client.PostAsync($"/api/imports/{preview.Id}/confirm", null)).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task Credit_card_invoice_classifies_purchases_as_expenses_and_credits_as_payments()
    {
        var client = await AuthenticatedClientAsync();
        var card = await CreateCardAsync(client);
        const string ofx = """
            OFXHEADER:100
            <OFX>
            <CREDITCARDMSGSRSV1>
            <CCSTMTRS>
            <CURDEF>BRL
            <CCACCTFROM><ACCTID>999</CCACCTFROM>
            <BANKTRANLIST>
            <STMTTRN>
            <TRNTYPE>PAYMENT
            <DTPOSTED>20260115
            <TRNAMT>-10.50
            <FITID>CARD1
            <MEMO>Compra
            </STMTTRN>
            <STMTTRN>
            <TRNTYPE>CREDIT
            <DTPOSTED>20260120
            <TRNAMT>200.00
            <FITID>CARD2
            <MEMO>Pagamento recebido
            </STMTTRN>
            </BANKTRANLIST>
            </CCSTMTRS>
            </CREDITCARDMSGSRSV1>
            </OFX>
            """;

        using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(ofx));
        file.Headers.ContentType = new MediaTypeHeaderValue("application/x-ofx");
        content.Add(file, "files", "fatura.ofx");
        content.Add(new StringContent(card.Id.ToString()), "creditCardId");

        var upload = await client.PostAsync("/api/imports", content);
        upload.EnsureSuccessStatusCode();
        var preview = await upload.Content.ReadFromJsonAsync<ImportPreviewDto>(JsonOptions);
        Assert.Equal(TransactionKind.Expense, preview!.Documents[0].Records.Single(x => x.ExternalId == "CARD1").Kind);
        Assert.Equal(TransactionKind.InvoicePayment, preview.Documents[0].Records.Single(x => x.ExternalId == "CARD2").Kind);
        Assert.Equal(10.50m, preview.Summary.ExpenseTotal);
        Assert.Equal(0m, preview.Summary.IncomeTotal);
        Assert.Equal(200.00m, preview.Summary.InvoicePaymentTotal);
    }

    [Fact]
    public async Task Invoice_cannot_be_assigned_to_checking_account()
    {
        var client = await AuthenticatedClientAsync();
        var account = await CreateAccountAsync(client);
        const string ofx = """
            OFXHEADER:100
            <OFX>
            <CREDITCARDMSGSRSV1>
            <CCSTMTRS>
            <CURDEF>BRL
            <CCACCTFROM><ACCTID>999</CCACCTFROM>
            <BANKTRANLIST>
            <STMTTRN>
            <TRNTYPE>DEBIT
            <DTPOSTED>20260115
            <TRNAMT>-10.50
            <FITID>CARD1
            <MEMO>Compra
            </STMTTRN>
            </BANKTRANLIST>
            </CCSTMTRS>
            </CREDITCARDMSGSRSV1>
            </OFX>
            """;

        using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(ofx));
        file.Headers.ContentType = new MediaTypeHeaderValue("application/x-ofx");
        content.Add(file, "files", "fatura.ofx");
        content.Add(new StringContent(account.Id.ToString()), "accountId");

        var upload = await client.PostAsync("/api/imports", content);
        upload.EnsureSuccessStatusCode();
        var preview = await upload.Content.ReadFromJsonAsync<ImportPreviewDto>(JsonOptions);
        Assert.True(preview!.Documents[0].RequiresManualSelection);
        Assert.Equal(1, preview.Summary.PendingDestinations);
        Assert.Equal(0, preview.Summary.Inconsistencies);
    }

    private async Task<HttpClient> AuthenticatedClientAsync()
    {
        var client = _factory.CreateClient(new() { HandleCookies = true });
        Authorize(client, await BootstrapAsync(client));
        return client;
    }

    private static async Task<AuthResponse> BootstrapAsync(HttpClient client)
    {
        var response = await client.PostAsJsonAsync("/api/setup/bootstrap", new BootstrapRequest(
            "Ana", "ana@example.com", "Senha123", "Família"), JsonOptions);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<AuthResponse>(JsonOptions))!;
    }

    private static void Authorize(HttpClient client, AuthResponse session)
    {
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
        client.DefaultRequestHeaders.Remove("X-Workspace-Id");
        client.DefaultRequestHeaders.Add("X-Workspace-Id", session.Workspaces[0].Id.ToString());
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
            members!.First().UserId,
            "Cartao sintetico",
            null,
            null,
            null,
            null), JsonOptions);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<CreditCardDto>(JsonOptions))!;
    }

    private static async Task<ImportPreviewDto> UploadCsvAsync(HttpClient client, string csv, Guid accountId)
    {
        var response = await UploadCsvRawAsync(client, csv, accountId);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ImportPreviewDto>(JsonOptions))!;
    }

    private static async Task<HttpResponseMessage> UploadCsvRawAsync(HttpClient client, string csv, Guid accountId)
    {
        var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(csv));
        file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        content.Add(file, "files", "extrato.csv");
        content.Add(new StringContent(accountId.ToString()), "accountId");
        return await client.PostAsync("/api/imports", content);
    }
}
