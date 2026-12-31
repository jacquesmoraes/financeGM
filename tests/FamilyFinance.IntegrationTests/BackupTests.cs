using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FamilyFinance.Application.Backup;
using FamilyFinance.Application.Contracts;
using FamilyFinance.Core.Entities;
using FamilyFinance.Core.Enums;
using FamilyFinance.Infrastructure.Identity;
using FamilyFinance.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using FamilyFinance.Application.Abstractions;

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

    public Task DisposeAsync()
    {
        _factory.FailureSimulator.Reset();
        return Task.CompletedTask;
    }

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
        Assert.True(BackupZipRules.IsBackupFileName(backup.FileName));
        Assert.Contains('-', backup.FileName);
        Assert.Empty(Directory.GetFiles(_factory.BackupRoot, ".partial-*"));

        var listed = await client.GetFromJsonAsync<List<BackupDto>>("/api/backups", JsonOptions);
        Assert.Contains(listed!, x => x.FileName == backup.FileName);

        var incompletePath = Path.Combine(_factory.BackupRoot, "familyfinance-20261231-235959.zip");
        await File.WriteAllTextAsync(incompletePath, "incomplete");
        var listedAfterIncomplete = await client.GetFromJsonAsync<List<BackupDto>>("/api/backups", JsonOptions);
        Assert.DoesNotContain(listedAfterIncomplete!, x => x.FileName == "familyfinance-20261231-235959.zip");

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
        Assert.NotEmpty(Directory.GetFiles(_factory.CurrentDocumentsRoot, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task Tampered_document_hash_does_not_replace_current_state()
    {
        var client = await AuthenticatedClientAsync("ana@example.com");
        await ImportJanuaryAsync(client);
        var created = await client.PostAsync("/api/backups", null);
        var createdBody = await created.Content.ReadAsStringAsync();
        Assert.True(created.IsSuccessStatusCode, createdBody);
        var backup = JsonSerializer.Deserialize<BackupDto>(createdBody, JsonOptions);
        var zipBytes = await (await client.GetAsync($"/api/backups/{backup!.FileName}")).Content.ReadAsByteArrayAsync();
        var tampered = TamperFirstDocument(zipBytes);

        var institutions = await client.GetFromJsonAsync<List<InstitutionDto>>("/api/institutions", JsonOptions);
        var extra = await client.PostAsJsonAsync("/api/accounts", new UpsertAccountRequest(
            institutions!.First(x => x.Code == "INTER").Id,
            "Conta depois do backup adulterado",
            AccountKind.Checking,
            AccountOwnership.Joint,
            null), JsonOptions);
        extra.EnsureSuccessStatusCode();

        using var restore = new MultipartFormDataContent();
        var file = new ByteArrayContent(tampered);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
        restore.Add(file, "file", backup.FileName);
        restore.Add(new StringContent("true"), "confirm");
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync("/api/backups/restore", restore)).StatusCode);

        var accounts = await client.GetFromJsonAsync<List<AccountDto>>("/api/accounts", JsonOptions);
        Assert.Contains(accounts!, x => x.Name == "Conta depois do backup adulterado");
    }

    [Fact]
    public async Task Failed_swap_keeps_previous_database_and_documents()
    {
        var client = await AuthenticatedClientAsync("ana@example.com");
        await ImportJanuaryAsync(client);
        var originalHashes = CurrentDocumentHashes();
        var created = await client.PostAsync("/api/backups", null);
        created.EnsureSuccessStatusCode();
        var backup = await created.Content.ReadFromJsonAsync<BackupDto>(JsonOptions);
        var zipBytes = await (await client.GetAsync($"/api/backups/{backup!.FileName}")).Content.ReadAsByteArrayAsync();

        var institutions = await client.GetFromJsonAsync<List<InstitutionDto>>("/api/institutions", JsonOptions);
        var extra = await client.PostAsJsonAsync("/api/accounts", new UpsertAccountRequest(
            institutions!.First(x => x.Code == "INTER").Id,
            "Conta depois do backup",
            AccountKind.Checking,
            AccountOwnership.Joint,
            null), JsonOptions);
        extra.EnsureSuccessStatusCode();

        _factory.FailureSimulator.Mode = "after-database-restore";
        using var restore = new MultipartFormDataContent();
        var file = new ByteArrayContent(zipBytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
        restore.Add(file, "file", backup.FileName);
        restore.Add(new StringContent("true"), "confirm");
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync("/api/backups/restore", restore)).StatusCode);

        var accounts = await client.GetFromJsonAsync<List<AccountDto>>("/api/accounts", JsonOptions);
        Assert.Contains(accounts!, x => x.Name == "Conta depois do backup");
        Assert.Equal(originalHashes, CurrentDocumentHashes());
        Assert.Empty(Directory.Exists(Path.Combine(_factory.BackupRoot, "emergency"))
            ? Directory.GetDirectories(Path.Combine(_factory.BackupRoot, "emergency"))
            : []);
    }

    [Fact]
    public async Task Double_failure_preserves_emergency_copy_for_independent_recovery()
    {
        var client = await AuthenticatedClientAsync("ana@example.com");
        await ImportJanuaryAsync(client);
        var originalHashes = CurrentDocumentHashes();
        var created = await client.PostAsync("/api/backups", null);
        created.EnsureSuccessStatusCode();
        var backup = await created.Content.ReadFromJsonAsync<BackupDto>(JsonOptions);
        var zipBytes = await (await client.GetAsync($"/api/backups/{backup!.FileName}")).Content.ReadAsByteArrayAsync();

        var institutions = await client.GetFromJsonAsync<List<InstitutionDto>>("/api/institutions", JsonOptions);
        var extra = await client.PostAsJsonAsync("/api/accounts", new UpsertAccountRequest(
            institutions!.First(x => x.Code == "INTER").Id,
            "Conta depois do backup",
            AccountKind.Checking,
            AccountOwnership.Joint,
            null), JsonOptions);
        extra.EnsureSuccessStatusCode();

        _factory.FailureSimulator.Mode = "after-database-restore,during-rollback";
        using var restore = new MultipartFormDataContent();
        var file = new ByteArrayContent(zipBytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
        restore.Add(file, "file", backup.FileName);
        restore.Add(new StringContent("true"), "confirm");
        var response = await client.PostAsync("/api/backups/restore", restore);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("emergency/", body, StringComparison.Ordinal);

        var emergencyRoot = Path.Combine(_factory.BackupRoot, "emergency");
        var slots = Directory.GetDirectories(emergencyRoot);
        Assert.Single(slots);
        Assert.True(File.Exists(Path.Combine(slots[0], "rollback.dump")));
        Assert.Equal(originalHashes, BackupInventoryHashes(Path.Combine(slots[0], "documents")));
        Assert.Contains("preserved", await File.ReadAllTextAsync(Path.Combine(slots[0], "status.json")), StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(_factory.BackupRoot, "restore.lock")));

        var blocked = await client.PostAsJsonAsync("/api/accounts", new UpsertAccountRequest(
            institutions!.First(x => x.Code == "INTER").Id,
            "Conta depois da falha dupla",
            AccountKind.Checking,
            AccountOwnership.Joint,
            null), JsonOptions);
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/accounts")).StatusCode);
    }

    [Fact]
    public async Task Restore_blocks_concurrent_writes()
    {
        var client = await AuthenticatedClientAsync("ana@example.com");
        var gate = _factory.Services.GetRequiredService<FamilyFinance.Application.Abstractions.IRestoreGate>();
        using (gate.Enter())
        {
            var blocked = await client.PostAsJsonAsync("/api/accounts", new UpsertAccountRequest(
                Guid.NewGuid(),
                "Conta durante restauração",
                AccountKind.Checking,
                AccountOwnership.Joint,
                null), JsonOptions);
            Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        }

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/accounts")).StatusCode);
    }

    [Fact]
    public async Task Retention_keeps_the_ten_newest_backups()
    {
        var client = await AuthenticatedClientAsync("ana@example.com");
        for (var i = 0; i < 11; i++)
        {
            var created = await client.PostAsync("/api/backups", null);
            var body = await created.Content.ReadAsStringAsync();
            Assert.True(created.IsSuccessStatusCode, body);
        }

        var listed = await client.GetFromJsonAsync<List<BackupDto>>("/api/backups", JsonOptions);
        Assert.Equal(10, listed!.Count);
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

    [Fact]
    public async Task Incomplete_backup_does_not_replace_current_database_or_documents()
    {
        var client = await AuthenticatedClientAsync("ana@example.com");
        await ImportJanuaryAsync(client);
        var created = await client.PostAsync("/api/backups", null);
        var createdBody = await created.Content.ReadAsStringAsync();
        Assert.True(created.IsSuccessStatusCode, createdBody);
        var backup = JsonSerializer.Deserialize<BackupDto>(createdBody, JsonOptions);
        var zipBytes = await (await client.GetAsync($"/api/backups/{backup!.FileName}")).Content.ReadAsByteArrayAsync();

        var institutions = await client.GetFromJsonAsync<List<InstitutionDto>>("/api/institutions", JsonOptions);
        var extra = await client.PostAsJsonAsync("/api/accounts", new UpsertAccountRequest(
            institutions!.First(x => x.Code == "INTER").Id,
            "Conta depois do backup",
            AccountKind.Checking,
            AccountOwnership.Joint,
            null), JsonOptions);
        extra.EnsureSuccessStatusCode();

        var incomplete = StripDocuments(zipBytes);
        using var restore = new MultipartFormDataContent();
        var file = new ByteArrayContent(incomplete);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
        restore.Add(file, "file", backup.FileName);
        restore.Add(new StringContent("true"), "confirm");
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync("/api/backups/restore", restore)).StatusCode);

        var accounts = await client.GetFromJsonAsync<List<AccountDto>>("/api/accounts", JsonOptions);
        Assert.Contains(accounts!, x => x.Name == "Conta depois do backup");
        var transactions = await client.GetFromJsonAsync<List<TransactionDto>>("/api/transactions", JsonOptions);
        Assert.NotEmpty(transactions!);
    }

    [Fact]
    public async Task Empty_backup_is_accepted_when_there_are_no_documents()
    {
        var client = await AuthenticatedClientAsync("ana@example.com");
        var created = await client.PostAsync("/api/backups", null);
        var createdBody = await created.Content.ReadAsStringAsync();
        Assert.True(created.IsSuccessStatusCode, createdBody);
        var backup = JsonSerializer.Deserialize<BackupDto>(createdBody, JsonOptions);
        Assert.Equal(0, backup!.DocumentCount);

        var zipBytes = await (await client.GetAsync($"/api/backups/{backup.FileName}")).Content.ReadAsByteArrayAsync();
        using (var archive = new ZipArchive(new MemoryStream(zipBytes), ZipArchiveMode.Read))
        {
            var manifestEntry = archive.GetEntry(BackupZipRules.ManifestEntry);
            Assert.NotNull(manifestEntry);
            await using var stream = manifestEntry!.Open();
            var manifest = await JsonSerializer.DeserializeAsync<BackupManifest>(stream, JsonOptions);
            Assert.True(manifest!.DocumentsEmpty);
            Assert.Equal(BackupZipRules.Format, manifest.Format);
        }

        var institutions = await client.GetFromJsonAsync<List<InstitutionDto>>("/api/institutions", JsonOptions);
        var extra = await client.PostAsJsonAsync("/api/accounts", new UpsertAccountRequest(
            institutions!.First(x => x.Code == "INTER").Id,
            "Conta depois do backup vazio",
            AccountKind.Checking,
            AccountOwnership.Joint,
            null), JsonOptions);
        extra.EnsureSuccessStatusCode();

        using var restore = new MultipartFormDataContent();
        var file = new ByteArrayContent(zipBytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
        restore.Add(file, "file", backup.FileName);
        restore.Add(new StringContent("true"), "confirm");
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/backups/restore", restore)).StatusCode);

        var accounts = await client.GetFromJsonAsync<List<AccountDto>>("/api/accounts", JsonOptions);
        Assert.DoesNotContain(accounts!, x => x.Name == "Conta depois do backup vazio");
    }

    [Fact]
    public async Task Second_workspace_blocks_global_backup_administration()
    {
        var client = await AuthenticatedClientAsync("ana@example.com");
        await SeedForeignWorkspaceAsync();

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/backups")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync("/api/backups", null)).StatusCode);
    }

    [Fact]
    public async Task Legacy_v1_backup_can_still_be_restored_when_complete()
    {
        var client = await AuthenticatedClientAsync("ana@example.com");
        await ImportJanuaryAsync(client);
        var created = await client.PostAsync("/api/backups", null);
        var createdBody = await created.Content.ReadAsStringAsync();
        Assert.True(created.IsSuccessStatusCode, createdBody);
        var backup = JsonSerializer.Deserialize<BackupDto>(createdBody, JsonOptions);
        var zipBytes = await (await client.GetAsync($"/api/backups/{backup!.FileName}")).Content.ReadAsByteArrayAsync();
        var legacy = RewriteAsLegacy(zipBytes);

        var institutions = await client.GetFromJsonAsync<List<InstitutionDto>>("/api/institutions", JsonOptions);
        var extra = await client.PostAsJsonAsync("/api/accounts", new UpsertAccountRequest(
            institutions!.First(x => x.Code == "INTER").Id,
            "Conta depois do backup legado",
            AccountKind.Checking,
            AccountOwnership.Joint,
            null), JsonOptions);
        extra.EnsureSuccessStatusCode();

        using var restore = new MultipartFormDataContent();
        var file = new ByteArrayContent(legacy);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
        restore.Add(file, "file", backup.FileName);
        restore.Add(new StringContent("true"), "confirm");
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/backups/restore", restore)).StatusCode);

        var accounts = await client.GetFromJsonAsync<List<AccountDto>>("/api/accounts", JsonOptions);
        Assert.DoesNotContain(accounts!, x => x.Name == "Conta depois do backup legado");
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

    private Dictionary<string, string> CurrentDocumentHashes()
        => BackupInventoryHashes(_factory.CurrentDocumentsRoot);

    private static Dictionary<string, string> BackupInventoryHashes(string root)
    {
        if (!Directory.Exists(root))
        {
            return [];
        }

        return Directory.GetFiles(root, "*", SearchOption.AllDirectories)
            .ToDictionary(
                path => Path.GetRelativePath(root, path).Replace('\\', '/'),
                BackupInventory.HashFile,
                StringComparer.OrdinalIgnoreCase);
    }

    private static byte[] TamperFirstDocument(byte[] zipBytes)
    {
        using var input = new MemoryStream(zipBytes);
        using var output = new MemoryStream();
        using (var source = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: true))
        using (var destination = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            var tampered = false;
            foreach (var entry in source.Entries)
            {
                var copy = destination.CreateEntry(entry.FullName);
                using var to = copy.Open();
                if (!tampered && entry.FullName.StartsWith(BackupZipRules.DocumentsPrefix, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(entry.Name))
                {
                    tampered = true;
                    using var writer = new StreamWriter(to, leaveOpen: true);
                    writer.Write("tampered");
                }
                else
                {
                    using var from = entry.Open();
                    from.CopyTo(to);
                }
            }
        }

        return output.ToArray();
    }

    private static byte[] StripDocuments(byte[] zipBytes)
    {
        using var input = new MemoryStream(zipBytes);
        using var output = new MemoryStream();
        using (var source = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: true))
        using (var destination = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var entry in source.Entries)
            {
                if (entry.FullName.StartsWith(BackupZipRules.DocumentsPrefix, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var copy = destination.CreateEntry(entry.FullName);
                using var from = entry.Open();
                using var to = copy.Open();
                from.CopyTo(to);
            }
        }

        return output.ToArray();
    }

    private static byte[] RewriteAsLegacy(byte[] zipBytes)
    {
        using var input = new MemoryStream(zipBytes);
        using var output = new MemoryStream();
        using (var source = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: true))
        using (var destination = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var entry in source.Entries)
            {
                var copy = destination.CreateEntry(entry.FullName);
                using var to = copy.Open();
                if (entry.FullName == BackupZipRules.ManifestEntry)
                {
                    using var from = entry.Open();
                    var current = JsonSerializer.Deserialize<BackupManifest>(from, JsonOptions);
                    var legacy = new BackupManifest(
                        BackupZipRules.LegacyFormat,
                        current!.CreatedAt,
                        current.DatabaseFormat,
                        current.DocumentCount);
                    JsonSerializer.Serialize(to, legacy, JsonOptions);
                }
                else
                {
                    using var from = entry.Open();
                    from.CopyTo(to);
                }
            }
        }

        return output.ToArray();
    }

    private async Task SeedForeignWorkspaceAsync()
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
