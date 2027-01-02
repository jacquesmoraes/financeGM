using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FamilyFinance.Application.Contracts;
using FamilyFinance.Core.Entities;
using FamilyFinance.Core.Enums;
using FamilyFinance.Infrastructure.Identity;
using FamilyFinance.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace FamilyFinance.IntegrationTests;

public sealed class FoundationTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public FoundationTests(ApiFactory factory)
    {
        _factory = factory;
    }

    public Task InitializeAsync() => _factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Bootstrap_login_and_account_crud_work()
    {
        var client = _factory.CreateClient(new() { HandleCookies = true });

        var status = await client.GetFromJsonAsync<SetupStatusResponse>("/api/setup/status", JsonOptions);
        Assert.True(status?.RequiresBootstrap);

        var bootstrap = await client.PostAsJsonAsync("/api/setup/bootstrap", new BootstrapRequest(
            "Ana",
            "ana@example.com",
            "Senha123",
            "Família"), JsonOptions);
        Assert.Equal(HttpStatusCode.OK, bootstrap.StatusCode);

        var session = await bootstrap.Content.ReadFromJsonAsync<AuthResponse>(JsonOptions);
        Assert.NotNull(session);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session!.AccessToken);
        client.DefaultRequestHeaders.Add("X-Workspace-Id", session.Workspaces[0].Id.ToString());

        var institutions = await client.GetFromJsonAsync<List<InstitutionDto>>("/api/institutions", JsonOptions);
        Assert.NotNull(institutions);
        Assert.Equal(4, institutions!.Count);
        Assert.Contains(institutions, x => x.Code == "INTER");

        var createAccount = await client.PostAsJsonAsync("/api/accounts", new UpsertAccountRequest(
            institutions.First(x => x.Code == "BB").Id,
            "Conta conjunta BB",
            AccountKind.Checking,
            AccountOwnership.Joint,
            null), JsonOptions);
        Assert.Equal(HttpStatusCode.OK, createAccount.StatusCode);

        var accounts = await client.GetFromJsonAsync<List<AccountDto>>("/api/accounts", JsonOptions);
        Assert.Contains(accounts!, x => x.Name == "Conta conjunta BB" && x.Ownership == AccountOwnership.Joint);

        var createCard = await client.PostAsJsonAsync("/api/credit-cards", new UpsertCreditCardRequest(
            institutions.First(x => x.Code == "BRADESCO").Id,
            session.User.Id,
            "Amex Bradesco",
            "1234",
            15000,
            10,
            20), JsonOptions);
        Assert.Equal(HttpStatusCode.OK, createCard.StatusCode);
    }

    [Fact]
    public async Task Expense_labels_can_be_created_and_assigned()
    {
        var client = _factory.CreateClient(new() { HandleCookies = true });
        var session = await BootstrapAsync(client, "ana@example.com");
        Authorize(client, session);
        var institutions = await client.GetFromJsonAsync<List<InstitutionDto>>("/api/institutions", JsonOptions);
        var accountResponse = await client.PostAsJsonAsync("/api/accounts", new UpsertAccountRequest(
            institutions!.First(x => x.Code == "BB").Id,
            "Conta conjunta BB",
            AccountKind.Checking,
            AccountOwnership.Joint,
            null), JsonOptions);
        var account = await accountResponse.Content.ReadFromJsonAsync<AccountDto>(JsonOptions);
        var createdExpense = await client.PostAsJsonAsync("/api/transactions", new CreateManualExpenseRequest(
            new DateOnly(2026, 1, 15),
            25.00m,
            account!.Id,
            null,
            "Padaria etiqueta",
            null), JsonOptions);
        createdExpense.EnsureSuccessStatusCode();
        var expense = await createdExpense.Content.ReadFromJsonAsync<TransactionDto>(JsonOptions);

        var createdLabel = await client.PostAsJsonAsync("/api/expense-labels", new UpsertExpenseLabelRequest(
            "Lembrar",
            "Compra de teste para lembrar depois."), JsonOptions);
        createdLabel.EnsureSuccessStatusCode();
        var label = await createdLabel.Content.ReadFromJsonAsync<ExpenseLabelDto>(JsonOptions);

        var assigned = await client.PostAsJsonAsync(
            $"/api/transactions/{expense!.Id}/labels",
            new AssignTransactionLabelsRequest([label!.Id]),
            JsonOptions);
        assigned.EnsureSuccessStatusCode();
        var updated = await assigned.Content.ReadFromJsonAsync<TransactionDto>(JsonOptions);
        Assert.Contains(updated!.Labels ?? [], item => item.Id == label.Id && item.Description == "Compra de teste para lembrar depois.");

        var listed = await client.GetFromJsonAsync<List<ExpenseLabelDto>>("/api/expense-labels", JsonOptions);
        Assert.Contains(listed!, item => item.Id == label.Id && item.CanDelete == false);

        var transactions = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions", JsonOptions);
        Assert.Contains(transactions!, item => item.Id == expense.Id && (item.Labels ?? []).Any(labelItem => labelItem.Id == label.Id));

        var undone = await client.DeleteAsync($"/api/transactions/{expense.Id}");
        Assert.Equal(HttpStatusCode.NoContent, undone.StatusCode);
        listed = await client.GetFromJsonAsync<List<ExpenseLabelDto>>("/api/expense-labels", JsonOptions);
        Assert.Contains(listed!, item => item.Id == label.Id && item.CanDelete);
        var deleted = await client.DeleteAsync($"/api/expense-labels/{label.Id}");
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
    }

    [Fact]
    public async Task Categories_are_listed_by_display_name()
    {
        var client = _factory.CreateClient(new() { HandleCookies = true });
        var session = await BootstrapAsync(client, "ana@example.com");
        Authorize(client, session);

        var parentResponse = await client.PostAsJsonAsync(
            "/api/categories",
            new UpsertCategoryRequest("Zeta extra", null),
            JsonOptions);
        parentResponse.EnsureSuccessStatusCode();
        var parent = await parentResponse.Content.ReadFromJsonAsync<CategoryDto>(JsonOptions);
        Assert.NotNull(parent);

        var otherParentResponse = await client.PostAsJsonAsync(
            "/api/categories",
            new UpsertCategoryRequest("Beta extra", null),
            JsonOptions);
        otherParentResponse.EnsureSuccessStatusCode();
        var otherParent = await otherParentResponse.Content.ReadFromJsonAsync<CategoryDto>(JsonOptions);
        Assert.NotNull(otherParent);

        var childResponse = await client.PostAsJsonAsync(
            "/api/categories",
            new UpsertCategoryRequest("Alfa extra", otherParent!.Id),
            JsonOptions);
        childResponse.EnsureSuccessStatusCode();

        var categories = await client.GetFromJsonAsync<List<CategoryDto>>("/api/categories", JsonOptions);
        Assert.NotNull(categories);
        var displayNames = categories!.Select(item => item.DisplayName).ToList();
        Assert.Equal(displayNames.OrderBy(name => name, StringComparer.Create(new System.Globalization.CultureInfo("pt-BR"), ignoreCase: true)), displayNames);
        Assert.Contains("Beta extra / Alfa extra", displayNames);
        Assert.True(
            displayNames.IndexOf("Beta extra") < displayNames.IndexOf("Beta extra / Alfa extra")
            && displayNames.IndexOf("Beta extra / Alfa extra") < displayNames.IndexOf("Zeta extra"));
    }

    [Fact]
    public async Task Category_can_be_renamed_and_deactivated()
    {
        var client = _factory.CreateClient(new() { HandleCookies = true });
        var session = await BootstrapAsync(client, "ana@example.com");
        Authorize(client, session);

        var createdResponse = await client.PostAsJsonAsync(
            "/api/categories",
            new UpsertCategoryRequest("Nome antigo", null),
            JsonOptions);
        createdResponse.EnsureSuccessStatusCode();
        var created = await createdResponse.Content.ReadFromJsonAsync<CategoryDto>(JsonOptions);

        var updatedResponse = await client.PutAsJsonAsync(
            $"/api/categories/{created!.Id}",
            new UpsertCategoryRequest("Nome novo", null, false),
            JsonOptions);
        updatedResponse.EnsureSuccessStatusCode();
        var updated = await updatedResponse.Content.ReadFromJsonAsync<CategoryDto>(JsonOptions);

        Assert.Equal("Nome novo", updated!.Name);
        Assert.False(updated.IsActive);

        var categories = await client.GetFromJsonAsync<List<CategoryDto>>("/api/categories", JsonOptions);
        Assert.Contains(categories!, item => item.Id == created.Id && item.DisplayName == "Nome novo" && !item.IsActive);
    }

    [Fact]
    public async Task Category_with_children_cannot_become_subcategory()
    {
        var client = _factory.CreateClient(new() { HandleCookies = true });
        var session = await BootstrapAsync(client, "ana@example.com");
        Authorize(client, session);

        var parentResponse = await client.PostAsJsonAsync("/api/categories", new UpsertCategoryRequest("Pai extra", null), JsonOptions);
        parentResponse.EnsureSuccessStatusCode();
        var parent = await parentResponse.Content.ReadFromJsonAsync<CategoryDto>(JsonOptions);

        var otherParentResponse = await client.PostAsJsonAsync("/api/categories", new UpsertCategoryRequest("Outro pai", null), JsonOptions);
        otherParentResponse.EnsureSuccessStatusCode();
        var otherParent = await otherParentResponse.Content.ReadFromJsonAsync<CategoryDto>(JsonOptions);

        var childResponse = await client.PostAsJsonAsync(
            "/api/categories",
            new UpsertCategoryRequest("Filho extra", parent!.Id),
            JsonOptions);
        childResponse.EnsureSuccessStatusCode();

        var conflict = await client.PutAsJsonAsync(
            $"/api/categories/{parent.Id}",
            new UpsertCategoryRequest("Pai extra", otherParent!.Id),
            JsonOptions);

        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
    }

    [Fact]
    public async Task Unused_category_can_be_deleted()
    {
        var client = _factory.CreateClient(new() { HandleCookies = true });
        var session = await BootstrapAsync(client, "ana@example.com");
        Authorize(client, session);

        var createdResponse = await client.PostAsJsonAsync(
            "/api/categories",
            new UpsertCategoryRequest("Categoria descartavel", null),
            JsonOptions);
        createdResponse.EnsureSuccessStatusCode();
        var created = await createdResponse.Content.ReadFromJsonAsync<CategoryDto>(JsonOptions);
        Assert.True(created!.CanDelete);

        var deleted = await client.DeleteAsync($"/api/categories/{created.Id}");
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);

        var categories = await client.GetFromJsonAsync<List<CategoryDto>>("/api/categories", JsonOptions);
        Assert.DoesNotContain(categories!, item => item.Id == created.Id);
    }

    [Fact]
    public async Task Category_with_expense_cannot_be_deleted()
    {
        var client = _factory.CreateClient(new() { HandleCookies = true });
        var session = await BootstrapAsync(client, "ana@example.com");
        Authorize(client, session);

        var createdResponse = await client.PostAsJsonAsync(
            "/api/categories",
            new UpsertCategoryRequest("Categoria com despesa", null),
            JsonOptions);
        createdResponse.EnsureSuccessStatusCode();
        var created = await createdResponse.Content.ReadFromJsonAsync<CategoryDto>(JsonOptions);

        var institutions = await client.GetFromJsonAsync<List<InstitutionDto>>("/api/institutions", JsonOptions);
        var accountResponse = await client.PostAsJsonAsync("/api/accounts", new UpsertAccountRequest(
            institutions!.First(x => x.Code == "BB").Id,
            "Conta exclusao",
            AccountKind.Checking,
            AccountOwnership.Joint,
            null), JsonOptions);
        accountResponse.EnsureSuccessStatusCode();
        var account = await accountResponse.Content.ReadFromJsonAsync<AccountDto>(JsonOptions);

        var expenseResponse = await client.PostAsJsonAsync("/api/transactions", new CreateManualExpenseRequest(
            new DateOnly(2026, 1, 15),
            10.50m,
            account!.Id,
            null,
            "Despesa sintetica",
            created!.Id), JsonOptions);
        expenseResponse.EnsureSuccessStatusCode();

        var listed = await client.GetFromJsonAsync<List<CategoryDto>>("/api/categories", JsonOptions);
        Assert.False(listed!.Single(item => item.Id == created.Id).CanDelete);

        var blocked = await client.DeleteAsync($"/api/categories/{created.Id}");
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
    }

    [Fact]
    public async Task Invitation_allows_second_member_to_join()
    {
        var ownerClient = _factory.CreateClient(new() { HandleCookies = true });
        var ownerSession = await BootstrapAsync(ownerClient, "ana@example.com");
        Authorize(ownerClient, ownerSession);

        var inviteResponse = await ownerClient.PostAsJsonAsync("/api/invitations", new CreateInvitationRequest("bia@example.com"), JsonOptions);
        inviteResponse.EnsureSuccessStatusCode();
        var invitation = await inviteResponse.Content.ReadFromJsonAsync<InvitationDto>(JsonOptions);
        Assert.False(string.IsNullOrWhiteSpace(invitation?.InviteToken));

        var memberClient = _factory.CreateClient(new() { HandleCookies = true });
        var accept = await memberClient.PostAsJsonAsync("/api/invitations/accept", new AcceptInvitationRequest(
            invitation!.InviteToken!,
            "Bia",
            "Senha123"), JsonOptions);
        Assert.Equal(HttpStatusCode.OK, accept.StatusCode);

        var memberSession = await accept.Content.ReadFromJsonAsync<AuthResponse>(JsonOptions);
        Authorize(memberClient, memberSession!);

        var members = await memberClient.GetFromJsonAsync<List<MemberDto>>("/api/members", JsonOptions);
        Assert.Equal(2, members!.Count);
    }

    [Fact]
    public async Task User_cannot_read_another_workspace()
    {
        var client = _factory.CreateClient(new() { HandleCookies = true });
        var session = await BootstrapAsync(client, "ana@example.com");
        Authorize(client, session);

        var foreignWorkspaceId = await SeedForeignWorkspaceAsync();

        client.DefaultRequestHeaders.Remove("X-Workspace-Id");
        client.DefaultRequestHeaders.Add("X-Workspace-Id", foreignWorkspaceId.ToString());

        var response = await client.GetAsync("/api/accounts");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Accounts_are_isolated_by_workspace_filter()
    {
        var client = _factory.CreateClient(new() { HandleCookies = true });
        var session = await BootstrapAsync(client, "ana@example.com");
        Authorize(client, session);

        await SeedForeignAccountAsync();

        var accounts = await client.GetFromJsonAsync<List<AccountDto>>("/api/accounts", JsonOptions);
        Assert.DoesNotContain(accounts!, x => x.Name == "Conta estrangeira");
    }

    private static async Task<AuthResponse> BootstrapAsync(HttpClient client, string email)
    {
        var response = await client.PostAsJsonAsync("/api/setup/bootstrap", new BootstrapRequest(
            "Ana",
            email,
            "Senha123",
            "Família"), JsonOptions);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<AuthResponse>(JsonOptions))!;
    }

    private static void Authorize(HttpClient client, AuthResponse session)
    {
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
        client.DefaultRequestHeaders.Remove("X-Workspace-Id");
        client.DefaultRequestHeaders.Add("X-Workspace-Id", session.Workspaces[0].Id.ToString());
    }

    private async Task<Guid> SeedForeignWorkspaceAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<FamilyFinanceDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = "outro@example.com",
            Email = "outro@example.com",
            DisplayName = "Outro",
            EmailConfirmed = true,
            CreatedAt = DateTimeOffset.UtcNow
        };
        var created = await users.CreateAsync(user, "Senha123");
        Assert.True(created.Succeeded);

        var workspace = FinancialWorkspace.CreatePersonal("Outro workspace", DateTimeOffset.UtcNow);
        db.Workspaces.Add(workspace);
        db.WorkspaceMembers.Add(new WorkspaceMember
        {
            Id = Guid.NewGuid(),
            WorkspaceId = workspace.Id,
            UserId = user.Id,
            Role = WorkspaceRole.Owner,
            JoinedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();
        return workspace.Id;
    }

    private async Task SeedForeignAccountAsync()
    {
        var workspaceId = await SeedForeignWorkspaceAsync();
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<FamilyFinanceDbContext>();
        var institution = new FinancialInstitution
        {
            Id = Guid.NewGuid(),
            WorkspaceId = workspaceId,
            Name = "Banco externo",
            Code = "EXT",
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        };
        db.Institutions.Add(institution);
        db.Accounts.Add(FinancialAccount.Create(
            workspaceId,
            institution.Id,
            "Conta estrangeira",
            AccountKind.Checking,
            AccountOwnership.Joint,
            null,
            DateTimeOffset.UtcNow));
        await db.SaveChangesAsync();
    }
}
