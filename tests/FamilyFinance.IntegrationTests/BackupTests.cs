using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FamilyFinance.Application.Contracts;
using FamilyFinance.Core.Enums;

namespace FamilyFinance.IntegrationTests;

public sealed class BackupTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public BackupTests(ApiFactory factory)
    {
        _factory = factory;
    }

    public Task InitializeAsync() => _factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Backups_require_authentication()
    {
        var client = _factory.CreateClient();
        var response = await client.GetAsync("/api/backups");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Member_cannot_manage_backups()
    {
        var owner = await AuthenticatedClientAsync("ana@example.com");
        var inviteResponse = await owner.PostAsJsonAsync("/api/invitations", new CreateInvitationRequest("bia@example.com"), JsonOptions);
        inviteResponse.EnsureSuccessStatusCode();
        var invitation = await inviteResponse.Content.ReadFromJsonAsync<InvitationDto>(JsonOptions);

        var member = _factory.CreateClient(new() { HandleCookies = true });
        var accept = await member.PostAsJsonAsync("/api/invitations/accept", new AcceptInvitationRequest(
            invitation!.InviteToken!,
            "Bia",
            "Senha123"), JsonOptions);
        accept.EnsureSuccessStatusCode();
        var session = await accept.Content.ReadFromJsonAsync<AuthResponse>(JsonOptions);
        member.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session!.AccessToken);
        member.DefaultRequestHeaders.Add("X-Workspace-Id", session.Workspaces[0].Id.ToString());

        Assert.Equal(HttpStatusCode.Forbidden, (await member.GetAsync("/api/backups")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await member.PostAsync("/api/backups", null)).StatusCode);
    }

    [Fact]
    public async Task Owner_can_backup_and_restore_database_and_original_documents()
    {
        var client = await AuthenticatedClientAsync("ana@example.com");
        await ImportJanuaryAsync(client);

        var before = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions", JsonOptions);
        Assert.NotEmpty(before!);

        var created = await client.PostAsync("/api/backups", null);
        var createdBody = await created.Content.ReadAsStringAsync();
        Assert.True(created.IsSuccessStatusCode, createdBody);
        var backup = JsonSerializer.Deserialize<BackupDto>(createdBody, JsonOptions);
        Assert.NotNull(backup);
        Assert.True(backup!.DocumentCount >= 1);

        var listed = await client.GetFromJsonAsync<List<BackupDto>>("/api/backups", JsonOptions);
        Assert.Contains(listed!, x => x.FileName == backup.FileName);

        var institutions = await client.GetFromJsonAsync<List<InstitutionDto>>("/api/institutions", JsonOptions);
        var extra = await client.PostAsJsonAsync("/api/accounts", new UpsertAccountRequest(
            institutions!.First(x => x.Code == "INTER").Id,
            "Conta depois do backup",
            AccountKind.Checking,
            AccountOwnership.Joint,
            null), JsonOptions);
        extra.EnsureSuccessStatusCode();

        var download = await client.GetAsync($"/api/backups/{backup.FileName}");
        download.EnsureSuccessStatusCode();
        var zipBytes = await download.Content.ReadAsByteArrayAsync();
        Assert.True(zipBytes.Length > 0);

        using var restore = new MultipartFormDataContent();
        var file = new ByteArrayContent(zipBytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
        restore.Add(file, "file", backup.FileName);
        restore.Add(new StringContent("true"), "confirm");
        var restored = await client.PostAsync("/api/backups/restore", restore);
        Assert.Equal(HttpStatusCode.NoContent, restored.StatusCode);

        var accounts = await client.GetFromJsonAsync<List<AccountDto>>("/api/accounts", JsonOptions);
        Assert.DoesNotContain(accounts!, x => x.Name == "Conta depois do backup");
        var after = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions", JsonOptions);
        Assert.Equal(before!.Count, after!.Count);
    }

    [Fact]
    public async Task Restore_requires_confirmation_and_rejects_path_traversal()
    {
        var client = await AuthenticatedClientAsync("ana@example.com");
        var created = await client.PostAsync("/api/backups", null);
        var createdBody = await created.Content.ReadAsStringAsync();
        Assert.True(created.IsSuccessStatusCode, createdBody);
        var backup = JsonSerializer.Deserialize<BackupDto>(createdBody, JsonOptions);
        var zipBytes = await (await client.GetAsync($"/api/backups/{backup!.FileName}")).Content.ReadAsByteArrayAsync();

        using var unconfirmed = new MultipartFormDataContent();
        var file = new ByteArrayContent(zipBytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
        unconfirmed.Add(file, "file", backup.FileName);
        unconfirmed.Add(new StringContent("false"), "confirm");
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync("/api/backups/restore", unconfirmed)).StatusCode);

        using var traversal = new MemoryStream();
        using (var archive = new ZipArchive(traversal, ZipArchiveMode.Create, leaveOpen: true))
        {
            var entry = archive.CreateEntry("../evil.txt");
            await using var writer = new StreamWriter(entry.Open());
            await writer.WriteAsync("nope");
        }

        using var malicious = new MultipartFormDataContent();
        var bad = new ByteArrayContent(traversal.ToArray());
        bad.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
        malicious.Add(bad, "file", "familyfinance-20261231-000000.zip");
        malicious.Add(new StringContent("true"), "confirm");
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync("/api/backups/restore", malicious)).StatusCode);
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

    private async Task<HttpClient> AuthenticatedClientAsync(string email)
    {
        var client = _factory.CreateClient(new() { HandleCookies = true });
        var response = await client.PostAsJsonAsync("/api/setup/bootstrap", new BootstrapRequest(
            "Ana",
            email,
            "Senha123",
            "Família"), JsonOptions);
        response.EnsureSuccessStatusCode();
        var session = await response.Content.ReadFromJsonAsync<AuthResponse>(JsonOptions);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session!.AccessToken);
        client.DefaultRequestHeaders.Add("X-Workspace-Id", session.Workspaces[0].Id.ToString());
        return client;
    }
}
